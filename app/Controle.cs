using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;
using AutonexoSom.Sistema;

namespace AutonexoSom;

/// <summary>Guarda os ajustes e manda para o motor. A tela, os atalhos e o ícone usam o mesmo.</summary>
public sealed class Controle
{
    // Cada gravação faz o Equalizer APO recriar os filtros. Arrastar uma barra geraria
    // dezenas por segundo, então espera a mão parar.
    private readonly DispatcherTimer espera = new() { Interval = TimeSpan.FromMilliseconds(120) };

    public Controle()
    {
        espera.Tick += (_, _) => Aplicar();
    }

    public Ajustes Ajustes { get; } = Ajustes.Ler();
    public IReadOnlyList<Aparelho> Aparelhos { get; private set; } = Array.Empty<Aparelho>();
    public string? Erro { get; private set; }

    public event Action? Mudou;

    public void Alterar(Action<Ajustes> mudanca)
    {
        mudanca(Ajustes);
        espera.Stop();
        espera.Start();
        Mudou?.Invoke();
    }

    public void MudarVolume(double passoDb) => Alterar(a =>
    {
        a.SomLigado = true;
        a.VolumeDb = Math.Min(Math.Max(a.VolumeDb + passoDb, 0), Ajustes.VolumeMaximoDb);
    });

    public void AlternarLimpeza() => Alterar(a =>
    {
        if (a.Limpeza == Limpeza.Desligada) a.Limpeza = ultimaLimpeza;
        else
        {
            ultimaLimpeza = a.Limpeza;
            a.Limpeza = Limpeza.Desligada;
        }
    });

    private Limpeza ultimaLimpeza = Limpeza.Leve;

    public void Aplicar()
    {
        espera.Stop();
        var antes = Erro;
        try
        {
            ConfiguracaoApo.Gravar(Ajustes);
            Ajustes.Gravar();
            Erro = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Erro = $"Não deu para aplicar o ajuste. Instale o Autonexo Som de novo. ({e.Message})";
        }
        if (Erro != antes) Mudou?.Invoke();
    }

    /// <summary>Ao sair, o som volta ao normal: sem o app aberto não haveria como mexer nele.</summary>
    public void Encerrar()
    {
        Aplicar();
        if (Erro == null) ConfiguracaoApo.Limpar();
    }

    public async void ProcurarAparelhos() => await AtualizarAparelhos();

    public async Task AtivarAparelhos()
    {
        await Motor.Ativar();
        await AtualizarAparelhos();
    }

    private async Task AtualizarAparelhos()
    {
        Aparelhos = await Motor.Aparelhos();
        Mudou?.Invoke();
    }
}
