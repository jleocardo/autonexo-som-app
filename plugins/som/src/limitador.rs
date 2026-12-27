//! Limitador com antecipação: nenhum pico passa do teto, nem entre as amostras.
//!
//! O ganho necessário é calculado antes de o pico chegar à saída, então a descida é suave
//! e não vira estalo. A subida tem duas velocidades: rápida depois de um pico isolado e
//! lenta quando o som é alto o tempo todo, para os graves não distorcerem.

use std::collections::VecDeque;

use crate::para_ganho;

const TETO_DB: f32 = -1.0;
const ANTECIPACAO_S: f32 = 0.005;
const SOLTURA_RAPIDA_S: f32 = 0.06;
const SOLTURA_LENTA_S: f32 = 0.6;

/// Pontos calculados entre duas amostras para achar o pico real.
const FASES: usize = 4;
const TOQUES: usize = 12;

struct PicoReal {
    filtro: [[f32; TOQUES]; FASES],
    historico: [[f32; TOQUES]; 2],
}

impl PicoReal {
    fn novo() -> Self {
        let mut filtro = [[0.0; TOQUES]; FASES];
        for (fase, toques) in filtro.iter_mut().enumerate() {
            let desvio = fase as f32 / FASES as f32;
            for (i, toque) in toques.iter_mut().enumerate() {
                let x = i as f32 - (TOQUES / 2 - 1) as f32 - desvio;
                let sinc = if x.abs() < 1e-6 {
                    1.0
                } else {
                    (std::f32::consts::PI * x).sin() / (std::f32::consts::PI * x)
                };
                let janela = (std::f32::consts::PI * x / TOQUES as f32).cos().powi(2);
                *toque = sinc * janela;
            }
        }
        PicoReal { filtro, historico: [[0.0; TOQUES]; 2] }
    }

    /// Atraso, em amostras, entre o quadro recebido e o pico devolvido.
    const ATRASO: usize = TOQUES / 2;

    fn medir(&mut self, quadro: [f32; 2]) -> f32 {
        let mut pico = 0.0f32;
        for (historico, x) in self.historico.iter_mut().zip(quadro) {
            historico.copy_within(1.., 0);
            historico[TOQUES - 1] = x;
            for toques in &self.filtro {
                let y: f32 = toques.iter().zip(historico.iter()).map(|(a, b)| a * b).sum();
                pico = pico.max(y.abs());
            }
        }
        pico
    }
}

pub struct Limitador {
    teto: f32,
    pico: PicoReal,
    atrasados: VecDeque<[f32; 2]>,
    /// Menor ganho dentro da janela, como fila monotônica de (instante, ganho).
    menores: VecDeque<(u64, f32)>,
    instante: u64,
    janela: usize,
    rapida: f32,
    lenta: f32,
    soltura_rapida: f32,
    soltura_lenta: f32,
    /// Média móvel dos ganhos, que transforma o degrau em rampa.
    rampa: VecDeque<f32>,
    soma: f64,
}

impl Limitador {
    pub fn novo(taxa: f32) -> Self {
        let janela = (taxa * ANTECIPACAO_S) as usize;
        let atraso = janela + PicoReal::ATRASO;
        Limitador {
            teto: para_ganho(TETO_DB),
            pico: PicoReal::novo(),
            atrasados: VecDeque::from(vec![[0.0; 2]; atraso]),
            menores: VecDeque::with_capacity(2 * janela + 2),
            instante: 0,
            janela,
            rapida: 1.0,
            lenta: 1.0,
            soltura_rapida: 1.0 - (-1.0 / (SOLTURA_RAPIDA_S * taxa)).exp(),
            soltura_lenta: 1.0 - (-1.0 / (SOLTURA_LENTA_S * taxa)).exp(),
            rampa: VecDeque::from(vec![1.0; janela]),
            soma: janela as f64,
        }
    }

