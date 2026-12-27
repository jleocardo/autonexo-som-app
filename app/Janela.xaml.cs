using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using AutonexoSom.Audio;
using AutonexoSom.Sistema;

namespace AutonexoSom;

public partial class Janela : Window
{
    private const string Site = "https://autonexo-site.joseleocardo0108.workers.dev";

    /// <summary>A partir daqui o app lembra de cuidar do ouvido.</summary>
    private const double VolumeAltoDb = 12;

    private static readonly (ModoDeSom Modo, string Nome)[] NomesDosModos =
    {
        (ModoDeSom.Musica, "Música"), (ModoDeSom.Filme, "Filme"), (ModoDeSom.Voz, "Voz"),
        (ModoDeSom.Jogo, "Jogo"), (ModoDeSom.Noite, "Noite"), (ModoDeSom.Manual, "Manual"),
    };

    private static readonly (Limpeza Limpeza, string Nome, string Explicacao)[] NomesDasLimpezas =
    {
        (Limpeza.Desligada, "Desligada", "O microfone fica como o Windows entrega."),
        (Limpeza.Leve, "Leve", "Tira ventilador e chiado. Atrasa a voz em 20 milésimos de segundo."),
        (Limpeza.Forte, "Forte", "Tira também teclado, rua e conversa ao fundo. Usa mais o processador e atrasa a voz em 40 milésimos."),
    };

    private readonly Controle controle;
    private readonly EscutaDoMicrofone escuta = new();
    private readonly SessoesDeAudio sessoes = new();
    private readonly DispatcherTimer relogioDosProgramas = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<ModoDeSom, RadioButton> modos = new();
    private readonly Dictionary<Limpeza, RadioButton> limpezas = new();
    private readonly List<Slider> bandas = new();
    private bool mostrando;

    public Janela(Controle controle, IEnumerable<(string Teclas, string Efeito, bool Funciona)> atalhos)
    {
        this.controle = controle;
        InitializeComponent();
        MontarModos();
        MontarBandas();
        MontarLimpezas();
        MontarAtalhos(atalhos);
        Volume.Maximum = Ajustes.VolumeMaximoDb;
        Voz.Minimum = Ajustes.VozMinimaDb;
        Voz.Maximum = Ajustes.VozMaximaDb;
        var versao = Assembly.GetExecutingAssembly().GetName().Version;
        Versao.Text = $"Versão {versao.Major}.{versao.Minor}.{versao.Build}";

        relogioDosProgramas.Tick += (_, _) => MostrarProgramas();
        escuta.Parou += () => Dispatcher.BeginInvoke(new Action(() => PararEscuta("A escuta parou: o aparelho de som mudou.")));
        controle.Mudou += Mostrar;
        IsVisibleChanged += (_, _) => AoAparecerOuSumir();
        AbaSom.IsChecked = true;
        PararEscuta();
        Mostrar();
    }

    private Ajustes Ajustes_ => controle.Ajustes;

    // ---- Montagem ----

    private void MontarModos()
    {
        foreach (var (modo, nome) in NomesDosModos)
        {
            var botao = new RadioButton { Content = nome, GroupName = "Modos", Style = (Style)FindResource("Opcao") };
            botao.Click += (_, _) => controle.Alterar(a => a.Modo = modo);
            modos[modo] = botao;
            Modos.Children.Add(botao);
        }
    }

    private void MontarBandas()
    {
        for (var i = 0; i < Equalizador.Frequencias.Length; i++)
        {
            var frequencia = Equalizador.Frequencias[i];
            var nome = frequencia >= 1000 ? $"{frequencia / 1000.0:0.#}k" : $"{frequencia}";
            Bandas.ColumnDefinitions.Add(new ColumnDefinition());
            var coluna = new DockPanel();
            var rotulo = new TextBlock
            {
                Text = nome, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)FindResource("TextoFraco"), Margin = new Thickness(0, 4, 0, 0),
            };
            DockPanel.SetDock(rotulo, Dock.Bottom);
            coluna.Children.Add(rotulo);
            var barra = new Slider
            {
                Orientation = Orientation.Vertical, Minimum = -Equalizador.LimiteDb, Maximum = Equalizador.LimiteDb,
                SmallChange = 1, LargeChange = 3, HorizontalAlignment = HorizontalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(barra, $"{nome} hertz");
            barra.ValueChanged += (_, _) => AoMudarBanda();
            coluna.Children.Add(barra);
            bandas.Add(barra);
            Grid.SetColumn(coluna, i);
            Bandas.Children.Add(coluna);
        }
    }

