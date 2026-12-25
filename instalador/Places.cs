using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace MacFiles.Setup;

/// <summary>Onde cada coisa fica. MACFILES_SETUP_TESTE leva tudo para uma pasta de testes e nao mexe no MacFiles aberto.</summary>
public static class Places
{
    static readonly string? Test = Environment.GetEnvironmentVariable("MACFILES_SETUP_TESTE");
    static readonly string EntryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MacFiles" + (Testing ? "-teste" : "");
    const string LinkName = "MacFiles.lnk";

    public static bool Testing => !string.IsNullOrEmpty(Test);

    static string Folder(string test, Environment.SpecialFolder real) => Testing ? Directory.CreateDirectory(Path.Combine(Test, test)).FullName : Environment.GetFolderPath(real);

    /// <summary>Dentro da conta do usuario: nao pede administrador, e o app consegue se atualizar sozinho.</summary>
    public static string DefaultTarget => Path.Combine(Folder("local", Environment.SpecialFolder.LocalApplicationData), "Programs", "MacFiles");
    static string Desktop => Folder("desktop", Environment.SpecialFolder.DesktopDirectory);
    static string Programs => Folder("programas", Environment.SpecialFolder.Programs);

    /// <summary>Ajustes, fixados e icones do usuario.</summary>
    public static string Data => Environment.GetEnvironmentVariable("MACFILES_HOME") ?? Path.Combine(Folder("perfil", Environment.SpecialFolder.UserProfile), ".macfiles");

    // ---- Instalacao registrada no Windows ----

    /// <summary>A pasta instalada, ou null.</summary>
    public static string? Installed()
    {
        using var key = Registry.CurrentUser.OpenSubKey(EntryPath);
        return key?.GetValue("InstallLocation") is string folder && File.Exists(Path.Combine(folder, "MacFiles.exe")) ? folder : null;
    }

    /// <summary>Faz o MacFiles aparecer em Aplicativos instalados.</summary>
    public static void Register(string folder, string version)
    {
        using var key = Registry.CurrentUser.CreateSubKey(EntryPath);
        key.SetValue("DisplayName", "MacFiles");
        key.SetValue("DisplayVersion", version);
        key.SetValue("Publisher", "Andrigo Oliveira");
        key.SetValue("DisplayIcon", Path.Combine(folder, "MacFiles.exe"));
        key.SetValue("InstallLocation", folder);
        key.SetValue("UninstallString", $"\"{Path.Combine(folder, "Desinstalar.exe")}\"");
        key.SetValue("URLInfoAbout", "https://github.com/andrigooliveira/MacFiles");
        key.SetValue("EstimatedSize", (int)(new DirectoryInfo(folder).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024));
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
    }

    public static void Unregister(string folder)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(EntryPath))
            if (key?.GetValue("InstallLocation") is not string registered || !Same(registered, folder)) return;
        Registry.CurrentUser.DeleteSubKeyTree(EntryPath, false);
    }

    public static bool Same(string a, string b) =>
        Path.GetFullPath(a).TrimEnd('\\').Equals(Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // ---- Atalhos ----

    static string[] LinksIn(string folder) => Directory.GetFiles(folder, "*.lnk")
        .Where(l => ShellLink.Target(l) is { Length: > 0 } t && Path.GetFileName(t).Equals("MacFiles.exe", StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>A mesma entrada do registro que os Ajustes do app ligam e desligam.</summary>
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string RunName = "MacFiles" + (Testing ? "-teste" : "");

    static string? StartupCommand { get { using var key = Registry.CurrentUser.OpenSubKey(RunPath); return key?.GetValue(RunName) as string; } }

    public static bool StartsWithWindows => StartupCommand is not null;

    public static bool OnDesktop => LinksIn(Desktop).Length > 0;

    public static void WriteLinks(string folder, bool desktop, bool startup)
    {
        var exe = Path.Combine(folder, "MacFiles.exe");
        ShellLink.Create(Path.Combine(Programs, LinkName), exe);
        if (desktop) ShellLink.Create(Path.Combine(Desktop, LinkName), exe);
        using var key = Registry.CurrentUser.CreateSubKey(RunPath);
        if (startup) key.SetValue(RunName, $"\"{exe}\" --fundo");
        else key.DeleteValue(RunName, false);
    }

    // ---- Pastas que abrem no MacFiles (FolderLink.cs) ----

    static readonly string Classes = Testing ? @"Software\MacFiles-teste\" : @"Software\Classes\";
    const string Before = "MacFiles.Antes";
    static string? FolderCommand(string kind) { using var k = Registry.CurrentUser.OpenSubKey(Classes + kind + @"\shell\open\command"); return k?.GetValue("") as string; }

    /// <summary>Quem ja abre pastas em outra copia do MacFiles passa a abrir nesta.</summary>
    public static void TakeFolders(string folder)
    {
        foreach (var kind in new[] { "Directory", "Drive" })
        {
            if (FolderCommand(kind) is not { } now || now.IndexOf("MacFiles.exe", StringComparison.OrdinalIgnoreCase) < 0) continue;
            using var k = Registry.CurrentUser.OpenSubKey(Classes + kind + @"\shell\open\command", true);
            k.SetValue("", $"\"{Path.Combine(folder, "MacFiles.exe")}\" --pasta \"%1\"");
        }
    }

    /// <summary>As pastas voltam para o Explorer. Sem isto, elas parariam de abrir depois de o programa sair.</summary>
    public static void GiveFoldersBack(string folder)
    {
        foreach (var kind in new[] { "Directory", "Drive" })
        {
            if (FolderCommand(kind) is not { } now || !Runs(now, folder)) continue;
            using (var shell = Registry.CurrentUser.OpenSubKey(Classes + kind + @"\shell", true))
            {
                shell.DeleteSubKeyTree("open", false);
                if (shell.GetValue(Before) is string old) { shell.SetValue("", old); shell.DeleteValue(Before); }
                else shell.DeleteValue("", false);
            }
            foreach (var path in new[] { Classes + kind + @"\shell", Classes + kind })
            {
                using (var k = Registry.CurrentUser.OpenSubKey(path)) if (k is null || k.SubKeyCount + k.ValueCount > 0) break;
                Registry.CurrentUser.DeleteSubKey(path, false);
            }
        }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    [System.Runtime.InteropServices.DllImport("shell32")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);

    /// <summary>O comando, com aspas e opcoes, e do programa desta pasta?</summary>
    static bool Runs(string command, string folder) => command.Split('"') is { Length: > 1 } parts && Same(Path.GetDirectoryName(parts[1]), folder);

    /// <summary>Tira so os atalhos que levam a esta pasta.</summary>
    public static void RemoveLinks(string folder)
    {
        foreach (var place in new[] { Desktop, Programs })
            foreach (var link in LinksIn(place))
                if (Same(Path.GetDirectoryName(ShellLink.Target(link)), folder)) File.Delete(link);
        if (StartupCommand is { } command && Runs(command, folder))
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunPath, true);
            key.DeleteValue(RunName, false);
        }
    }
}
