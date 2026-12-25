using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.CSharp.RuntimeBinder;

namespace MacFiles;

/// <summary>
/// Fica no lugar das janelas do Explorer: Win+E, pastas abertas por outros programas e "mostrar na pasta". A janela do Explorer
/// nasce transparente, diz qual pasta e qual arquivo ia mostrar, e se fecha. O que so ele sabe mostrar volta a aparecer.
/// </summary>
sealed class Explorer : IDisposable
{
    delegate void Ev(nint hook, uint ev, nint h, int obj, int child, uint thread, uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint a, uint b, nint module, Ev f, uint pid, uint tid, uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint h);

    const string Class = "CabinetWClass";
    /// <summary>Este Computador, Inicio e Acesso rapido: as telas de entrada do Explorer.</summary>
    static readonly string[] Doors = ["::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}", "::{679F85CB-0220-4080-B29B-5540CC05AAB6}"];
    static long _passUntil;

    const uint Created = 0x8000, Shown = 0x8002, Uncloaked = 0x8018;
    Ev? _seen;
    readonly List<nint> _hooks = [];
    /// <summary>Transparentes por nossa causa. true: ja estamos cuidando dela.</summary>
    readonly Dictionary<nint, bool> _faded = [];
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    Dispatcher _own = null!;
    /// <summary>Em teste, so pastas dentro desta.</summary>
    public string? Only { get; init; }
    public Action<string>? Note { get; init; }

