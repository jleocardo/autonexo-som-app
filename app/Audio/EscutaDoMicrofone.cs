using System;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AutonexoSom.Audio;

/// <summary>Toca o microfone no fone, já com a limpeza, que acontece antes de o som chegar aqui.</summary>
public sealed class EscutaDoMicrofone : IDisposable
{
    private WasapiCapture? captura;
    private WasapiOut? saida;

    /// <summary>Parou sozinha, por exemplo porque o fone foi desligado. Vem de outra thread.</summary>
    public event Action? Parou;

    public bool Ligada => captura != null;

    public void Ligar()
    {
        if (Ligada) return;
        try
        {
            captura = new WasapiCapture(WasapiCapture.GetDefaultCaptureDevice(), true, 20);
            var fila = new BufferedWaveProvider(captura.WaveFormat)
            {
                // Se o fone atrasar, joga fora o som velho em vez de acumular eco.
                BufferDuration = TimeSpan.FromMilliseconds(200),
                DiscardOnBufferOverflow = true,
            };
            captura.DataAvailable += (_, e) => fila.AddSamples(e.Buffer, 0, e.BytesRecorded);
            captura.RecordingStopped += AoParar;

            using var enumerador = new MMDeviceEnumerator();
            var fone = enumerador.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            ISampleProvider som = fila.ToSampleProvider();
            if (som.WaveFormat.Channels == 1) som = new MonoToStereoSampleProvider(som);
            saida = new WasapiOut(fone, AudioClientShareMode.Shared, true, 40);
            saida.PlaybackStopped += AoParar;
            saida.Init(som);
            saida.Play();
            captura.StartRecording();
        }
        catch
        {
            Desligar();
            throw;
        }
    }

    private void AoParar(object remetente, StoppedEventArgs e)
    {
        if (Ligada) Parou?.Invoke();
    }

    public void Desligar()
    {
        var (velhaCaptura, velhaSaida) = (captura, saida);
        captura = null;
        saida = null;
        velhaCaptura?.Dispose();
        velhaSaida?.Dispose();
    }

    public void Dispose() => Desligar();
}
