using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AutonexoSom.Audio;

namespace AutonexoSom;

/// <summary>Um programa na aba Programas: ícone, nome, volume e mudo.</summary>
public sealed class LinhaDePrograma : Grid
{
    private static readonly Dictionary<string, ImageSource?> Icones = new();

    private readonly TextBlock nome;
    private readonly TextBlock valor;
    private readonly Slider barra;
    private readonly System.Windows.Controls.Image icone;
    private Programa? programa;
    private bool mostrando;

    public LinhaDePrograma(string chave)
    {
        Chave = chave;
        Margin = new Thickness(0, 0, 6, 16);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        icone = Por(new System.Windows.Controls.Image { Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Left }, 0, 0);
        SetRowSpan(icone, 2);
        nome = Por(new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold }, 0, 1);
        barra = Por(new Slider { Minimum = 0, Maximum = 1, SmallChange = 0.02, LargeChange = 0.1 }, 1, 1);
        // O número também é o botão de mudo.
        valor = new TextBlock { FontSize = 13 };
        var mudo = Por(new Button
        {
            Content = valor, Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Clique para calar ou voltar o som",
            Padding = new Thickness(8, 4, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Right,
        }, 1, 2);
        valor.SetResourceReference(TextBlock.ForegroundProperty, "Texto");

        barra.ValueChanged += (_, _) => Alterar(p =>
        {
            p.Volume = (float)barra.Value;
            p.Mudo = false;
        });
        mudo.Click += (_, _) => Alterar(p => p.Mudo = !p.Mudo);
    }

    public string Chave { get; }

    public void Mostrar(Programa novo)
    {
        programa = novo;
        mostrando = true;
        nome.Text = novo.Nome;
        AutomationProperties.SetName(barra, $"Volume de {novo.Nome}");
        icone.Source = IconeDe(novo.Caminho);
        barra.Value = novo.Volume;
        barra.Opacity = novo.Mudo ? 0.4 : 1;
        valor.Text = novo.Mudo ? "Mudo" : $"{novo.Volume * 100:0}%";
        mostrando = false;
    }

    private void Alterar(Action<Programa> mudanca)
    {
        if (mostrando || programa == null) return;
        try
        {
            mudanca(programa);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return; // o programa acabou de fechar; a próxima leitura tira a linha
        }
        Mostrar(programa);
    }

    private T Por<T>(T elemento, int linha, int coluna) where T : UIElement
    {
        SetRow(elemento, linha);
        SetColumn(elemento, coluna);
        Children.Add(elemento);
        return elemento;
    }

    private static ImageSource? IconeDe(string? caminho)
    {
        if (caminho == null) return null;
        if (Icones.TryGetValue(caminho, out var pronto)) return pronto;
        ImageSource? imagem = null;
        try
        {
            using var icone = Icon.ExtractAssociatedIcon(caminho);
            if (icone != null)
            {
                imagem = Imaging.CreateBitmapSourceFromHIcon(icone.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                imagem.Freeze();
            }
        }
        catch (Exception e) when (e is ArgumentException or System.IO.IOException)
        {
            // sem ícone, a linha continua funcionando
        }
        return Icones[caminho] = imagem;
    }
}
