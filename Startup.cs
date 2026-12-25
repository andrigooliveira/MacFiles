using Microsoft.Win32;

namespace MacFiles;

/// <summary>Abrir com o Windows, em silencio. So muda quando a pessoa liga ou desliga.</summary>
static class Startup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command => $"\"{Environment.ProcessPath}\" --fundo";

    public static bool On
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("MacFiles") as string == Command; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Key); if (value) k.SetValue("MacFiles", Command); else k.DeleteValue("MacFiles", false); }
    }
}
