using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AutonexoSom.Sistema;

public sealed class Aparelho
{
    public Aparelho(bool entrada, bool padrao, bool pronto, string nome)
    {
        Entrada = entrada;
        Padrao = padrao;
        Pronto = pronto;
        Nome = nome;
    }

    public bool Entrada { get; }
    public bool Padrao { get; }
    /// <summary>O Equalizer APO está ligado nele e o Windows não desativou os efeitos.</summary>
    public bool Pronto { get; }
    public string Nome { get; }
}

/// <summary>Conversa com o AutonexoMotor.exe, que liga o Equalizer APO nos aparelhos de som.</summary>
public static class Motor
{
    private const int CanceladoPelaPessoa = 1223;

    private static string Programa =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "motor", "AutonexoMotor.exe");

    public static Task<IReadOnlyList<Aparelho>> Aparelhos() => Task.Run<IReadOnlyList<Aparelho>>(() =>
    {
        try
        {
            using var processo = Process.Start(new ProcessStartInfo(Programa, "estado")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
            })!;
            var texto = processo.StandardOutput.ReadToEnd();
            processo.WaitForExit();
            return Interpretar(texto);
        }
        catch (Win32Exception)
        {
            return Array.Empty<Aparelho>();
        }
    });

    public static IReadOnlyList<Aparelho> Interpretar(string texto) => texto
        .Split('\n')
        .Select(linha => linha.TrimEnd('\r').Split('\t'))
        .Where(campos => campos.Length == 6)
        .Select(campos => new Aparelho(
            entrada: campos[0] == "entrada",
            padrao: campos[1] == "1",
            pronto: campos[2] == "1" && campos[3] == "0",
            nome: campos[5]))
        .ToList();

    /// <summary>Pede permissão de administrador e liga os aparelhos que faltam.</summary>
    public static Task<bool> Ativar() => Task.Run(() =>
    {
        try
        {
            using var processo = Process.Start(new ProcessStartInfo(Programa, "instalar")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(Programa)!,
            })!;
            processo.WaitForExit();
            return processo.ExitCode == 0;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == CanceladoPelaPessoa)
        {
            return false;
        }
    });
}
