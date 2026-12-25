using System.Windows.Threading;

namespace MacFiles;

/// <summary>Uma pasta aberta: o caminho, por onde se passou e a lista.</summary>
sealed class Tab : IDisposable
{
    // As ultimas pastas vistas aparecem na hora, enquanto a leitura nova confere se algo mudou.
    static readonly Dictionary<string, Entry[]> Seen = new(StringComparer.OrdinalIgnoreCase);
    static readonly Queue<string> SeenOrder = new();

    readonly Stack<(string Path, double Offset)> _back = new(), _forward = new();
    readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(140) }, _dig = new() { Interval = TimeSpan.FromMilliseconds(260) };
    FileSystemWatcher? _watch;
    CancellationTokenSource _stop = new();
    Entry[] _all = [];
    string? _selectNext;

    public FileView View { get; } = new();
    public string Path { get; private set; } = Folder.Computer;
    /// <summary>Dentro de um zip: da para olhar e tirar, e nao para mudar.</summary>
    public bool InZip { get; private set; }
    public string Title => Folder.TitleOf(Path);
    public string Query { get; private set; } = "";
    public string Trouble { get; private set; } = "";
    public bool Busy { get; private set; }
    public bool CanBack => _back.Count > 0;
    public bool CanForward => _forward.Count > 0;
    /// <summary>Em uma janela de escolha, os arquivos que servem.</summary>
    public Func<Entry, bool>? Filter { get; set { field = value; Refilter(); } }
    public event Action? Changed;
    /// <summary>Quanto a ultima pasta levou para ler e ordenar.</summary>
    public double LastMs { get; private set; }

    public Tab()
    {
        _settle.Tick += (_, _) => { _settle.Stop(); _ = Read(true); };
        _dig.Tick += (_, _) => { _dig.Stop(); Dig(); };
        Look();
    }

    public void Look()
    {
        var s = Settings.Current;
        (View.Mode, View.IconSize, View.Sort, View.Descending) = (s.Mode, s.IconSize, s.Sort, s.Descending);
    }

    public Task Go(string path, string? select = null, bool remember = true)
    {
        path = path == Folder.Computer ? path : System.IO.Path.GetFullPath(path);
        if (path.Length == 2 && path[1] == ':') path += "\\";
        if (path.Length > 3 && path != Folder.Computer) path = path.TrimEnd('\\');
        if (remember && path != Path) { _back.Push((Path, View.Offset)); _forward.Clear(); }
        _selectNext = select;
        return Enter(path, 0);
    }

    public void Back() { if (_back.TryPop(out var p)) { _forward.Push((Path, View.Offset)); _selectNext = Path; _ = Enter(p.Path, p.Offset); } }
    public void Forward() { if (_forward.TryPop(out var p)) { _back.Push((Path, View.Offset)); _ = Enter(p.Path, p.Offset); } }
    public void Up() { if (Folder.Parent(Path) is { } up) _ = Go(up, Path); }
    public void Start(string path) => (Path, _) = (path, 0);

    async Task Enter(string path, double offset)
    {
        Path = View.Here = path;
        View.InZip = InZip = Zips.Has(path);
        Query = "";
        View.ShowWhere = false;
        Trouble = "";
        Pictures.Forget();
        var known = Seen.TryGetValue(path, out var old);
        if (known) { _all = [.. old!.Select(e => e.Copy())]; Place(false); View.Restore(offset); Choose(); }
        Watch();
        Changed?.Invoke();
        await Read(known);
        if (!known && offset > 0) View.Restore(offset);
    }

    /// <summary>Le de novo a pasta atual.</summary>
    public async Task Read(bool keep)
    {
        if (Query != "") return;
        _stop.Cancel();
        _stop = new();
        var stop = _stop.Token;
        var s = Settings.Current;
        var path = Path;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Busy = true;
        Entry[] items;
        try
        {
            items = await Task.Run(() => { var r = Folder.Read(path, s.ShowHidden); Folder.Sort(r, s.Sort, s.Descending, s.GroupOf(path)); return r; }, stop);
            if (stop.IsCancellationRequested) return;
            Trouble = "";
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidDataException)
        {
            if (stop.IsCancellationRequested) return;
            items = [];
            Trouble = e is InvalidDataException ? Tr("Este zip está danificado ou incompleto.") : e is UnauthorizedAccessException ? Tr("O Windows não deixa abrir esta pasta.") : e is DirectoryNotFoundException ? Tr("Esta pasta não existe mais.") : Tr("Não deu para abrir esta pasta.");
        }
        LastMs = clock.Elapsed.TotalMilliseconds;
        Busy = false;
        if (Trouble == "") Remember(path, items);
        if (!keep || !Same(_all, items)) { _all = items; Place(keep); }
        Choose();
        Changed?.Invoke();
    }

    static bool Same(Entry[] a, Entry[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) if (a[i].Name != b[i].Name || a[i].Modified != b[i].Modified || a[i].Size != b[i].Size || a[i].Free != b[i].Free || a[i].Attributes != b[i].Attributes) return false;
        return true;
    }

    static void Remember(string path, Entry[] items)
    {
        if (items.Length > 20000) return;
        if (!Seen.ContainsKey(path)) SeenOrder.Enqueue(path);
        Seen[path] = items;
        while (SeenOrder.Count > 40) Seen.Remove(SeenOrder.Dequeue());
    }
    public static void ForgetAll() { Seen.Clear(); SeenOrder.Clear(); }

    void Choose() { if (_selectNext is { } p && View.Select(p)) _selectNext = null; }
    public void SelectWhenThere(string path) { if (!View.Select(path)) _selectNext = path; }

    void Place(bool keep)
    {
        IEnumerable<Entry> show = _all;
        if (Filter is { } f) show = show.Where(e => e.IsFolder || f(e));
        if (Query != "" && !View.ShowWhere) show = show.Where(e => e.Name.Contains(Query, StringComparison.CurrentCultureIgnoreCase));
        View.Show(ReferenceEquals(show, _all) ? _all : [.. show], keep);
    }
    void Refilter() { Place(true); Changed?.Invoke(); }

    public void Resort()
    {
        Look();
        var copy = (Entry[])_all.Clone();
        Folder.Sort(copy, Settings.Current.Sort, Settings.Current.Descending, Settings.Current.GroupOf(Path));
        _all = copy;
        Tab.Seen.Clear();
        Tab.SeenOrder.Clear();
        Place(true);
    }

    // ---- Busca: filtra a pasta na hora e, logo depois, procura dentro das outras ----

    public void Find(string text)
    {
        text = text.Trim();
        if (text == Query) return;
        _stop.Cancel();
        _dig.Stop();
        var was = Query;
        Query = text;
        if (View.ShowWhere || text == "") { View.ShowWhere = false; if (text == "") { _ = Read(false); return; } }
        if (was != "" && Seen.TryGetValue(Path, out var all)) _all = [.. all.Select(e => e.Copy())];
        Place(false);
        Changed?.Invoke();
        if (text.Length >= 2) _dig.Start();
    }

    void Dig()
    {
        _stop = new();
        var stop = _stop.Token;
        var (root, text, hidden) = (Path, Query, Settings.Current.ShowHidden);
        var first = true;
        Busy = true;
        Changed?.Invoke();
        Task.Run(() =>
        {
            try { Folder.Search(root, text, hidden, batch => View.Dispatcher.Invoke(() => Add(batch), DispatcherPriority.Background, stop), stop); }
            catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException) { }
            View.Dispatcher.BeginInvoke(() => { if (stop.IsCancellationRequested) return; Busy = false; Changed?.Invoke(); });
        }, stop);

        void Add(List<Entry> batch)
        {
            if (stop.IsCancellationRequested) return;
            Entry[] next = first ? [.. batch] : [.. _all, .. batch];
            first = false;
            View.ShowWhere = true;
            Folder.Sort(next, Settings.Current.Sort, Settings.Current.Descending, Settings.Current.GroupOf(Path));
            _all = next;
            Place(true);
            Changed?.Invoke();
        }
    }

    // ---- Mudancas feitas por outros programas ----

    void Watch()
    {
        _watch?.Dispose();
        _watch = null;
        if (Path == Folder.Computer) return;
        var path = Path;
        // Em uma pasta de rede, ligar o aviso pode demorar: fora da tela.
        Task.Run(() =>
        {
            try
            {
                var zip = Zips.Split(path)?.File;
                var w = new FileSystemWatcher(zip is null ? path : System.IO.Path.GetDirectoryName(zip)!, zip is null ? "" : System.IO.Path.GetFileName(zip)) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes };
                void Ping(object _, EventArgs __) => View.Dispatcher.BeginInvoke(() => { if (Path == path && !_settle.IsEnabled) _settle.Start(); });
                w.Created += Ping; w.Deleted += Ping; w.Changed += Ping; w.Renamed += Ping;
                w.EnableRaisingEvents = true;
                View.Dispatcher.BeginInvoke(() => { if (Path == path && _watch is null) _watch = w; else w.Dispose(); });
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
        });
    }

    public void Dispose() { _stop.Cancel(); _settle.Stop(); _dig.Stop(); _watch?.Dispose(); }
}
