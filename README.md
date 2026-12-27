# Autonexo Som

App grátis para Windows 10 e 11 que deixa o som do computador mais alto, sem estourar, e tira
o ruído do microfone.

## Baixar

[Baixar o instalador](https://github.com/jleocardo/autonexo-som-app/releases/latest/download/AutonexoSom-Instalador.exe)

O app ainda não tem assinatura digital, então o Windows avisa ao abrir. Para continuar, clique em
"Mais informações" e em "Executar assim mesmo". Para atualizar, instale por cima.

## Como funciona

O app só guarda os ajustes e escreve um arquivo de configuração. Quem mexe no som é o
[Equalizer APO](https://sourceforge.net/projects/equalizerapo/), dentro do serviço de áudio do
Windows, com dois plugins nossos.

| Pasta | O que é |
|---|---|
| `app/` | Tela, ícone perto do relógio e atalhos (C#, WPF, .NET Framework 4.8) |
| `plugins/som/` | Volume extra, igualador e limitador (Rust, VST2) |
| `plugins/voz/` | Limpeza do microfone: leve (RNNoise) e forte (DeepFilterNet 3) |
| `plugins/vst2/` | Camada VST2 comum aos dois |
| `motor/` | `AutonexoMotor.exe`, que liga o Equalizer APO nos aparelhos (C++, GPL v2+) |
| `instalador/` | Instalador (NSIS) e licenças |
| `testes/` | Testes do app, teste em Windows real e o `hospedeiro`, que roda um plugin fora do Windows |

## Montar o instalador

No Linux: `instalador/compilar.sh`. O que é preciso ter está no começo do arquivo.

## Testar

`cargo test` em `plugins/`. A cada push, o GitHub monta o instalador, instala em dois Windows com
uma placa de som virtual, mexe na tela, mede o som gravado e desinstala
(`.github/workflows/teste.yml`).

## Limites

- Programas em ASIO ou WASAPI exclusivo não passam pelo Equalizer APO.
- Por programa, o Windows só deixa ir até 100%. O volume extra vale para todos juntos.
- A limpeza atrasa a voz: 20 ms na leve e 40 ms na forte.

## Licença

[GPL v3 ou posterior](LICENSE). O `motor/` é GPL v2 ou posterior, como o Equalizer APO. O que vai
no instalador e a licença de cada parte estão em
[`instalador/licencas/LEIA.txt`](instalador/licencas/LEIA.txt).

`testes/windows/voz-com-ruido.wav` é voz sintética (espeak-ng) com ruído gerado por código.

## Privacidade

This program will not transfer any information to other networked systems unless specifically
requested by the user or the person installing or operating it.

O som e a voz são tratados no próprio computador. O app não grava áudio, não tem conta nem
estatística de uso. O único acesso à internet é abrir o site da Autonexo no navegador, quando a
pessoa clica no link.

## Mudanças no Windows

O instalador liga o Equalizer APO nos aparelhos de som, reinicia o serviço de áudio e grava
`DisableProtectedAudioDG`, que deixa o Windows aceitar componentes de áudio sem assinatura.
Desinstalar em Configurações > Aplicativos desfaz isso. Quem já usava o Equalizer APO continua
com o dele.
