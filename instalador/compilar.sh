#!/bin/sh
# Monta o instalador no Linux. Precisa de cargo (alvo x86_64-pc-windows-gnu), MinGW, NSIS,
# zip e do SDK do .NET 8 da Microsoft (o do Ubuntu vem sem WPF).
#
# Uso: instalador/compilar.sh [pasta-de-saida]
set -e
raiz=$(cd "$(dirname "$0")/.." && pwd)
saida=${1:-$raiz/dist}
mkdir -p "$saida"
saida=$(cd "$saida" && pwd)
dist=$saida/arquivos
versao=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$raiz/app/AutonexoSom.csproj")
alvo=${CARGO_TARGET_DIR:-$raiz/plugins/target}

rm -rf "$dist"
mkdir -p "$dist/motor/VSTPlugins"
(cd "$raiz/plugins" && cargo build --locked --release --target x86_64-pc-windows-gnu)
cp "$alvo"/x86_64-pc-windows-gnu/release/autonexo_som.dll \
   "$alvo"/x86_64-pc-windows-gnu/release/autonexo_voz.dll "$dist/motor/VSTPlugins/"
"$raiz/motor/compilar.sh" "$dist/motor"
cp "$raiz"/motor/binarios/*.dll "$dist/motor/"
dotnet build "$raiz/app" -c Release -v q -o "$dist/app"
cp "$raiz/app/icone.ico" "$dist/"
cp -r "$raiz/instalador/licencas" "$dist/licencas"
cp "$raiz/LICENSE" "$dist/licencas/Autonexo Som (GPL v3).txt"
(cd "$raiz" && zip -qr "$dist/licencas/codigo-fonte/AutonexoMotor.zip" motor -x 'motor/binarios/*.dll')

makensis -V2 -INPUTCHARSET UTF8 -DVERSAO="$versao" -DDIST="$dist" \
    -DSAIDA="$saida/AutonexoSom-Instalador.exe" "$raiz/instalador/instalador.nsi"
ls -l "$saida/AutonexoSom-Instalador.exe"
