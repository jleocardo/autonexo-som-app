using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AutonexoSom.Audio;

/// <summary>Um programa que está usando o som. Um navegador, por exemplo, abre várias sessões.</summary>
public sealed class Programa
{
    public Programa(string chave, string nome, string? caminho, IReadOnlyList<SimpleAudioVolume> volumes)
    {
        Chave = chave;
        Nome = nome;
        Caminho = caminho;
        this.volumes = volumes;
    }

    private readonly IReadOnlyList<SimpleAudioVolume> volumes;

    public string Chave { get; }
    public string Nome { get; }
    public string? Caminho { get; }

    /// <summary>De 0 a 1. O Windows não deixa passar disso por programa.</summary>
    public float Volume
    {
        get => volumes.Max(v => v.Volume);
        set { foreach (var v in volumes) v.Volume = value; }
    }

    public bool Mudo
    {
        get => volumes.All(v => v.Mute);
        set { foreach (var v in volumes) v.Mute = value; }
    }
}

/// <summary>Lê os programas com som no aparelho padrão. Tem de ser usado sempre na mesma thread.</summary>
public sealed class SessoesDeAudio : IDisposable
{
    private readonly MMDeviceEnumerator enumerador = new();
    private MMDevice? aparelho;
    private List<AudioSessionControl> sessoes = new();

    public IReadOnlyList<Programa> Ler()
    {
        Soltar();
        if (!enumerador.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) return Array.Empty<Programa>();
        aparelho = enumerador.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var lista = aparelho.AudioSessionManager.Sessions;
        for (var i = 0; i < lista.Count; i++) sessoes.Add(lista[i]);

        return sessoes
            .Where(s => s.State != AudioSessionState.AudioSessionStateExpired)
            .Select(s => (Sessao: s, Dados: Identificar(s)))
            .Where(par => par.Dados != null)
            .GroupBy(par => par.Dados!.Value.Chave)
            .Select(grupo => new Programa(
                grupo.Key,
                grupo.First().Dados!.Value.Nome,
                grupo.First().Dados!.Value.Caminho,
                grupo.Select(par => par.Sessao.SimpleAudioVolume).ToList()))
            .OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static (string Chave, string Nome, string? Caminho)? Identificar(AudioSessionControl sessao)
    {
        if (sessao.IsSystemSoundsSession) return ("sistema", "Sons do Windows", null);
        try
        {
            using var processo = Process.GetProcessById((int)sessao.GetProcessID);
            var caminho = CaminhoDo(processo.Id);
            var descricao = caminho == null ? null : FileVersionInfo.GetVersionInfo(caminho).FileDescription;
            var nome = string.IsNullOrWhiteSpace(descricao) ? processo.ProcessName : descricao!.Trim();
            return (caminho ?? processo.ProcessName, nome, caminho);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.IO.IOException)
        {
            return null; // o programa fechou no meio da leitura
        }
    }

    /// <summary>Process.MainModule falha em programas protegidos ou de administrador; isto não.</summary>
    private static string? CaminhoDo(int processo)
    {
        const uint consultaLimitada = 0x1000;
        var alca = OpenProcess(consultaLimitada, false, processo);
        if (alca == IntPtr.Zero) return null;
        try
        {
            var texto = new System.Text.StringBuilder(1024);
            var tamanho = texto.Capacity;
            return QueryFullProcessImageName(alca, 0, texto, ref tamanho) ? texto.ToString() : null;
        }
        finally
        {
            CloseHandle(alca);
        }
    }

    private void Soltar()
    {
        foreach (var sessao in sessoes) sessao.Dispose();
        sessoes = new List<AudioSessionControl>();
        aparelho?.Dispose();
        aparelho = null;
    }

    public void Dispose()
    {
        Soltar();
        enumerador.Dispose();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint acesso, bool herdar, int processo);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr processo, int opcoes, System.Text.StringBuilder texto, ref int tamanho);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr alca);
}
