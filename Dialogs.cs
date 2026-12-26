using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MacFiles;

/// <summary>
/// Troca as janelas de Abrir e Salvar dos outros programas. Nada entra no programa: a janela do Windows continua la, transparente,
/// e recebe de volta o caminho escolhido, como se a pessoa o tivesse digitado. Assim serve para todo programa, novo ou antigo.
/// </summary>
sealed class Dialogs : IDisposable
{
    delegate void Ev(nint hook, uint ev, nint h, int obj, int child, uint thread, uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint a, uint b, nint module, Ev f, uint pid, uint tid, uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint h);

    const int OpenName = 1148, SaveName = 1001, FolderName = 1152, OpenTypes = 1136;
    readonly Ev _seen;
    readonly nint[] _hooks;
    readonly Dictionary<nint, Browser?> _taken = [];
    /// <summary>As que devem continuar transparentes.</summary>
    readonly HashSet<nint> _hidden = [];
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    /// <summary>Em teste, so estes programas.</summary>
    public string? Only { get; init; }
    public Action<string>? Note { get; init; }
    public Action<Browser, Picker>? Opened { get; init; }

    public Dialogs()
    {
        // Se o app caiu com uma janela escondida, ela volta agora.
        foreach (var h in Native.TopWindows()) if (Native.ClassOf(h) == "#32770" && Native.IsFaded(h)) Native.Fade(h, false);
        _seen = See;
        const uint created = 0x8000, destroyed = 0x8001, front = 3, skipOwn = 2;
        _hooks = [SetWinEventHook(created, destroyed, 0, _seen, 0, 0, skipOwn), SetWinEventHook(front, front, 0, _seen, 0, 0, skipOwn)];
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Release();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Release();
    }

