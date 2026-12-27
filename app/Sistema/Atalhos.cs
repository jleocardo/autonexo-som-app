using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AutonexoSom.Sistema;

/// <summary>Atalhos que funcionam com qualquer programa na frente. Todos com Ctrl + Alt.</summary>
public sealed class Atalhos : IDisposable
{
    private const int MensagemDeAtalho = 0x0312;
    private const uint CtrlAlt = 0x0001 | 0x0002;

    private readonly HwndSource janela;
    private readonly Dictionary<int, Action> acoes = new();

    public Atalhos()
    {
        // Janela só de mensagens: os atalhos valem mesmo com a tela do app fechada.
        janela = new HwndSource(new HwndSourceParameters("AutonexoSomAtalhos") { ParentWindow = new IntPtr(-3) });
        janela.AddHook(Receber);
    }

    /// <summary>Devolve falso quando outro programa já usa o atalho.</summary>
    public bool Registrar(System.Windows.Forms.Keys tecla, Action acao)
    {
        var id = acoes.Count + 1;
        acoes[id] = acao;
        return RegisterHotKey(janela.Handle, id, CtrlAlt, (uint)tecla);
    }

    private IntPtr Receber(IntPtr hwnd, int mensagem, IntPtr id, IntPtr dado, ref bool tratada)
    {
        if (mensagem == MensagemDeAtalho && acoes.TryGetValue(id.ToInt32(), out var acao))
        {
            acao();
            tratada = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in acoes.Keys) UnregisterHotKey(janela.Handle, id);
        janela.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr janela, int id, uint modificadores, uint tecla);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr janela, int id);
}
