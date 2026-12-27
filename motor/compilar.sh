#!/bin/sh
# Compila o AutonexoMotor.exe no Linux com MinGW. Uso: motor/compilar.sh pasta-de-saida
set -e
cd "$(dirname "$0")"
x86_64-w64-mingw32-g++ -std=c++17 -O2 -static -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0A00 \
    -w -Imaiusculas -Iequalizerapo -o "$1/AutonexoMotor.exe" \
    motor.cpp equalizerapo/*.cpp equalizerapo/helpers/*.cpp \
    -lole32 -loleaut32 -luuid -lshlwapi -ladvapi32 -lauthz -lksuser -lversion