    pub fn processar(&mut self, quadro: [f32; 2]) -> [f32; 2] {
        let necessario = (self.teto / self.pico.medir(quadro).max(self.teto)).min(1.0);

        // Menor ganho pedido nas últimas `janela` amostras, com folga para os dois lados do
        // pico, já que ele pode cair entre duas amostras.
        self.instante += 1;
        while self.menores.back().is_some_and(|(_, g)| *g >= necessario) {
            self.menores.pop_back();
        }
        self.menores.push_back((self.instante, necessario));
        while self
            .menores
            .front()
            .is_some_and(|(t, _)| t + self.janela as u64 + 1 < self.instante)
        {
            self.menores.pop_front();
        }
        let menor = self.menores.front().map_or(1.0, |(_, g)| *g);

        // A rápida cobre cada pico. A lenta acompanha a média e segura o ganho quando a
        // redução é constante, em vez de deixá-lo subir e descer a cada batida.
        self.lenta += (menor - self.lenta) * self.soltura_lenta;
        self.rapida = if menor < self.rapida {
            menor
        } else {
            self.rapida + (menor - self.rapida) * self.soltura_rapida
        };
        let escolhido = self.rapida.min(self.lenta);

        self.rampa.push_back(escolhido);
        self.soma += escolhido as f64 - self.rampa.pop_front().unwrap_or(1.0) as f64;
        let ganho = (self.soma / self.janela as f64) as f32;

        self.atrasados.push_back(quadro);
        let atrasado = self.atrasados.pop_front().unwrap_or([0.0; 2]);
        // O corte final só pega o arredondamento da conta acima.
        atrasado.map(|x| (x * ganho).clamp(-self.teto, self.teto))
    }
}

#[cfg(test)]
mod testes {
    use super::*;

    fn passar(entrada: impl Iterator<Item = f32>) -> Vec<f32> {
        let mut limitador = Limitador::novo(48_000.0);
        entrada.map(|x| limitador.processar([x, x])[0]).collect()
    }

    #[test]
    fn som_abaixo_do_teto_sai_igual() {
        let entrada: Vec<f32> = (0..9600).map(|i| 0.5 * (i as f32 * 0.05).sin()).collect();
        let saida = passar(entrada.iter().copied());
        let atraso = 240 + PicoReal::ATRASO;
        for i in 0..entrada.len() - atraso {
            assert!((saida[i + atraso] - entrada[i]).abs() < 1e-4);
        }
    }

    #[test]
    fn reducao_e_feita_pelo_ganho_e_nao_pelo_corte() {
        // Se a antecipação estivesse desalinhada, o corte final esconderia o erro. Um pico
        // isolado tem de sair com a forma dele, só menor.
        let forma = |i: usize| 4.0 * (-((i as f32 - 2000.0) / 6.0).powi(2)).exp();
        let saida = passar((0..4000).map(forma));
        let atraso = 240 + PicoReal::ATRASO;
        let topo = saida[2000 + atraso];
        assert!(topo > 0.85 && topo <= para_ganho(TETO_DB));
        assert!((saida[2004 + atraso] / topo - forma(2004) / forma(2000)).abs() < 0.02);
    }

    #[test]
    fn grave_forte_sai_com_pouca_distorcao() {
        let w = 2.0 * std::f32::consts::PI * 60.0 / 48_000.0;
        let saida = passar((0..192_000).map(|i| 3.0 * (i as f32 * w).sin()));
        let fim = &saida[144_000..];
        let projecao = |k: f32| {
            let (mut s, mut c) = (0.0f64, 0.0f64);
            for (i, x) in fim.iter().enumerate() {
                let fase = ((144_000 + i) as f64) * (w * k) as f64;
                s += *x as f64 * fase.sin();
                c += *x as f64 * fase.cos();
            }
            (s * s + c * c).sqrt()
        };
        let harmonicos: f64 = (2..8).map(|k| projecao(k as f32).powi(2)).sum::<f64>().sqrt();
        assert!(harmonicos / projecao(1.0) < 0.02);
    }
}
