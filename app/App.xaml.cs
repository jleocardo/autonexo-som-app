using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using AutonexoSom.Sistema;
using Forms = System.Windows.Forms;

namespace AutonexoSom;

public partial class App : Application
{
    private const string Unico = @"Local\AutonexoSom";

    private Mutex? instancia;
    private EventWaitHandle? chamado;
    private Controle controle = null!;
    private Janela janela = null!;
    private Atalhos? atalhos;
    private Bandeja? bandeja;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        chamado = new EventWaitHandle(false, EventResetMode.AutoReset, Unico + ".Abrir");
        instancia = new Mutex(true, Unico, out var primeira);
        if (!primeira)
        {
            chamado.Set(); // o app já está aberto: pede para ele aparecer
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(chamado,
            (_, _) => Dispatcher.BeginInvoke(new Action(Abrir)), null, Timeout.Infinite, executeOnlyOnce: false);

        var primeiraVez = !File.Exists(Ajustes.Caminho);
        if (primeiraVez) InicioComWindows.Ligado = true;
        controle = new Controle();
        atalhos = new Atalhos();
        var lista = new (string Teclas, string Efeito, Forms.Keys Tecla, Action Acao)[]
        {
            ("Ctrl + Alt + ↑", "Aumenta o volume extra", Forms.Keys.Up, () => controle.MudarVolume(+1.5)),
            ("Ctrl + Alt + ↓", "Diminui o volume extra", Forms.Keys.Down, () => controle.MudarVolume(-1.5)),
            ("Ctrl + Alt + S", "Liga ou desliga o som", Forms.Keys.S, () => controle.Alterar(a => a.SomLigado = !a.SomLigado)),
            ("Ctrl + Alt + M", "Liga ou desliga a limpeza do microfone", Forms.Keys.M, controle.AlternarLimpeza),
        };
        var registrados = lista.Select(a => (a.Teclas, a.Efeito, atalhos.Registrar(a.Tecla, a.Acao))).ToList();

        janela = new Janela(controle, registrados);
        bandeja = new Bandeja(controle, Abrir, Sair);
        controle.Aplicar();
        if (!e.Args.Contains(InicioComWindows.Argumento)) Abrir();
    }

    private void Abrir()
    {
        janela.Show();
        janela.WindowState = WindowState.Normal;
        janela.Activate();
    }

    private void Sair()
    {
        controle.Encerrar();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        bandeja?.Dispose();
        atalhos?.Dispose();
        chamado?.Dispose();
        instancia?.Dispose();
        base.OnExit(e);
    }
}
