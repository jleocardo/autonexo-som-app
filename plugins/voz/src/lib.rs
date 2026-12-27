//! AutonexoVoz: plugin VST2 que limpa o ruído do microfone dentro do Equalizer APO.
//!
//! Dois modos: leve (RNNoise) e forte (DeepFilterNet3). O Equalizer APO recria o
//! plugin inteiro a cada mudança de ajuste.

pub mod motor;

use autonexo_vst2::{exportar, Efeito};
use motor::{Ajustes, Limpador, Modo};

/// `Reducao` 1 significa sem limite; abaixo disso, a fração desta quantidade de dB.
const REDUCAO_MAXIMA_DB: f32 = 100.0;

pub struct Voz {
    limpador: Limpador,
    mono: Vec<f32>,
}

impl Efeito for Voz {
    const NOME: &'static str = "Autonexo Voz";
    const ID: i32 = 0x416e_566f; // "AnVo"
    const PARAMETROS: &'static [(&'static str, f32)] = &[("Forte", 1.0), ("Reducao", 1.0)];

    fn novo(taxa: usize, maior_bloco: usize, valores: &[f32]) -> Result<Self, String> {
        let ajustes = Ajustes {
            modo: if valores[0] >= 0.5 { Modo::Forte } else { Modo::Leve },
            reducao_db: valores[1] * REDUCAO_MAXIMA_DB,
        };
        Ok(Voz {
            limpador: Limpador::novo(taxa, maior_bloco, ajustes)?,
            mono: Vec::with_capacity(maior_bloco),
        })
    }

    fn processar(
        &mut self,
        [esquerda, direita]: [&[f32]; 2],
        [saida_e, saida_d]: [&mut [f32]; 2],
    ) -> Result<(), String> {
        // O microfone vira mono: a voz é uma só e a rede roda uma vez em vez de duas. Um
        // canal mudo (microfone mono ligado como estéreo) não pode cortar o volume ao meio.
        let mudo = |canal: &[f32]| canal.iter().all(|x| *x == 0.0);
        let (peso_e, peso_d) = match (mudo(esquerda), mudo(direita)) {
            (false, true) => (1.0, 0.0),
            (true, false) => (0.0, 1.0),
            _ => (0.5, 0.5),
        };
        self.mono.clear();
        self.mono
            .extend(esquerda.iter().zip(direita).map(|(e, d)| e * peso_e + d * peso_d));
        self.limpador.processar(&self.mono, saida_e)?;
        saida_d.copy_from_slice(saida_e);
        Ok(())
    }
}

exportar!(Voz);
