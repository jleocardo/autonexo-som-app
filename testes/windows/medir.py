"""Toca um WAV na placa virtual, grava do outro lado e imprime os níveis.

Uso: medir.py entrada.wav gravado.wav
"""
import sys

import numpy as np
import sounddevice as sd
import soundfile as sf


def aparelho(nome, canais):
    for i, d in enumerate(sd.query_devices()):
        api = sd.query_hostapis(d["hostapi"])["name"]
        if api == "Windows WASAPI" and nome in d["name"] and d[canais] > 0:
            return i
    sys.exit(f"ERRO: aparelho {nome} não encontrado\n{sd.query_devices()}")


som, _ = sf.read(sys.argv[1], dtype="float32", always_2d=True)
som = np.repeat(som, 2, axis=1)[:, :2] if som.shape[1] == 1 else som[:, :2]
par = (aparelho("VB-Audio Virtual Cable", "max_input_channels"), aparelho("VB-Audio Virtual Cable", "max_output_channels"))
taxa = int(sd.query_devices(par[1])["default_samplerate"])
sd.default.extra_settings = (sd.WasapiSettings(auto_convert=True),) * 2
gravado = sd.playrec(som, samplerate=48000, channels=2, device=par, blocking=True)
sf.write(sys.argv[2], gravado, 48000)

blocos = gravado[: len(gravado) // 2400 * 2400, 0].reshape(-1, 2400)
niveis = 20 * np.log10(np.sqrt((blocos**2).mean(1)) + 1e-9)
print(
    f"taxa={taxa} alto={np.quantile(niveis, 0.9):.1f} baixo={np.quantile(niveis, 0.1):.1f} "
    f"pico={20 * np.log10(np.abs(gravado).max() + 1e-9):.2f}"
)
