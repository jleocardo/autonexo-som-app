//! AutonexoSom: plugin VST2 que aumenta o volume do PC sem estourar.
//!
//! Ordem: igualador (opcional), ganho e limitador. Fica no lugar do master_me, que faz o
//! mesmo mas gasta perto de 30% de um núcleo do processador.

mod igualador;
mod limitador;

use autonexo_vst2::{exportar, Efeito};
use igualador::Igualador;
use limitador::Limitador;

/// `Volume` 1 equivale a este ganho.
pub const VOLUME_MAXIMO_DB: f32 = 24.0;

pub(crate) fn para_ganho(db: f32) -> f32 {
    10f32.powf(db / 20.0)
}

pub struct Som {
    ganho: f32,
    igualador: Option<Igualador>,
    limitador: Limitador,
}

impl Efeito for Som {
    const NOME: &'static str = "Autonexo Som";
    const ID: i32 = 0x416e_536f; // "AnSo"
    const PARAMETROS: &'static [(&'static str, f32)] = &[("Volume", 0.0), ("Igualar", 0.0)];

    fn novo(taxa: usize, _maior_bloco: usize, valores: &[f32]) -> Result<Self, String> {
        let taxa = taxa as f32;
        Ok(Som {
            ganho: para_ganho(valores[0] * VOLUME_MAXIMO_DB),
            igualador: (valores[1] >= 0.5).then(|| Igualador::novo(taxa)),
            limitador: Limitador::novo(taxa),
        })
    }

    fn processar(
        &mut self,
        [esquerda, direita]: [&[f32]; 2],
        [saida_e, saida_d]: [&mut [f32]; 2],
    ) -> Result<(), String> {
        let entradas = esquerda.iter().zip(direita);
        let saidas = saida_e.iter_mut().zip(saida_d.iter_mut());
        for ((e, d), (se, sd)) in entradas.zip(saidas) {
            // Uma amostra inválida ficaria presa para sempre nos filtros.
            let limpa = |x: f32| if x.is_finite() { x } else { 0.0 };
            let mut quadro = [limpa(*e), limpa(*d)];
            let mut ganho = self.ganho;
            if let Some(igualador) = &mut self.igualador {
                ganho *= igualador.ganho(quadro);
            }
            quadro = quadro.map(|x| x * ganho);
            [*se, *sd] = self.limitador.processar(quadro);
        }
        if let Some(igualador) = &self.igualador {
            igualador.guardar();
        }
        Ok(())
    }
}

exportar!(Som);