    void See(nint hook, uint ev, nint h, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0) return;
        if (ev == 0x8001) { if (_taken.Remove(h, out var gone)) gone?.Close(); return; }
        // Clicar no programa de baixo ativa a janela transparente dele: quem deve aparecer e a nossa.
        if (ev == 3) { if (_taken.TryGetValue(h, out var b) && b is { IsVisible: true }) Native.Front(new WindowInteropHelper(b).Handle); return; }
        if (!Settings.Current.Dialogs || Native.ClassOf(h) != "DUIViewWndClassName") return;
        var dialog = Native.GetAncestor(h, 2);
        if (_taken.ContainsKey(dialog) || Native.ClassOf(dialog) != "#32770") return;
        Native.GetWindowThreadProcessId(dialog, out var pid);
        string program;
        try { using var p = Process.GetProcessById(pid); program = p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return; }
        if (Only is not null ? program != Only : Settings.Current.KeepDialogs.Contains(program, StringComparer.OrdinalIgnoreCase)) return;
        if (!Native.Fade(dialog, true)) return; // programa de administrador: fica a do Windows
        _taken[dialog] = null;
        Guard(dialog);
        Take(dialog);
    }

    /// <summary>O programa, o Windows ou outro app pode refazer o estilo da janela depois de escondida, e ela apareceria junto da nossa.</summary>
    async void Guard(nint dialog)
    {
        _hidden.Add(dialog);
        for (var i = 0; _hidden.Contains(dialog) && Native.IsWindow(dialog); i++)
        {
            if (!Native.IsFaded(dialog)) { Native.Fade(dialog, true); Note?.Invoke("a do Windows voltou a aparecer: escondida de novo"); }
            await Task.Delay(i < 100 ? 15 : 60); // quase sempre e no comeco
        }
        _hidden.Remove(dialog);
    }

    void Unhide(nint dialog) { _hidden.Remove(dialog); if (Native.IsWindow(dialog)) Native.Fade(dialog, false); }

    sealed record Facts(Pick Kind, nint Name, nint Types, string Title, string Ok, string Text, string Start, List<(string, string[])> Filters, int Index);

    async void Take(nint dialog)
    {
        var clock = Stopwatch.StartNew();
        Facts? facts = null;
        try { facts = await Task.Run(() => Read(dialog)); }
        catch (Exception e) { Note?.Invoke("leitura: " + e.Message); }
        if (!Native.IsWindow(dialog)) { _taken.Remove(dialog); return; }
        if (facts is null) { Unhide(dialog); Note?.Invoke("fica a do Windows"); return; } // tem algo que nao sabemos mostrar

        Browser? window = null;
        var sent = false;
        void Reveal() { sent = true; Unhide(dialog); _taken.Remove(dialog); window!.Close(); Native.Front(dialog); }
        var picker = new Picker
        {
            Kind = facts.Kind, Name = facts.Text, Ok = facts.Ok, Filters = facts.Filters, Index = facts.Index,
            Filtered = i =>
            {
                if (facts.Types == 0) return;
                Native.Send(facts.Types, 0x14E, i);
                foreach (var code in new[] { 1, 9 }) Native.PostMessageW(Native.GetParent(facts.Types), 0x111, code << 16 | (Native.GetDlgCtrlID(facts.Types) & 0xFFFF), facts.Types);
            },
            Original = Reveal,
            Done = async paths =>
            {
                sent = true;
                var text = paths.Count == 1 ? paths[0] : string.Join(" ", paths.Select(p => $"\"{p}\""));
                window!.Hide();
                Native.Front(dialog); // para uma pergunta como "substituir?" aparecer na frente
                await Task.Run(() => Native.SetText(facts.Name, text));
                Native.PostMessageW(Native.GetDlgItem(dialog, 1), 0xF5, 0, 0); // um clique: o comando direto nao serve na escolha de pasta
                // O programa pode perguntar algo ou recusar o arquivo. Se recusar, a nossa janela volta.
                var idle = 0;
                while (Native.IsWindow(dialog) && idle < 16)
                {
                    await Task.Delay(50);
                    var asking = Native.Popup(dialog);
                    if (asking && idle > 0) Note?.Invoke($"  o programa perguntou algo; na frente: {Native.GetWindow(Native.GetForegroundWindow(), 4) == dialog}");
                    idle = asking ? 0 : idle + 1;
                }
                if (!Native.IsWindow(dialog)) { _taken.Remove(dialog); window.Close(); return; }
                sent = false;
                window.Show();
                Native.Lead(new WindowInteropHelper(window).Handle);
            }
        };
        window = Browser.Take(facts.Start, null, picker);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowInTaskbar = false;
        if (facts.Title != "") window.Title = facts.Title;
        Place(window, dialog);
        window.Closed += (_, _) => { if (!sent && Native.IsWindow(dialog)) { Native.PostMessageW(dialog, 0x111, 2, 0); _taken.Remove(dialog); Later(dialog); } };
        window.Closed += (_, _) => _ui.BeginInvoke(DispatcherPriority.ApplicationIdle, Browser.Prepare);
        _taken[dialog] = window;
        window.Show();
        Native.Lead(new WindowInteropHelper(window).Handle);
        Note?.Invoke($"{facts.Kind} em {clock.ElapsedMilliseconds} ms; pasta {facts.Start}; tipos {facts.Filters.Count}");
        Opened?.Invoke(window, picker);
        if (facts.Kind == Pick.Open && await Task.Run(() => TakesMany(dialog))) picker.Many = window.Current.View.Many = true;
        Note?.Invoke("varios: " + picker.Many);
    }

    /// <summary>Se o programa nao aceitou cancelar, a janela dele nao pode ficar escondida.</summary>
    async void Later(nint dialog) { await Task.Delay(1200); if (!_taken.ContainsKey(dialog)) Unhide(dialog); }

    static void Place(Window w, nint dialog)
    {
        var owner = Native.GetWindow(dialog, 4);
        Native.GetWindowRect(owner != 0 && Native.IsWindowVisible(owner) ? owner : dialog, out var r);
        var (work, scale) = Native.MonitorOf(r);
        double width = w.Width * scale, height = w.Height * scale;
        var x = Math.Clamp(r.Left + (r.Width - width) / 2, work.Left, Math.Max(work.Left, work.Right - width));
        var y = Math.Clamp(r.Top + (r.Height - height) / 2, work.Top, Math.Max(work.Top, work.Bottom - height));
        // Duas vezes: ao trocar de monitor, a escala da janela muda no caminho.
        var h = new WindowInteropHelper(w).EnsureHandle();
        for (var i = 0; i < 2; i++) Native.SetWindowPos(h, 0, (int)x, (int)y, (int)width, (int)height, 0x14);
    }

    /// <summary>O que o programa pediu. null: ha campos que a nossa janela nao mostraria.</summary>
    static Facts? Read(nint dialog)
    {
        var clock = Stopwatch.StartNew();
        List<(nint H, string Class, int Id)> all = [];
        nint name = 0;
        while (clock.ElapsedMilliseconds < 3000 && Native.IsWindow(dialog))
        {
            all = [.. Native.Children(dialog).Where(Native.IsWindowVisible).Select(c => (c, Native.ClassOf(c), Native.GetDlgCtrlID(c)))];
            name = all.FirstOrDefault(c => c.Class == "Edit" && c.Id is OpenName or SaveName or FolderName).H;
            if (name != 0 && Native.IsWindowVisible(dialog)) break;
            Thread.Sleep(4);
        }
        if (name == 0) return null;
        var kind = Native.GetDlgCtrlID(name) switch { FolderName => Pick.Folder, SaveName => Pick.Save, _ => Pick.Open };
        var nameBox = Native.GetParent(name);
        var combos = all.Where(c => c.Class == "ComboBox" && c.H != nameBox && c.Id != OpenName).ToList();
        var types = kind == Pick.Folder ? 0 : combos.FirstOrDefault(c => c.Id == OpenTypes).H is var o and not 0 ? o : combos.FirstOrDefault().H;
        // Caixas e botoes que o programa acrescentou, como a codificacao do Bloco de Notas.
        var extra = all.Any(c => c.Class == "Button" && c.Id is not (0 or 1 or 2)) || combos.Any(c => c.H != types) || all.Any(c => c.Class == "Edit" && c.H != name);
        if (extra) return null;

        var filters = new List<(string, string[])>();
        var index = 0;
        if (types != 0)
        {
            var n = Math.Min((int)Native.Send(types, 0x146), 200);
            for (var i = 0; i < n; i++) { var t = Native.ComboText(types, i); filters.Add((t, Patterns(t))); }
            index = Math.Max(0, (int)Native.Send(types, 0x147));
        }
        string where = "";
        for (var i = 0; i < 40 && where == ""; i++)
        {
            where = all.Where(c => c.Class == "ToolbarWindow32" && c.Id == 1001).Select(c => Native.TextOf(c.H)).FirstOrDefault(t => t.Contains(": ")) ?? "";
            if (where != "") break;
            Thread.Sleep(5);
            all = [.. Native.Children(dialog).Select(c => (c, Native.ClassOf(c), Native.GetDlgCtrlID(c)))];
        }
        var ok = Native.TextOf(Native.GetDlgItem(dialog, 1)).Replace("&", "");
        return new(kind, name, types, Native.TextOf(dialog), ok, Native.TextOf(name), StartOf(where[(where.IndexOf(": ") + 2 is var cut and > 1 ? cut : 0)..]), filters, index);
    }

    static string[] Patterns(string label) => Regex.Matches(label, @"\*\.[\w*?\-+~]+|\*(?=[;,)\s]|$)").Select(m => m.Value).Distinct().ToArray();

    /// <summary>O Windows escreve "Documentos" no lugar do caminho das pastas conhecidas.</summary>
    static string StartOf(string text)
    {
        if (Path.IsPathRooted(text) && Directory.Exists(text)) return text;
        var known = Places.Home();
        var name = text.Split('\\')[^1];
        if (known.FirstOrDefault(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) is { } k) return k.Path;
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (Directory.Exists(Path.Combine(user, text)) && text != "") return Path.Combine(user, text);
        return known.FirstOrDefault(p => p.Icon == "document")?.Path ?? user;
    }

    static bool TakesMany(nint dialog)
    {
        try
        {
            var list = AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "UIItemsView"));
            return list?.TryGetCurrentPattern(SelectionPattern.Pattern, out var p) == true && ((SelectionPattern)p).Current.CanSelectMultiple;
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException) { return false; }
    }

    void Release() { foreach (var h in _taken.Keys.Union(_hidden).ToList()) Unhide(h); }
    public void Dispose() { foreach (var h in _hooks) UnhookWinEvent(h); Release(); }
}
