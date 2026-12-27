using System;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace AutonexoSom;

/// <summary>Traduz os ajustes para o arquivo que o Equalizer APO lê.</summary>
public static class ConfiguracaoApo
{
    /// <summary>Volume 1 do plugin de som. Igual a VOLUME_MAXIMO_DB em plugins/som/src/lib.rs.</summary>
    private const double VolumeDoPluginDb = 24;

    private const string Arquivo = "autonexo-som.txt";
    private const string Cabecalho = "# Gravado pelo Autonexo Som. Mudanças feitas aqui são perdidas.\r\n";

    public static string? Pasta
    {
        get
        {
            using var chave = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\EqualizerAPO");
            return chave?.GetValue("ConfigPath") as string;
        }
    }

    public static void Gravar(Ajustes ajustes)
    {
        var plugins = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "motor", "VSTPlugins");
        Escrever(Texto(ajustes, plugins));
    }

    public static void Limpar() => Escrever(Cabecalho);

    private static void Escrever(string texto)
    {
        var pasta = Pasta ?? throw new IOException("O motor de som não está instalado.");
        Arquivos.GravarInteiro(Path.Combine(pasta, Arquivo), Encoding.UTF8.GetBytes(texto));
    }

    public static string Texto(Ajustes ajustes, string pastaDosPlugins)
    {
        var texto = new StringBuilder(Cabecalho);
        void Linha(FormattableString linha) => texto.Append(linha.ToString(CultureInfo.InvariantCulture)).Append("\r\n");

        if (ajustes.SomLigado)
        {
            Linha($"Stage: post-mix");
            var ultima = Equalizador.Frequencias.Length - 1;
            for (var i = 0; i <= ultima; i++)
            {
                var ganho = ajustes.Bandas[i];
                if (Math.Abs(ganho) < 0.05) continue;
                var frequencia = Equalizador.Frequencias[i];
                if (i == 0) Linha($"Filter: ON LSC Fc {frequencia * 1.4:0} Hz Gain {ganho:0.0} dB Q 0.7");
                else if (i == ultima) Linha($"Filter: ON HSC Fc {frequencia * 0.7:0} Hz Gain {ganho:0.0} dB Q 0.7");
                else Linha($"Filter: ON PK Fc {frequencia} Hz Gain {ganho:0.0} dB Q 1.0");
            }
            var igualar = ajustes.Igualar ? 1 : 0;
            Linha($"VSTPlugin: Library \"{Plugin("autonexo_som.dll")}\" Volume {ajustes.VolumeDb / VolumeDoPluginDb:0.0000} Igualar {igualar}");
        }

        if (ajustes.Limpeza != Limpeza.Desligada || Math.Abs(ajustes.VozDb) >= 0.05)
        {
            Linha($"Stage: capture");
            if (ajustes.Limpeza != Limpeza.Desligada)
            {
                var forte = ajustes.Limpeza == Limpeza.Forte ? 1 : 0;
                Linha($"VSTPlugin: Library \"{Plugin("autonexo_voz.dll")}\" Forte {forte} Reducao 1");
            }
            // Para aumentar, o plugin de som, que segura os picos. Para abaixar, basta o Preamp.
            if (ajustes.VozDb >= 0.05)
                Linha($"VSTPlugin: Library \"{Plugin("autonexo_som.dll")}\" Volume {ajustes.VozDb / VolumeDoPluginDb:0.0000} Igualar 0");
            else if (ajustes.VozDb <= -0.05)
                Linha($"Preamp: {ajustes.VozDb:0.0} dB");
        }
        return texto.ToString();

        string Plugin(string nome) => Path.Combine(pastaDosPlugins, nome);
    }
}