    private void MontarLimpezas()
    {
        foreach (var (limpeza, nome, _) in NomesDasLimpezas)
        {
            var botao = new RadioButton { Content = nome, GroupName = "Limpezas", Style = (Style)FindResource("Opcao") };
            botao.Click += (_, _) => controle.Alterar(a => a.Limpeza = limpeza);
            limpezas[limpeza] = botao;
            Limpezas.Children.Add(botao);
        }
    }

    private void MontarAtalhos(IEnumerable<(string Teclas, string Efeito, bool Funciona)> atalhos)
    {
        foreach (var (teclas, efeito, funciona) in atalhos)
        {
            var linha = ListaDeAtalhos.RowDefinitions.Count;
            ListaDeAtalhos.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var esquerda = new TextBlock { Text = teclas, Style = (Style)FindResource("TextoPadrao"), Margin = new Thickness(0, 3, 0, 3) };
            var direita = new TextBlock
            {
                Text = funciona ? efeito : $"{efeito} (em uso por outro programa)",
                Style = (Style)FindResource("Explicacao"), Margin = new Thickness(0, 3, 0, 3),
            };
            Grid.SetRow(esquerda, linha);
            Grid.SetRow(direita, linha);
            Grid.SetColumn(direita, 1);
            ListaDeAtalhos.Children.Add(esquerda);
            ListaDeAtalhos.Children.Add(direita);
        }
    }

    // ---- Dos ajustes para a tela ----

    private void Mostrar()
    {
        mostrando = true;
        var a = Ajustes_;
        Ligar.IsChecked = a.SomLigado;
        Situacao.Text = a.SomLigado ? "Ligado" : "Desligado";
        Volume.Value = a.VolumeDb;
        // Em porcentagem, como nos tocadores de vídeo: 100% é o volume normal do Windows.
        ValorDoVolume.Text = $"{Math.Round(100 * Math.Pow(10, a.VolumeDb / 20) / 5) * 5:0}%";
        CuidadoComOuvido.Visibility = a.VolumeDb > VolumeAltoDb ? Visibility.Visible : Visibility.Hidden;
        Igualar.IsChecked = a.Igualar;
        modos[a.Modo].IsChecked = true;
        for (var i = 0; i < bandas.Count; i++) bandas[i].Value = a.Bandas[i];
        limpezas[a.Limpeza].IsChecked = true;
        ExplicacaoDaLimpeza.Text = NomesDasLimpezas.First(l => l.Limpeza == a.Limpeza).Explicacao;
        Voz.Value = a.VozDb;
        ValorDaVoz.Text = Math.Abs(a.VozDb) < 0.5 ? "Normal" : $"{a.VozDb:+0;-0} dB";
        AbrirComWindows.IsChecked = InicioComWindows.Ligado;
        MostrarAparelho();
        mostrando = false;
    }

