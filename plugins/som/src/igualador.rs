//! Aproxima vídeos baixos e altos do mesmo volume percebido.
//!
//! Mede como a norma ITU-R BS.1770 (filtro K, em LUFS) e muda o ganho devagar, para não
//! "bombear" dentro da mesma música.

use std::sync::atomic::{AtomicU32, Ordering};

use crate::para_ganho;

const ALVO_LUFS: f32 = -18.0;
/// Abaixo disto é silêncio ou chiado, e o ganho fica parado.
const SILENCIO_LUFS: f32 = -55.0;
const MAIOR_AUMENTO_DB: f32 = 18.0;
const MAIOR_REDUCAO_DB: f32 = -12.0;
/// O que está muito baixo sobe devagar; o que está alto demais desce rápido, para não assustar.
const SUBIDA_DB_POR_S: f32 = 5.0;
const DESCIDA_DB_POR_S: f32 = 20.0;
const JANELA_S: f32 = 1.5;
/// De quanto em quanto tempo o ganho é recalculado.
const PASSO_S: f32 = 0.01;

/// O Equalizer APO recria o plugin a cada ajuste. Sem isto, mexer no volume faria o ganho
/// voltar a zero e o som daria um salto.
static ULTIMO_GANHO_DB: AtomicU32 = AtomicU32::new(0);

#[derive(Clone, Copy)]
struct Biquad {
    b: [f64; 3],
    a: [f64; 2],
    z: [[f64; 2]; 2],
}

impl Biquad {
    fn processar(&mut self, canal: usize, x: f64) -> f64 {
        let z = &mut self.z[canal];
        let y = self.b[0] * x + z[0];
        z[0] = self.b[1] * x - self.a[0] * y + z[1];
        z[1] = self.b[2] * x - self.a[1] * y;
        y
    }

    /// Prateleira de agudos do filtro K.
    fn prateleira(taxa: f64) -> Self {
        let k = (std::f64::consts::PI * 1681.974450955533 / taxa).tan();
        let q = 0.7071752369554196;
        let vh = 10f64.powf(3.999843853973347 / 20.0);
        let vb = vh.powf(0.4996667741545416);
        let a0 = 1.0 + k / q + k * k;
        Biquad {
            b: [
                (vh + vb * k / q + k * k) / a0,
                2.0 * (k * k - vh) / a0,
                (vh - vb * k / q + k * k) / a0,
            ],
            a: [2.0 * (k * k - 1.0) / a0, (1.0 - k / q + k * k) / a0],
            z: [[0.0; 2]; 2],
        }
    }

    /// Corte de graves do filtro K.
    fn corte_de_graves(taxa: f64) -> Self {
        let k = (std::f64::consts::PI * 38.13547087602444 / taxa).tan();
        let q = 0.5003270373238773;
        let a0 = 1.0 + k / q + k * k;
        Biquad {
            b: [1.0, -2.0, 1.0],
            a: [2.0 * (k * k - 1.0) / a0, (1.0 - k / q + k * k) / a0],
            z: [[0.0; 2]; 2],
        }
    }
}

pub struct Igualador {
    filtros: [Biquad; 2],
    energia: f64,
    esquecimento: f64,
    passo: usize,
    contador: usize,
    ganho_db: f32,
    ganho: f32,
    variacao: f32,
}

impl Igualador {
    pub fn novo(taxa: f32) -> Self {
        let ganho_db = f32::from_bits(ULTIMO_GANHO_DB.load(Ordering::Relaxed));
        let ganho = para_ganho(ganho_db);
        Igualador {
            filtros: [
                Biquad::prateleira(taxa as f64),
                Biquad::corte_de_graves(taxa as f64),
            ],
            // Começa na medida que corresponde ao ganho atual, senão ele se mexeria à toa.
            energia: 10f64.powf((ALVO_LUFS - ganho_db + 0.691) as f64 / 10.0),
            esquecimento: (-1.0 / (JANELA_S as f64 * taxa as f64)).exp(),
            passo: (taxa * PASSO_S) as usize,
            contador: 0,
            ganho_db,
            ganho,
            variacao: 0.0,
        }
    }

    /// Mede o quadro e devolve o ganho a aplicar nele.
    pub fn ganho(&mut self, quadro: [f32; 2]) -> f32 {
        let mut potencia = 0.0;
        for (canal, x) in quadro.into_iter().enumerate() {
            let y = self.filtros[0].processar(canal, x as f64 + 1e-20);
            let y = self.filtros[1].processar(canal, y);
            potencia += y * y;
        }
        // Pausa curta entre falas não pode puxar a média para baixo: só conta o que é som.
        if potencia > 10f64.powf((SILENCIO_LUFS as f64 - 20.0) / 10.0) {
            self.energia = potencia + self.esquecimento * (self.energia - potencia);
        }
        self.contador += 1;
        if self.contador >= self.passo {
            self.contador = 0;
            self.recalcular();
        }
        self.ganho += self.variacao;
        self.ganho
    }

    fn recalcular(&mut self) {
        let volume = -0.691 + 10.0 * self.energia.max(1e-12).log10() as f32;
        if volume > SILENCIO_LUFS {
            let desejado = (ALVO_LUFS - volume).clamp(MAIOR_REDUCAO_DB, MAIOR_AUMENTO_DB);
            self.ganho_db += (desejado - self.ganho_db)
                .clamp(-DESCIDA_DB_POR_S * PASSO_S, SUBIDA_DB_POR_S * PASSO_S);
        }
        self.variacao = (para_ganho(self.ganho_db) - self.ganho) / self.passo as f32;
    }

    pub fn guardar(&self) {
        ULTIMO_GANHO_DB.store(self.ganho_db.to_bits(), Ordering::Relaxed);
    }
}

#[cfg(test)]
mod testes {
    use super::*;

    fn ganho_final(igualador: &mut Igualador, amplitude: f32, segundos: usize) -> f32 {
        for i in 0..48_000 * segundos {
            let x = amplitude * (i as f32 * 2.0 * std::f32::consts::PI * 997.0 / 48_000.0).sin();
            igualador.ganho([x, x]);
        }
        igualador.ganho_db
    }

    #[test]
    fn baixo_sobe_alto_desce_e_silencio_nao_mexe() {
        let mut igualador = Igualador::novo(48_000.0);
        // Seno de 997 Hz nos dois canais: a norma mede a própria amplitude em dBFS.
        assert!((ganho_final(&mut igualador, para_ganho(-28.0), 12) - 10.0).abs() < 0.3);
        assert!((ganho_final(&mut igualador, para_ganho(-10.0), 12) + 8.0).abs() < 0.3);
        assert!((ganho_final(&mut igualador, 0.0, 5) + 8.0).abs() < 0.3);
    }
}
