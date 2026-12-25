using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace MacFiles;

public static class Program
{
    static string _pipe = "MacFiles.Abrir";

    /// <summary>
    /// "pasta": abre nela. "--mostrar arquivo": abre a pasta com ele selecionado. "--fundo": so fica pronto.
    /// "--ligar-pastas" e "--desligar-pastas": pastas comuns abrem direto aqui, ou voltam ao Explorer. "--sair": encerra.
    /// "--depois-de id": espera este processo sair. "--teste pasta": ajustes a parte. "--passos ...": segue os passos e sai.
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        string? After(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        if (args.Contains("--ligar-pastas")) { FolderLink.On = true; return; }
        if (args.Contains("--desligar-pastas")) { FolderLink.On = false; return; }
        var test = After("--teste");
        if (test is not null) { _pipe += ".Teste"; MacBar.Rehearse(); }
        var command = args.Contains("--sair") ? "sair" : args.Contains("--fundo") ? "fundo" : After("--mostrar") is { } f ? "mostrar|" + f
            : After("--pasta") is { } p ? "abrir|" + Whole(p)
            : "abrir|" + (args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "");
        if (After("--depois-de") is { } id && int.TryParse(id, out var old)) Wait(old);
        // Ja esta aberto: um recado basta, sem carregar o resto.
        if (Tell(command) || command == "sair") return;
        Run(args, test is null ? null : Path.GetFullPath(test), command);
    }

    /// <summary>Depois de uma atualizacao: a copia antiga termina de sair.</summary>
    static void Wait(int id)
    {
        try { using var p = Process.GetProcessById(id); p.WaitForExit(20000); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { } // ja saiu
    }

    /// <summary>O Windows passa um disco como "C:\", e a barra escapa as aspas: chega C:".</summary>
    static string Whole(string path) => path.TrimEnd('"') is var p && p.EndsWith(':') ? p + '\\' : p;

    static bool Tell(string command)
    {
        if (!WaitNamedPipeW(@"\\.\pipe\" + _pipe, 1) && System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == 2) return false; // File.Exists se ligaria nele, e contaria como um pedido
        try
        {
            using var c = new NamedPipeClientStream(".", _pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            c.Connect(400);
            AllowSetForegroundWindow(-1);
            c.Write(Encoding.UTF8.GetBytes(command));
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }
    [System.Runtime.InteropServices.DllImport("kernel32", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool WaitNamedPipeW(string name, uint wait);
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(string[] args, string? test, string command)
    {
        Lean.Start();
        var home = test ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".macfiles");
        Settings.Load(home);
        Lang.Folder = home;
        Lang.Start();
        Lang.Everywhere();
        ShellApi.DarkMenus();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (test is null) Zips.Sweep();
        Theme.Start(app);
        if (args.Contains("--passos"))
        {
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
            {
                try { await Trials.Run(test!, args[(Array.IndexOf(args, "--passos") + 1)..]); }
                catch (Exception e) { Trials.Say("ERRO " + e); }
                app.Shutdown();
            });
            app.Run();
            return;
        }
        using var dialogs = new Dialogs { Only = test is null ? null : "prova", Note = test is null ? null : Trials.Note(test), Opened = args.Contains("--auto") ? Trials.Choose : args.Contains("--cancelar") ? async (w, _) => { await Task.Delay(500); w.Close(); } : null };
        using var explorer = new Explorer { Only = test, Note = test is null ? null : Trials.Note(test) };
        Listen(app);
        app.Dispatcher.BeginInvoke(() => Obey(command));
        Updater.Start(() => app.Windows.Cast<Window>().All(w => !w.IsVisible || Browser.IsSpare(w)), test, test is null ? null : Environment.GetEnvironmentVariable("MACFILES_ATUALIZAR_DE") ?? "http://127.0.0.1:9/");
        app.Run();
    }

    static void Obey(string command)
    {
        var cut = command.IndexOf('|');
        var (what, path) = cut < 0 ? (command, "") : (command[..cut], command[(cut + 1)..].Trim('"'));
        if (what == "sair") { Application.Current.Shutdown(); return; }
        if (what == "fundo") { Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Browser.Prepare); return; }
        var show = what == "mostrar" && Path.Exists(path) ? Path.GetFullPath(path) : null;
        Browser.Reveal(show is not null ? Path.GetDirectoryName(show) ?? Folder.Computer : Directory.Exists(path) ? path : Folder.Computer, show);
    }

    static void Listen(Application app)
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(_pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    s.WaitForConnection();
                    using var r = new StreamReader(s, Encoding.UTF8);
                    var text = r.ReadToEnd();
                    if (text != "") app.Dispatcher.BeginInvoke(() => Obey(text)); // alguem que so olhou se estava aberto
                }
                catch (IOException) { Thread.Sleep(200); }
            }
        }) { IsBackground = true };
        t.Start();
    }
}