    public Explorer()
    {
        // Se o app caiu com uma janela escondida, ela volta agora.
        foreach (var h in Native.TopWindows()) if (Native.ClassOf(h) == Class && Native.IsFaded(h)) Native.Fade(h, false);
        // Em uma linha so dela: a janela do Explorer some a tempo mesmo com a nossa tela ocupada.
        using var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            _own = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_own));
            _seen = See;
            foreach (var e in new[] { Created, Shown, Uncloaked }) _hooks.Add(SetWinEventHook(e, e, 0, _seen, 0, 0, 2));
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Explorer", Priority = ThreadPriority.AboveNormal };
        t.Start();
        ready.Wait();
        Sync();
        Settings.Changed += Sync;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Release();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Release();
        // A primeira conversa com o Explorer e lenta: feita agora, nao atrasa a primeira janela.
        _ = Places.OnSta(() => Find(0) is null, true);
    }

    /// <summary>O Windows 11 deixa uma janela do Explorer pronta e escondida, para o Win+E. Ela ja fica transparente.</summary>
    void Sync() => _own.BeginInvoke(() =>
    {
        if (!Settings.Current.Explorer) { Release(); return; }
        foreach (var h in Native.TopWindows()) if (Native.ClassOf(h) == Class && !Native.OnScreen(h)) Hide(h);
    });

    bool Hide(nint h)
    {
        lock (_faded) if (_faded.ContainsKey(h)) return true;
        if (!Native.Fade(h, true)) return false;
        lock (_faded) _faded[h] = false;
        return true;
    }

    void Show(nint h)
    {
        lock (_faded) if (!_faded.Remove(h)) return;
        if (Native.IsWindow(h)) Native.Fade(h, false);
    }

    /// <summary>Abre no Explorer de verdade, sem trocar.</summary>
    public static void Real(string path)
    {
        _passUntil = Environment.TickCount64 + 4000;
// "explore" nunca e trocado; explorer.exe com a pasta poderia voltar para ca.
        Process.Start(path == Folder.Computer
            ? new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:MyComputerFolder")
            : new ProcessStartInfo(path) { Verb = "explore", UseShellExecute = true });
    }

    void See(nint hook, uint ev, nint h, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0 || !Settings.Current.Explorer || Native.ClassOf(h) != Class) return;
        var pass = Environment.TickCount64 < _passUntil;
        if (ev == Created) { if (!pass) Hide(h); return; }
        if (!Native.OnScreen(h)) return;
        bool known, busy;
        lock (_faded) known = _faded.TryGetValue(h, out busy);
        // Uma janela que a pessoa ja usava so voltou de minimizada.
        if (!known || busy) return;
        if (pass) { _passUntil = 0; Show(h); return; }
        lock (_faded) _faded[h] = true;
        _own.BeginInvoke(() => Take(h));
    }

    async void Take(nint h)
    {
        var clock = Stopwatch.StartNew();
        var path = await Places.OnSta(() => PathOf(h), null);
        var read = clock.ElapsedMilliseconds;
        var folder = path is null ? null : Doors.Contains(path, StringComparer.OrdinalIgnoreCase) ? Folder.Computer : Path.IsPathRooted(path) && await Task.Run(() => Directory.Exists(path)) ? path : null;
        if (folder is null || (Only is not null && folder != Folder.Computer && !folder.StartsWith(Only, StringComparison.OrdinalIgnoreCase)))
        {
            // Painel de Controle, Lixeira, um zip, uma biblioteca: fica o Explorer.
            Show(h);
            if (Native.OnScreen(h)) Native.Front(h);
            Note?.Invoke($"explorer: fica o do Windows ({(Only is null || folder is null ? path ?? "sem resposta" : "fora do teste")}) em {clock.ElapsedMilliseconds} ms");
            return;
        }
        var tab = await _ui.InvokeAsync(() => Browser.Reveal(folder), DispatcherPriority.Send);
        Note?.Invoke($"explorer: {folder} em {clock.ElapsedMilliseconds} ms, {read} para saber a pasta");
        // Quem pede "mostrar na pasta" so escolhe o arquivo depois que a janela abre.
        var chosen = folder == Folder.Computer ? null : await Places.OnSta(() => ChosenIn(h), null);
        if (chosen is not null) { _ = _ui.InvokeAsync(() => tab.SelectWhenThere(chosen)); Note?.Invoke($"explorer: escolhido {Path.GetFileName(chosen)} em {clock.ElapsedMilliseconds} ms"); }
        if (Native.IsWindow(h)) Native.PostMessageW(h, 0x10, 0, 0);
        await Task.Delay(1500);
        if (Native.OnScreen(h) && Native.ClassOf(h) == Class) { Show(h); return; } // nao quis fechar: nao pode ficar invisivel
        lock (_faded) if (Native.IsWindow(h)) _faded[h] = false; else _faded.Remove(h);
    }

    static dynamic? Find(nint h)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (dynamic w in shell.Windows()) if (w is not null && (long)w.HWND == h) return w;
        return null;
    }

    static string? PathOf(nint h)
    {
        for (var c = Stopwatch.StartNew(); c.ElapsedMilliseconds < 4000 && Native.IsWindow(h); Thread.Sleep(6))
            try
            {
                if (Find(h) is not { } w) continue;
                // O endereco fica pronto antes do conteudo; pastas sem caminho so tem o segundo.
                if (w.LocationURL is string { Length: > 0 } url && url.StartsWith("file:")) return new Uri(url).LocalPath;
                if (w.Document?.Folder?.Self?.Path is string { Length: > 0 } path) return path;
            }
            catch (Exception e) when (e is COMException or InvalidComObjectException or RuntimeBinderException or InvalidCastException or UriFormatException) { } // ainda abrindo
        return null;
    }

    static string? ChosenIn(nint h)
    {
        dynamic? w = null;
        for (var c = Stopwatch.StartNew(); c.ElapsedMilliseconds < 900 && Native.IsWindow(h); Thread.Sleep(30))
            try
            {
                w ??= Find(h);
                dynamic? items = w?.Document?.SelectedItems();
                if (items is not null && (int)items.Count > 0) return (string)items.Item(0).Path;
            }
            catch (Exception e) when (e is COMException or InvalidComObjectException or RuntimeBinderException or InvalidCastException) { w = null; }
        return null;
    }

    void Release()
    {
        List<nint> all;
        lock (_faded) { all = [.. _faded.Keys]; _faded.Clear(); }
        foreach (var h in all) if (Native.IsWindow(h)) Native.Fade(h, false);
    }

    public void Dispose()
    {
        Settings.Changed -= Sync;
        _own.Invoke(() => { foreach (var h in _hooks) UnhookWinEvent(h); });
        Release();
        _own.BeginInvokeShutdown(DispatcherPriority.Normal);
    }
}
