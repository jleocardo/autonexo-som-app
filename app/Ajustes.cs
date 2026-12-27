using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace AutonexoSom;

public enum ModoDeSom { Musica, Filme, Voz, Jogo, Noite, Manual }

public enum Limpeza { Desligada, Leve, Forte }

/// <summary>Tudo o que a pessoa escolhe no app. É gravado a cada mudança.</summary>
[DataContract]
public sealed class Ajustes
{
    public const double VolumeMaximoDb = 18;
    public const double VozMinimaDb = -12;
    public const double VozMaximaDb = 18;

    [DataMember] public bool SomLigado { get; set; } = true;
    [DataMember] public double VolumeDb { get; set; } = 9;
    [DataMember] public bool Igualar { get; set; }
    [DataMember] public ModoDeSom Modo { get; set; } = ModoDeSom.Musica;
    [DataMember] public double[] Manual { get; set; } = new double[Equalizador.Frequencias.Length];
    [DataMember] public Limpeza Limpeza { get; set; } = Limpeza.Leve;
    [DataMember] public double VozDb { get; set; }

    public double[] Bandas => Modo == ModoDeSom.Manual ? Manual : Equalizador.Modos[Modo];

    public static string Caminho { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Autonexo Som", "ajustes.json");

    public static Ajustes Ler()
    {
        try
        {
            using var arquivo = File.OpenRead(Caminho);
            var lido = (Ajustes)new DataContractJsonSerializer(typeof(Ajustes)).ReadObject(arquivo);
            return lido.Corrigido();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SerializationException)
        {
            return new Ajustes(); // primeira vez, ou arquivo estragado
        }
    }

    public void Gravar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Caminho)!);
        using var memoria = new MemoryStream();
        new DataContractJsonSerializer(typeof(Ajustes)).WriteObject(memoria, this);
        Arquivos.GravarInteiro(Caminho, memoria.ToArray());
    }

    /// <summary>O leitor de JSON não roda o construtor, e o arquivo pode ter sido mexido à mão.</summary>
    private Ajustes Corrigido()
    {
        VolumeDb = Limitar(VolumeDb, 0, VolumeMaximoDb);
        VozDb = Limitar(VozDb, VozMinimaDb, VozMaximaDb);
        if (Manual?.Length != Equalizador.Frequencias.Length)
            Manual = new double[Equalizador.Frequencias.Length];
        Manual = Manual.Select(x => Limitar(x, -Equalizador.LimiteDb, Equalizador.LimiteDb)).ToArray();
        if (!Enum.IsDefined(typeof(ModoDeSom), Modo)) Modo = ModoDeSom.Musica;
        if (!Enum.IsDefined(typeof(Limpeza), Limpeza)) Limpeza = Limpeza.Leve;
        return this;
    }

    private static double Limitar(double valor, double minimo, double maximo) =>
        double.IsNaN(valor) ? 0 : Math.Min(Math.Max(valor, minimo), maximo);
}

public static class Arquivos
{
    /// <summary>Troca o arquivo de uma vez, para ninguém ler um pedaço dele.</summary>
    public static void GravarInteiro(string caminho, byte[] conteudo)
    {
        var temporario = caminho + ".novo";
        File.WriteAllBytes(temporario, conteudo);
        if (File.Exists(caminho)) File.Replace(temporario, caminho, null);
        else File.Move(temporario, caminho);
    }
}
