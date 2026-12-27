using System.Reflection;
using Microsoft.Win32;

namespace AutonexoSom.Sistema;

public static class InicioComWindows
{
    public const string Argumento = "--perto-do-relogio";
    private const string Chave = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Nome = "Autonexo Som";

    public static bool Ligado
    {
        get
        {
            using var chave = Registry.CurrentUser.OpenSubKey(Chave);
            return chave?.GetValue(Nome) != null;
        }
        set
        {
            using var chave = Registry.CurrentUser.CreateSubKey(Chave);
            if (value) chave.SetValue(Nome, $"\"{Assembly.GetExecutingAssembly().Location}\" {Argumento}");
            else chave.DeleteValue(Nome, throwOnMissingValue: false);
        }
    }
}
