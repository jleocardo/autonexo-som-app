//! Camada VST2 mínima, com só o que o Equalizer APO usa.
//!
//! Escrita a partir do comportamento do host (VSTPluginInstance.cpp do Equalizer APO),
//! sem usar o kit da Steinberg.

use std::ffi::c_void;
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::ptr;
use std::slice;

const MAGICO: i32 = 0x5673_7450; // "VstP"
const SUBSTITUI_SAIDA: i32 = 1 << 4;
const CANAIS: i32 = 2;

mod op {
    pub const FECHAR: i32 = 1;
    pub const NOME_DO_PARAMETRO: i32 = 8;
    pub const TAXA: i32 = 10;
    pub const TAMANHO_DO_BLOCO: i32 = 11;
    pub const LIGAR: i32 = 12;
    pub const NOME_DO_EFEITO: i32 = 45;
    pub const FABRICANTE: i32 = 47;
    pub const VERSAO_VST: i32 = 58;
}

#[repr(C)]
pub struct AEffect {
    magico: i32,
    comando: extern "C" fn(*mut AEffect, i32, i32, isize, *mut c_void, f32) -> isize,
    processar_somando: extern "C" fn(*mut AEffect, *const *const f32, *const *mut f32, i32),
    gravar_parametro: extern "C" fn(*mut AEffect, i32, f32),
    ler_parametro: extern "C" fn(*mut AEffect, i32) -> f32,
    programas: i32,
    parametros: i32,
    entradas: i32,
    saidas: i32,
    opcoes: i32,
    reservado1: isize,
    reservado2: isize,
    atraso_inicial: i32,
    qualidade_real: i32,
    qualidade_offline: i32,
    proporcao: f32,
    objeto: *mut c_void,
    usuario: *mut c_void,
    id: i32,
    versao: i32,
    processar: extern "C" fn(*mut AEffect, *const *const f32, *const *mut f32, i32),
    processar_duplo: *const c_void,
    futuro: [u8; 56],
}

/// O que cada plugin da Autonexo implementa. Sempre dois canais.
pub trait Efeito: Sized {
    const NOME: &'static str;
    const ID: i32;
    /// Nome e valor inicial de cada ajuste. Os nomes são os usados na linha `VSTPlugin:`
    /// do Equalizer APO, e os valores vão de 0 a 1.
    const PARAMETROS: &'static [(&'static str, f32)];

    /// Chamado fora da linha de tempo real, já com todos os ajustes.
    fn novo(taxa: usize, maior_bloco: usize, valores: &[f32]) -> Result<Self, String>;

    /// Entradas e saídas têm o mesmo tamanho. Em caso de erro, o som original passa direto.
    fn processar(&mut self, entradas: [&[f32]; 2], saidas: [&mut [f32]; 2])
        -> Result<(), String>;
}

struct Plugin<E> {
    valores: Vec<f32>,
    taxa: usize,
    maior_bloco: usize,
    efeito: Option<E>,
    copia: [Vec<f32>; 2],
}

impl<E: Efeito> Plugin<E> {
    fn ligar(&mut self) {
        self.copia = [vec![0.0; self.maior_bloco], vec![0.0; self.maior_bloco]];
        self.efeito = E::novo(self.taxa, self.maior_bloco, &self.valores).ok();
    }

    /// Devolve `false` quando o áudio original deve passar direto.
    unsafe fn processar(
        &mut self,
        entradas: *const *const f32,
        saidas: *const *mut f32,
        n: usize,
    ) -> bool {
        let Some(efeito) = self.efeito.as_mut() else { return false };
        // O host pode usar o mesmo endereço para entrada e saída, o que em Rust não pode
        // virar `&[f32]` e `&mut [f32]` ao mesmo tempo. Por isso a entrada é copiada.
        for (canal, copia) in self.copia.iter_mut().enumerate() {
            copia.clear();
            copia.extend_from_slice(slice::from_raw_parts(*entradas.add(canal), n));
        }
        let saidas = [
            slice::from_raw_parts_mut(*saidas, n),
            slice::from_raw_parts_mut(*saidas.add(1), n),
        ];
        efeito.processar([&self.copia[0], &self.copia[1]], saidas).is_ok()
    }
}

unsafe fn plugin<'a, E: Efeito>(efeito: *mut AEffect) -> &'a mut Plugin<E> {
    &mut *((*efeito).objeto as *mut Plugin<E>)
}

unsafe fn escrever_texto(destino: *mut c_void, texto: &str) {
    let destino = destino as *mut u8;
    ptr::copy_nonoverlapping(texto.as_ptr(), destino, texto.len());
    *destino.add(texto.len()) = 0;
}

