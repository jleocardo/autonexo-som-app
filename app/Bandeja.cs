using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace AutonexoSom;

/// <summary>Ícone perto do relógio.</summary>
public sealed class Bandeja : IDisposable
{
    private readonly Controle controle;
    private readonly NotifyIcon icone;
    private readonly ToolStripMenuItem som = new("Som ligado");
    private readonly ToolStripMenuItem limpeza = new("Limpeza do microfone");
    private readonly Icon ligado = Carregar("icone.ico");
    private readonly Icon desligado = Carregar("icone-desligado.ico");

    public Bandeja(Controle controle, Action abrir, Action sair)
    {
        this.controle = controle;
        som.Click += (_, _) => controle.Alterar(a => a.SomLigado = !a.SomLigado);
        limpeza.Click += (_, _) => controle.AlternarLimpeza();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, (_, _) => abrir());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(som);
        menu.Items.Add(limpeza);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => sair());
        icone = new NotifyIcon { ContextMenuStrip = menu };
        icone.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) abrir(); };
        controle.Mudou += Mostrar;
        Mostrar();
        icone.Visible = true;
    }

    private void Mostrar()
    {
        var a = controle.Ajustes;
        som.Checked = a.SomLigado;
        limpeza.Checked = a.Limpeza != Limpeza.Desligada;
        icone.Icon = a.SomLigado ? ligado : desligado;
        icone.Text = a.SomLigado ? "Autonexo Som: ligado" : "Autonexo Som: desligado";
    }

    private static Icon Carregar(string nome)
    {
        using var dados = Assembly.GetExecutingAssembly().GetManifestResourceStream(nome)!;
        return new Icon(dados, SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        controle.Mudou -= Mostrar;
        icone.Visible = false;
        icone.Dispose();
        ligado.Dispose();
        desligado.Dispose();
    }
}
