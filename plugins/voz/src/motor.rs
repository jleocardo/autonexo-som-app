//! Processamento de voz, independente do formato do plugin.

use std::collections::VecDeque;

use df::tract::{DfParams, DfTract, RuntimeParams};
use ndarray::Array2;
use nnnoiseless::DenoiseState;
use rubato::{FftFixedIn, FftFixedOut, Resampler};

/// Os dois modelos só aceitam 48 kHz em blocos de 10 ms.
const TAXA: usize = 48_000;
const BLOCO: usize = 480;
/// O RNNoise trabalha com amostras na escala de 16 bits.
const ESCALA_RNNOISE: f32 = 32_768.0;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Modo {
    Leve,
    Forte,
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Ajustes {
    pub modo: Modo,
    /// Máximo que o ruído pode ser abaixado, em dB. Em 100 ou mais não há limite.
    pub reducao_db: f32,
}

impl Default for Ajustes {
    fn default() -> Self {
        Ajustes { modo: Modo::Forte, reducao_db: 100.0 }
    }
}

fn novo_deepfilter(reducao_db: f32) -> Result<DfTract, String> {
    let modelo = include_bytes!("../modelos/DeepFilterNet3_onnx.tar.gz");
    let parametros = DfParams::from_bytes(modelo).map_err(|e| e.to_string())?;
    // Limiares do programa oficial do DeepFilterNet. Com os padrões da biblioteca, a rede
    // corta pedaços da voz em ambiente barulhento (SI-SDR de 6,9 dB contra 20 dB).
    let execucao = RuntimeParams::default_with_ch(1)
        .with_atten_lim(reducao_db)
        .with_thresholds(-15.0, 35.0, 35.0);
    let rede = DfTract::new(parametros, &execucao).map_err(|e| e.to_string())?;
    if rede.sr != TAXA || rede.hop_size != BLOCO {
        return Err(format!("modelo inesperado: {} Hz, bloco {}", rede.sr, rede.hop_size));
    }
    Ok(rede)
}

enum Rede {
    Leve { estado: Box<DenoiseState<'static>>, seco: VecDeque<f32>, piso: f32 },
    Forte(Box<DfTract>),
}

impl Rede {
    fn nova(ajustes: Ajustes) -> Result<Self, String> {
        Ok(match ajustes.modo {
            Modo::Leve => Rede::Leve {
                estado: DenoiseState::new(),
                // O RNNoise devolve o áudio um bloco atrasado; o som original precisa do
                // mesmo atraso para os dois poderem ser misturados.
                seco: VecDeque::from(vec![0.0; BLOCO]),
                piso: if ajustes.reducao_db >= 100.0 {
                    0.0
                } else {
                    10f32.powf(-ajustes.reducao_db.abs() / 20.0)
                },
            },
            Modo::Forte => Rede::Forte(Box::new(novo_deepfilter(ajustes.reducao_db)?)),
        })
    }

    fn processar(&mut self, entrada: &Array2<f32>, saida: &mut Array2<f32>) -> Result<(), String> {
        match self {
            Rede::Leve { estado, seco, piso } => {
                let mut original = [0.0f32; BLOCO];
                let mut limpo = [0.0f32; BLOCO];
                for (destino, amostra) in original.iter_mut().zip(entrada.iter()) {
                    *destino = amostra * ESCALA_RNNOISE;
                }
                estado.process_frame(&mut limpo, &original);
                seco.extend(entrada.iter());
                for (destino, limpo) in saida.iter_mut().zip(limpo) {
                    let seco = seco.pop_front().unwrap_or(0.0);
                    *destino = limpo / ESCALA_RNNOISE * (1.0 - *piso) + seco * *piso;
                }
                Ok(())
            }
            Rede::Forte(rede) => rede
                .process(entrada.view(), saida.view_mut())
                .map(|_| ())
                .map_err(|e| e.to_string()),
        }
    }
}

/// Converte entre a taxa do microfone e os 48 kHz dos modelos.
struct Conversores {
    para_48k: FftFixedOut<f32>,
    de_48k: FftFixedIn<f32>,
    entrada: Vec<Vec<f32>>,
    bloco: Vec<Vec<f32>>,
    saida: Vec<Vec<f32>>,
}

impl Conversores {
    fn novos(taxa: usize) -> Result<Self, String> {
        let para_48k =
            FftFixedOut::new(taxa, TAXA, BLOCO, 1, 1).map_err(|e| e.to_string())?;
        let de_48k = FftFixedIn::new(TAXA, taxa, BLOCO, 1, 1).map_err(|e| e.to_string())?;
        Ok(Conversores {
            entrada: para_48k.input_buffer_allocate(true),
            bloco: vec![vec![0.0; BLOCO]],
            saida: de_48k.output_buffer_allocate(true),
            para_48k,
            de_48k,
        })
    }
}

/// Limpa a voz em qualquer tamanho de bloco e taxa de amostragem.
pub struct Limpador {
    rede: Rede,
    conversores: Option<Conversores>,
    fila_entrada: VecDeque<f32>,
    fila_saida: VecDeque<f32>,
    bloco_entrada: Array2<f32>,
    bloco_saida: Array2<f32>,
}

impl Limpador {
    pub fn novo(taxa: usize, maior_bloco: usize, ajustes: Ajustes) -> Result<Self, String> {
        let conversores = if taxa == TAXA { None } else { Some(Conversores::novos(taxa)?) };
        // Reserva na saída para nunca faltar amostra quando o bloco do Windows não é
        // múltiplo de 10 ms. Com conversão de taxa, o consumo varia de bloco para bloco.
        let reserva = match &conversores {
            None => BLOCO,
            Some(c) => {
                2 * c.para_48k.input_frames_max().max(c.de_48k.output_frames_max())
            }
        };
        let capacidade = 4 * (maior_bloco + reserva + BLOCO);
        let mut fila_saida = VecDeque::with_capacity(capacidade);
        fila_saida.extend(std::iter::repeat(0.0).take(reserva));
        Ok(Limpador {
            rede: Rede::nova(ajustes)?,
            conversores,
            fila_entrada: VecDeque::with_capacity(capacidade),
            fila_saida,
            bloco_entrada: Array2::zeros((1, BLOCO)),
            bloco_saida: Array2::zeros((1, BLOCO)),
        })
    }

    /// Recebe `entrada` e devolve em `saida` a mesma quantidade de amostras já limpas.
    pub fn processar(&mut self, entrada: &[f32], saida: &mut [f32]) -> Result<(), String> {
        // Uma amostra inválida (NaN) contaminaria a memória da rede para sempre.
        self.fila_entrada
            .extend(entrada.iter().map(|x| if x.is_finite() { *x } else { 0.0 }));
        match &mut self.conversores {
            None => {
                while self.fila_entrada.len() >= BLOCO {
                    for destino in self.bloco_entrada.iter_mut() {
                        *destino = self.fila_entrada.pop_front().unwrap_or(0.0);
                    }
                    self.rede.processar(&self.bloco_entrada, &mut self.bloco_saida)?;
                    self.fila_saida.extend(self.bloco_saida.iter());
                }
            }
            Some(c) => loop {
                let precisa = c.para_48k.input_frames_next();
                if self.fila_entrada.len() < precisa {
                    break;
                }
                c.entrada[0].clear();
                c.entrada[0].extend(self.fila_entrada.drain(..precisa));
                c.para_48k
                    .process_into_buffer(&c.entrada, &mut c.bloco, None)
                    .map_err(|e| e.to_string())?;
                for (destino, origem) in self.bloco_entrada.iter_mut().zip(&c.bloco[0]) {
                    *destino = *origem;
                }
                self.rede.processar(&self.bloco_entrada, &mut self.bloco_saida)?;
                for (destino, origem) in c.bloco[0].iter_mut().zip(self.bloco_saida.iter()) {
                    *destino = *origem;
                }
                let (_, prontas) = c
                    .de_48k
                    .process_into_buffer(&c.bloco, &mut c.saida, None)
                    .map_err(|e| e.to_string())?;
                self.fila_saida.extend(&c.saida[0][..prontas]);
            },
        }
        for destino in saida.iter_mut() {
            *destino = self.fila_saida.pop_front().unwrap_or(0.0);
        }
        Ok(())
    }
}