extern "C" fn comando<E: Efeito>(
    efeito: *mut AEffect,
    codigo: i32,
    indice: i32,
    valor: isize,
    dado: *mut c_void,
    real: f32,
) -> isize {
    // Um pânico atravessando para o audiodg.exe derrubaria o som do Windows inteiro.
    catch_unwind(AssertUnwindSafe(|| unsafe {
        match codigo {
            op::FECHAR => {
                drop(Box::from_raw((*efeito).objeto as *mut Plugin<E>));
                drop(Box::from_raw(efeito));
                1
            }
            op::NOME_DO_PARAMETRO => match E::PARAMETROS.get(indice as usize) {
                Some((nome, _)) => {
                    escrever_texto(dado, nome);
                    1
                }
                None => 0,
            },
            op::TAXA => {
                plugin::<E>(efeito).taxa = real as usize;
                0
            }
            op::TAMANHO_DO_BLOCO => {
                plugin::<E>(efeito).maior_bloco = valor.max(0) as usize;
                0
            }
            op::LIGAR => {
                if valor != 0 {
                    plugin::<E>(efeito).ligar();
                } else {
                    plugin::<E>(efeito).efeito = None;
                }
                0
            }
            op::NOME_DO_EFEITO => {
                escrever_texto(dado, E::NOME);
                1
            }
            op::FABRICANTE => {
                escrever_texto(dado, "Autonexo");
                1
            }
            op::VERSAO_VST => 2400,
            _ => 0,
        }
    }))
    .unwrap_or(0)
}

extern "C" fn processar<E: Efeito>(
    efeito: *mut AEffect,
    entradas: *const *const f32,
    saidas: *const *mut f32,
    n: i32,
) {
    let n = n.max(0) as usize;
    unsafe {
        let resultado =
            catch_unwind(AssertUnwindSafe(|| plugin::<E>(efeito).processar(entradas, saidas, n)));
        if resultado.is_err() {
            plugin::<E>(efeito).efeito = None;
        }
        if !matches!(resultado, Ok(true)) {
            for canal in 0..CANAIS as usize {
                ptr::copy(*entradas.add(canal), *saidas.add(canal), n);
            }
        }
    }
}

extern "C" fn processar_somando(
    _: *mut AEffect,
    _: *const *const f32,
    _: *const *mut f32,
    _: i32,
) {
}

extern "C" fn gravar_parametro<E: Efeito>(efeito: *mut AEffect, indice: i32, valor: f32) {
    if let Some(destino) = unsafe { plugin::<E>(efeito) }.valores.get_mut(indice as usize) {
        *destino = valor.clamp(0.0, 1.0);
    }
}

extern "C" fn ler_parametro<E: Efeito>(efeito: *mut AEffect, indice: i32) -> f32 {
    unsafe { plugin::<E>(efeito) }.valores.get(indice as usize).copied().unwrap_or(0.0)
}

/// Cria o efeito no formato que o host espera. Use por `exportar!`.
pub fn criar<E: Efeito>() -> *mut AEffect {
    let objeto = Box::new(Plugin::<E> {
        valores: E::PARAMETROS.iter().map(|(_, inicial)| *inicial).collect(),
        taxa: 48_000,
        maior_bloco: 480,
        efeito: None,
        copia: [Vec::new(), Vec::new()],
    });
    Box::into_raw(Box::new(AEffect {
        magico: MAGICO,
        comando: comando::<E>,
        processar_somando,
        gravar_parametro: gravar_parametro::<E>,
        ler_parametro: ler_parametro::<E>,
        programas: 0,
        parametros: E::PARAMETROS.len() as i32,
        entradas: CANAIS,
        saidas: CANAIS,
        opcoes: SUBSTITUI_SAIDA,
        reservado1: 0,
        reservado2: 0,
        atraso_inicial: 0,
        qualidade_real: 0,
        qualidade_offline: 0,
        proporcao: 1.0,
        objeto: Box::into_raw(objeto) as *mut c_void,
        usuario: ptr::null_mut(),
        id: E::ID,
        versao: 1,
        processar: processar::<E>,
        processar_duplo: ptr::null(),
        futuro: [0; 56],
    }))
}

/// Exporta o ponto de entrada que o Equalizer APO procura na DLL.
#[macro_export]
macro_rules! exportar {
    ($efeito:ty) => {
        #[no_mangle]
        #[allow(non_snake_case)]
        pub extern "C" fn VSTPluginMain(_host: *const ::std::ffi::c_void) -> *mut $crate::AEffect {
            $crate::criar::<$efeito>()
        }
    };
}