    private void MostrarAparelho()
    {
        var saida = controle.Aparelhos.FirstOrDefault(x => x.Padrao && !x.Entrada);
        var entrada = controle.Aparelhos.FirstOrDefault(x => x.Padrao && x.Entrada);
        NomeDoAparelho.Text = saida?.Nome ?? "";

        string? aviso = null;
        if (controle.Erro != null) aviso = controle.Erro;
        else if (saida is { Pronto: false }) aviso = $"O Autonexo Som ainda não está ativo em {saida.Nome}.";
        else if (entrada is { Pronto: false }) aviso = $"O Autonexo Som ainda não está ativo no microfone {entrada.Nome}.";
        Aviso.Visibility = aviso == null ? Visibility.Collapsed : Visibility.Visible;
        TextoDoAviso.Text = aviso == null || controle.Erro != null
            ? aviso ?? ""
            : aviso + " Ao ativar, o som para por alguns segundos.";
        Ativar.Visibility = controle.Erro == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MostrarProgramas()
    {
        // Não troca a lista enquanto a pessoa arrasta uma barra dela.
        if (Programas.IsMouseCaptureWithin) return;
        IReadOnlyList<Programa> lista;
        try
        {
            lista = sessoes.Ler();
        }
        catch (COMException)
        {
            return; // o aparelho mudou no meio da leitura; a próxima volta acerta
        }
        SemProgramas.Visibility = lista.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Reaproveita as linhas para o foco do teclado não se perder a cada dois segundos.
        var linhas = Programas.Children.Cast<LinhaDePrograma>().ToDictionary(l => l.Chave);
        foreach (var sumiu in linhas.Values.Where(l => lista.All(p => p.Chave != l.Chave))) Programas.Children.Remove(sumiu);
        for (var i = 0; i < lista.Count; i++)
        {
            if (!linhas.TryGetValue(lista[i].Chave, out var linha))
            {
                linha = new LinhaDePrograma(lista[i].Chave);
                Programas.Children.Insert(Math.Min(i, Programas.Children.Count), linha);
            }
            linha.Mostrar(lista[i]);
        }
    }

    // ---- Da tela para os ajustes ----

    private void AoLigar(object remetente, RoutedEventArgs e) => controle.Alterar(a => a.SomLigado = Ligar.IsChecked == true);

    private void AoIgualar(object remetente, RoutedEventArgs e) => controle.Alterar(a => a.Igualar = Igualar.IsChecked == true);

    private void AoMudarVolume(object remetente, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!mostrando) controle.Alterar(a => a.VolumeDb = Volume.Value);
    }

    private void AoMudarVoz(object remetente, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!mostrando) controle.Alterar(a => a.VozDb = Math.Abs(Voz.Value) < 0.5 ? 0 : Voz.Value);
    }

    /// <summary>Mexer em uma barra parte do modo atual e passa para o Manual.</summary>
    private void AoMudarBanda()
    {
        if (mostrando) return;
        var valores = bandas.Select(b => b.Value).ToArray();
        controle.Alterar(a =>
        {
            a.Modo = ModoDeSom.Manual;
            a.Manual = valores;
        });
    }

    private void AoEscutar(object remetente, RoutedEventArgs e)
    {
        if (Escutar.IsChecked != true)
        {
            PararEscuta();
            return;
        }
        try
        {
            escuta.Ligar();
        }
        catch (Exception erro) when (erro is COMException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            PararEscuta("Não deu para abrir o microfone. Confira se ele está ligado e se o Windows permite o uso em Privacidade.");
        }
    }

    private void PararEscuta(string? motivo = null)
    {
        escuta.Desligar();
        Escutar.IsChecked = false;
        ExplicacaoDaEscuta.Text = motivo ?? "Use com fone. Na caixa de som, dá microfonia.";
    }

    private void AoAbrirComWindows(object remetente, RoutedEventArgs e) => InicioComWindows.Ligado = AbrirComWindows.IsChecked == true;

    private async void AoAtivar(object remetente, RoutedEventArgs e)
    {
        PararEscuta();
        Ativar.IsEnabled = false;
        Ativar.Content = "Ativando…";
        await controle.AtivarAparelhos();
        Ativar.Content = "Ativar";
        Ativar.IsEnabled = true;
    }

    // ---- Janela ----

    private void AoTrocarAba(object remetente, RoutedEventArgs e)
    {
        PainelSom.Visibility = Visivel(AbaSom);
        PainelMicrofone.Visibility = Visivel(AbaMicrofone);
        PainelProgramas.Visibility = Visivel(AbaProgramas);
        PainelMais.Visibility = Visivel(AbaMais);
        AcompanharProgramas();

        static Visibility Visivel(ToggleButton aba) => aba.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AoAparecerOuSumir()
    {
        if (IsVisible) controle.ProcurarAparelhos();
        else PararEscuta(); // com a janela escondida, a pessoa não teria como desligar
        AcompanharProgramas();
    }

    private void AcompanharProgramas()
    {
        relogioDosProgramas.IsEnabled = IsVisible && AbaProgramas.IsChecked == true;
        if (relogioDosProgramas.IsEnabled) MostrarProgramas();
    }

    private void AoFechar(object remetente, RoutedEventArgs e) => Close();

    private void AoMinimizar(object remetente, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    /// <summary>Fechar só esconde: o app continua perto do relógio.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }

    private void AoAbrirSite(object remetente, RoutedEventArgs e) => Process.Start(Site);

    private void AoAbrirLicencas(object remetente, RoutedEventArgs e) =>
        Process.Start(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "licencas"));
}
