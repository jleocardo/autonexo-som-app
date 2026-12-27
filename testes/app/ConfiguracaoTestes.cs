using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using AutonexoSom;
using AutonexoSom.Sistema;
using Xunit;

public class ConfiguracaoTestes
{
    private static string[] Linhas(Ajustes ajustes) => ConfiguracaoApo.Texto(ajustes, @"C:\Pasta Com Espaço")
        .Split(new[] { "\r\n" }, System.StringSplitOptions.RemoveEmptyEntries)
        .Where(l => !l.StartsWith("#")).ToArray();

    [Fact]
    public void Tudo_desligado_nao_mexe_no_som() =>
        Assert.Empty(Linhas(new Ajustes { SomLigado = false, Limpeza = Limpeza.Desligada }));

    [Fact]
    public void Numeros_saem_com_ponto_no_Windows_em_portugues()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("pt-BR");
        var linhas = Linhas(new Ajustes { VolumeDb = 9, Modo = ModoDeSom.Musica, Limpeza = Limpeza.Desligada });
        Assert.Equal("Stage: post-mix", linhas[0]);
        Assert.Contains("Filter: ON PK Fc 150 Hz Gain 1.5 dB Q 1.0", linhas);
        Assert.Equal(@"VSTPlugin: Library ""C:\Pasta Com Espaço\autonexo_som.dll"" Volume 0.3750 Igualar 0", linhas.Last());
    }

    [Theory]
    [InlineData(Limpeza.Leve, 0)]
    [InlineData(Limpeza.Forte, 1)]
    public void Limpeza_so_vale_para_o_microfone(Limpeza limpeza, int forte) => Assert.Equal(
        new[] { "Stage: capture", $@"VSTPlugin: Library ""C:\Pasta Com Espaço\autonexo_voz.dll"" Forte {forte} Reducao 1" },
        Linhas(new Ajustes { SomLigado = false, Limpeza = limpeza }));

    [Fact]
    public void Voz_mais_baixa_usa_preamp() => Assert.Equal(
        new[] { "Stage: capture", "Preamp: -6.0 dB" },
        Linhas(new Ajustes { SomLigado = false, Limpeza = Limpeza.Desligada, VozDb = -6 }));

    [Fact]
    public void Ajustes_voltam_iguais_e_arquivo_estragado_vira_padrao()
    {
        new Ajustes { VolumeDb = 4.5, Modo = ModoDeSom.Noite, Limpeza = Limpeza.Forte }.Gravar();
        var lidos = Ajustes.Ler();
        Assert.Equal((4.5, ModoDeSom.Noite, Limpeza.Forte), (lidos.VolumeDb, lidos.Modo, lidos.Limpeza));

        File.WriteAllText(Ajustes.Caminho, @"{""VolumeDb"": 500, ""Manual"": [1]}");
        lidos = Ajustes.Ler();
        Assert.Equal(Ajustes.VolumeMaximoDb, lidos.VolumeDb);
        Assert.Equal(Equalizador.Frequencias.Length, lidos.Manual.Length);

        File.WriteAllText(Ajustes.Caminho, "{estragado");
        Assert.Equal(new Ajustes().VolumeDb, Ajustes.Ler().VolumeDb);
        File.Delete(Ajustes.Caminho);
    }

    [Fact]
    public void Estado_do_motor()
    {
        var lista = Motor.Interpretar("saida\t1\t1\t0\t{g}\tFones (Realtek)\r\nentrada\t0\t1\t1\t{h}\tMic\r\nlixo\r\n");
        Assert.Equal(2, lista.Count);
        Assert.True(lista[0].Pronto && lista[0].Padrao && !lista[0].Entrada);
        Assert.False(lista[1].Pronto);
    }
}
