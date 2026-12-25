using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MacFiles;

/// <summary>
/// Pastas e discos comuns abrem direto aqui, sem passar pelo Explorer. So no registro da pessoa (HKCU) e so quando ela liga;
/// desligar tira tudo o que foi posto. "explore" fica como esta: e por ele que se abre o Explorer de verdade.
/// </summary>
static class FolderLink
{
    static readonly string[] Kinds = [@"Software\Classes\Directory", @"Software\Classes\Drive"];
    const string Before = "MacFiles.Antes";
    static string Command => $"\"{Environment.ProcessPath}\" --pasta \"%1\"";
    static bool Ours(string? command) => command is not null && command.Contains("MacFiles.exe", StringComparison.OrdinalIgnoreCase);
    static string? Current(string kind) { using var k = Registry.CurrentUser.OpenSubKey(kind + @"\shell\open\command"); return k?.GetValue("") as string; }

    public static bool On
    {
        get => Kinds.All(k => Current(k) == Command);
        set
        {
            foreach (var kind in Kinds) if (value) Link(kind); else Unlink(kind);
            SHChangeNotify(0x08000000, 0, 0, 0);
        }
    }

    static void Link(string kind)
    {
        // Outro explorador ja esta no lugar: nao se passa por cima dele.
        if (Current(kind) is { } other && !Ours(other)) return;
        using var shell = Registry.CurrentUser.CreateSubKey(kind + @"\shell");
        if (shell.GetValue("") is string old && old != "open") shell.SetValue(Before, old);
        using (var c = shell.CreateSubKey(@"open\command"))
        {
            c.SetValue("", Command);
            c.SetValue("DelegateExecute", ""); // sem isto valeria o do Explorer
        }
        shell.SetValue("", "open");
    }

    static void Unlink(string kind)
    {
        if (!Ours(Current(kind))) return;
        using (var shell = Registry.CurrentUser.OpenSubKey(kind + @"\shell", true)!)
        {
            shell.DeleteSubKeyTree("open", false);
            if (shell.GetValue(Before) is string old) { shell.SetValue("", old); shell.DeleteValue(Before); }
            else shell.DeleteValue("", false);
        }
        foreach (var path in new[] { kind + @"\shell", kind })
        {
            using (var k = Registry.CurrentUser.OpenSubKey(path)) if (k is null || k.SubKeyCount + k.ValueCount > 0) return;
            Registry.CurrentUser.DeleteSubKey(path, false);
        }
    }

    [DllImport("shell32")] static extern void SHChangeNotify(int what, uint flags, nint a, nint b);
}
