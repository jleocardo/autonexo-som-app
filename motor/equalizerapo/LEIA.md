# Código do Equalizer APO

Cópia de parte do [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), de Jonas
Thedering, licença GPL v2 ou posterior (`License.txt`), commit
`bbfcc3e5024cbb9d61ba75fc88d78605cc4c9687` de 28/11/2025.

Mudanças da Autonexo:

- `DeviceAPOInfo.cpp`: sem o suporte a Voicemeeter.
- `helpers/RegistryHelper.cpp`: `wstring::copy` e `filesystem::path` no lugar de extensões
  que só existem no compilador da Microsoft.
