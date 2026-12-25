using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Microsoft.Win32;

namespace MacFiles;

/// <summary>O MacBar, se estiver aberto neste computador. Sem ele, nada disto aparece.</summary>
static class MacBar
{
    static string _pipe = "MacBar.Dock";
    public static void Rehearse() => _pipe = "MacBar.Dock.Teste";

    /// <summary>Aberto, e em uma versao que atende.</summary>
    public static bool Here
    {
        get
        {
            try { return Directory.EnumerateFiles(@"\\.\pipe\", _pipe).Any(); }
            catch (IOException) { return false; }
        }
    }

    /// <summary>O canal do Dock nasceu nesta versao dele.</summary>
    public static readonly Version Needs = new(1, 18, 0);

    /// <summary>Onde o MacBar esta: a pasta que a pessoa mostrou, o que esta aberto, o que o instalador anotou ou o lugar de sempre.</summary>
    public static (string Exe, Version Version)? Find()
    {
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MacBar";
        IEnumerable<string?> Places()
        {
            yield return Settings.Current.MacBarFolder;
            yield return Running();
            yield return Registry.GetValue(@"HKEY_CURRENT_USER\" + key, "InstallLocation", null) as string;
            yield return Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, "InstallLocation", null) as string;
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MacBar");
        }
        foreach (var place in Places()) if (In(place) is { } found) return found;
        return null;
    }

    public static (string Exe, Version Version)? In(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var exe = Path.Combine(folder.Trim('"'), "MacBar.exe");
        if (!File.Exists(exe)) return null;
        var v = FileVersionInfo.GetVersionInfo(exe);
        return (exe, new(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart));
    }

    static string? Running()
    {
        foreach (var p in Process.GetProcessesByName("MacBar"))
            using (p)
                try { return Path.GetDirectoryName(p.MainModule?.FileName); }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { } // aberto como administrador, ou fechou agora
        return null;
    }

    public static bool CanPin(Entry e) => e.IsFolder || e.Extension == ".exe";

    public static async void Pin(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
            try
            {
                await using var c = new NamedPipeClientStream(".", _pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await c.ConnectAsync(1500);
                await c.WriteAsync(Encoding.UTF8.GetBytes(path));
            }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return; } // fechou neste instante
    }
}
