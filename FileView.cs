using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MacFiles;

/// <summary>
/// A lista de arquivos, desenhada a mao: so o que esta na tela existe, entao dez arquivos ou cem mil custam o mesmo.
/// </summary>
public sealed class FileView : FrameworkElement
{
    static readonly Typeface Face = new(new("Segoe UI Variable Text"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    static readonly Typeface Strong = new(new("Segoe UI Variable Text"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    const double Row = 30, Head = 30, Pad = 14;

    Entry[] _items = [];
    double _offset, _goal;
    bool _moving, _pressed, _banding, _dragging;
    long _lastFrame;
    int _focus = -1, _anchor = -1, _hover = -1, _drop = -1;
    Point _from, _to;
    int _pressedOn = -1;
    HashSet<Entry> _before = [];
    string _typed = "";
    long _typedAt;
    double _scale = 1;
    object _stamp = new();

    public bool Many { get; set; } = true;
    public ViewMode Mode { get; set { if (field == value) return; field = value; Settle(); Relabel(); } }
    bool Grid => Mode == ViewMode.Icons;
    /// <summary>Uma linha por item, com colunas e cabecalho.</summary>
    bool Flat => Mode == ViewMode.Details;
    public double IconSize { get; set { field = value; Relabel(); } } = 84;
    public SortBy Sort { get; set; }
    public bool Descending { get; set; }
    /// <summary>Mostra onde cada item esta, como em uma busca.</summary>
    public bool ShowWhere { get; set; }
    public HashSet<string> Cut { get; } = [];

    public event Action<Entry>? Opened;
    public event Action<Entry>? OpenedAside;
    public event Action? SelectionChanged;
    public event Action? Scrolled;
    public event Action<SortBy>? SortAsked;
    public event Action<Entry?>? MenuAsked;
    public event Action<double>? Zoomed;
    public event Action<Entry?, DragEventArgs>? Dropped;
    public event Action? DragAsked;

    public FileView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        AllowDrop = true;
        Loaded += (_, _) => { Pictures.Arrived += InvalidateVisual; Theme.Changed += Relabel; _scale = VisualTreeHelper.GetDpi(this).DpiScaleX; };
        Unloaded += (_, _) => { Pictures.Arrived -= InvalidateVisual; Theme.Changed -= Relabel; Halt(); Settle(); };
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { _scale = newDpi.DpiScaleX; Relabel(); }

    // ---- Conteudo ----

    public Entry[] Items => _items;
    public IEnumerable<Entry> Selection => _items.Where(e => e.Selected);
    public int SelectedCount { get; private set; }
    public Entry? Focused => _focus >= 0 && _focus < _items.Length ? _items[_focus] : null;
    public double Offset => _offset;

    // ---- Grupos ----

    sealed class Section { public required string Title; public int Start, Count; public double Y; }
    const double GroupHead = 38;
    Section[] _sections = [];
    bool _grouped;
    double _end;
    (int, double, ViewMode, Entry[]?) _laid;

    void Split()
    {
        var list = new List<Section>();
        for (var i = 0; i < _items.Length; i++)
            if (i == 0 || _items[i].Group != _items[i - 1].Group) list.Add(new() { Title = _items[i].Group.Title, Start = i, Count = 1 });
            else list[^1].Count++;
        _sections = [.. list];
        _grouped = list.Count > 0 && list[0].Title != "";
        _laid = default;
    }

    /// <summary>A altura em que cada grupo comeca. So refaz quando a largura, o tamanho ou os itens mudam.</summary>
    void Lay()
    {
        var (columns, height) = (Columns, CellHeight);
        if (_laid == (columns, height, Mode, _items)) return;
        _laid = (columns, height, Mode, _items);
        var y = Top;
        foreach (var s in _sections)
        {
            if (_grouped) y += GroupHead;
            s.Y = y;
            y += (s.Count + columns - 1) / columns * height;
        }
        _end = y;
    }

    int SectionBy(Func<Section, bool> begins)
    {
        int low = 0, high = _sections.Length - 1;
        while (low < high) { var mid = (low + high + 1) / 2; if (begins(_sections[mid])) low = mid; else high = mid - 1; }
        return low;
    }

    /// <summary>O primeiro item que aparece nesta altura.</summary>
    int FirstAt(double y)
    {
        if (_items.Length == 0) return 0;
        Lay();
        var s = _sections[SectionBy(s => s.Y <= y)];
        return s.Start + Math.Clamp((int)((y - s.Y) / CellHeight) * Columns, 0, s.Count - 1);
    }

    Section? HeadAt(Point p)
    {
        if (!_grouped || (Flat && p.Y < Head)) return null;
        Lay();
        var y = p.Y + _offset;
        return _sections.FirstOrDefault(s => y >= s.Y - GroupHead && y < s.Y);
    }

    void DrawHeads(DrawingContext dc, Brush fg, Brush dim)
    {
        if (!_grouped) return;
        Lay();
        for (var i = SectionBy(s => s.Y <= _offset); i < _sections.Length; i++)
        {
            var s = _sections[i];
            var y = s.Y - GroupHead - _offset;
            if (y > ActualHeight) break;
            var title = Text(s.Title, Math.Max(40, ActualWidth - 140), fg, Strong, 13);
            Write(dc, title, new(20, y + 12));
            Write(dc, Text(s.Count.ToString("N0", Culture), 80, dim, size: 12), new(20 + title.Width + 9, y + 13));
            var from = 20 + title.Width + 50;
            if (ActualWidth - 24 > from) dc.DrawRectangle(Theme.Of("LineBrush"), null, new(from, y + 21, ActualWidth - 24 - from, 1));
        }
    }

    int Side(int way) => _focus < 0 ? 0 : _focus + (Lang.IsRtl ? -way : way);

    /// <summary>Uma linha acima ou abaixo, passando de um grupo ao outro na mesma coluna.</summary>
    int Beside(int i, int way)
    {
        var at = SectionBy(s => s.Start <= i);
        var s = _sections[at];
        int k = i - s.Start, column = k % Columns, row = k / Columns + way, rows = (s.Count + Columns - 1) / Columns;
        if (row < 0 || row >= rows)
        {
            if (at + way < 0 || at + way >= _sections.Length) return i;
            s = _sections[at + way];
            row = way > 0 ? 0 : (s.Count + Columns - 1) / Columns - 1;
        }
        return s.Start + Math.Min(row * Columns + column, s.Count - 1);
    }

    /// <summary>Troca os itens. Com keep, a selecao e a rolagem ficam: e a mesma pasta, atualizada.</summary>
    public void Show(Entry[] items, bool keep)
    {
        var (was, old) = (keep ? Snapshot() : null, _items);
        if (keep)
        {
            var chosen = Selection.Select(e => e.Path).ToHashSet();
            var focus = Focused?.Path;
            foreach (var e in items) e.Selected = chosen.Count > 0 && chosen.Contains(e.Path);
            _items = items;
            _focus = focus is null ? -1 : Array.FindIndex(items, e => e.Path == focus);
        }
        else
        {
            foreach (var e in items) e.Selected = false;
            _items = items;
            _focus = -1;
            _offset = _goal = 0;
        }
        _anchor = _focus;
        _hover = -1;
        Split();
        Count();
        _goal = _offset = Math.Clamp(_offset, 0, Reach);
        Shuffle(was, old);
        InvalidateVisual();
        Scrolled?.Invoke();
    }

    public void Restore(double offset) { _goal = _offset = Math.Clamp(offset, 0, Reach); InvalidateVisual(); Scrolled?.Invoke(); }

    void Relabel()
    {
        _stamp = new();
        _goal = _offset = Math.Clamp(_offset, 0, Reach);
        InvalidateVisual();
        Scrolled?.Invoke();
    }

    internal void CountForTrial() => Count();
    void Count() { SelectedCount = _items.Count(e => e.Selected); SelectionChanged?.Invoke(); }

    public void SelectAll() { if (!Many) return; foreach (var e in _items) e.Selected = true; Count(); InvalidateVisual(); }
    public void SelectNone() { foreach (var e in _items) e.Selected = false; Count(); InvalidateVisual(); }

    public void Select(int i, bool show = true)
    {
        if (i < 0 || i >= _items.Length) return;
        foreach (var e in _items) e.Selected = false;
        _items[i].Selected = true;
        _focus = _anchor = i;
        Count();
        if (show) Bring(i);
        InvalidateVisual();
    }

    public bool Select(string path) { var i = Array.FindIndex(_items, e => e.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); Select(i); return i >= 0; }

    // ---- Medidas ----

    bool Disks => Here == Folder.Computer;
    /// <summary>A menor largura: fora dos icones, o item estica ate encher a coluna.</summary>
    double CellWidth => Mode switch { ViewMode.Icons => Math.Max(IconSize + 30, Disks ? 190 : 104), ViewMode.Compact => 220, _ => 250 };
    double CellHeight => Mode switch { ViewMode.Icons => IconSize + (Disks ? 74 : 56), ViewMode.Compact => 28, ViewMode.Tiles => 68, ViewMode.Content => 58, _ => Row };
    int Columns => Flat || Mode == ViewMode.Content ? 1 : Math.Max(1, (int)((ActualWidth - Pad * 2) / CellWidth));
    double Step => (ActualWidth - Pad * 2) / Columns;
    double Top => Flat ? Head + 4 : 8;
    double Extent { get { Lay(); return Math.Max(Top, _end) + 12; } }
    public double Reach => Math.Max(0, Extent - ActualHeight);
    public double ScrollExtent => Extent;

    Rect Cell(int i)
    {
        Lay();
        var s = _sections[SectionBy(s => s.Start <= i)];
        i -= s.Start;
        if (Flat) return new(10, s.Y + i * Row - _offset, Math.Max(0, ActualWidth - 24), Row);
        double x = Pad + i % Columns * Step, y = s.Y + i / Columns * CellHeight - _offset;
        return Grid ? new(x + (Step - CellWidth) / 2, y, CellWidth, CellHeight) : new(x + 2, y + 1, Math.Max(0, Step - 4), CellHeight - 2);
    }

    Rect IconBox(Rect c)
    {
        if (Grid) return new(c.X + (c.Width - IconSize) / 2, c.Y + 6, IconSize, IconSize);
        var size = Mode switch { ViewMode.Tiles => 48, ViewMode.Content => 40, ViewMode.Compact => 18, _ => 20 };
        return new(c.X + 10, c.Y + (c.Height - size) / 2, size, size);
    }

    public Rect NameBox(int i)
    {
        var c = Cell(i);
        if (Grid) return new(c.X, c.Y + IconSize + 14, c.Width, 24);
        if (Flat) return new(c.X + 34, c.Y + 2, Math.Max(120, NameWidth - 4), Row - 4);
        var from = IconBox(c).Right + 6;
        return new(from, Mode == ViewMode.Compact ? c.Y : c.Y + 6, Math.Max(120, (Mode == ViewMode.Content ? c.X + c.Width - Aside : c.Right) - from - 4), 26);
    }
    public int FocusIndex => _focus;

    // Colunas da lista: as da direita somem quando falta espaco.
    double SizeWidth => 92;
    double KindWidth => Disks ? ActualWidth > 600 ? 120 : 0 : ActualWidth > 760 ? 170 : 0;
    double DateWidth => ActualWidth > 520 ? Disks && ActualWidth > 760 ? 210 : 160 : 0;
    double NameWidth => Math.Max(80, ActualWidth - 24 - 34 - SizeWidth - KindWidth - DateWidth - 12);

    int HitTestIndex(Point p, bool loose = false)
    {
        if (Flat && p.Y < Head) return -1;
        if (_items.Length == 0) return -1;
        Lay();
        var s = _sections[SectionBy(s => s.Y <= p.Y + _offset)];
        var y = p.Y + _offset - s.Y;
        if (y < 0) return -1;
        int i;
        if (!Flat)
        {
            var col = (int)((p.X - Pad) / Step);
            if (p.X < Pad || col >= Columns) return -1;
            i = (int)(y / CellHeight) * Columns + col;
            if (i >= s.Count) return -1;
            i += s.Start;
            if (loose) return i;
            var c = Cell(i);
            if (Grid) c.Inflate(-8, -2);
            return c.Contains(p) ? i : -1;
        }
        i = (int)(y / Row);
        return i < s.Count ? s.Start + i : -1;
    }

    // ---- Desenho ----

    static readonly NumberSubstitution AsWritten = new() { Substitution = NumberSubstitutionMethod.European };

    FormattedText Text(string s, double width, Brush brush, Typeface? face = null, double size = 12.5, int lines = 1, TextAlignment align = TextAlignment.Left, bool name = false) =>
        new(s, Culture, Lang.FlowOf(s), face ?? Face, size, brush, name ? AsWritten : null, TextFormattingMode.Ideal, _scale)
        { MaxTextWidth = Math.Max(1, width), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = align != TextAlignment.Center && Lang.FlowOf(s) != Lang.Flow ? align == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left : align };

    // Em arabe, hebraico e afins a lista inteira sai espelhada, como o resto da janela. So os textos e as imagens sao desvirados.
    static void Upright(DrawingContext dc, double middle, Action draw)
    {
        if (Lang.IsRtl) dc.PushTransform(new ScaleTransform(-1, 1, middle, 0));
        draw();
        if (Lang.IsRtl) dc.Pop();
    }

    /// <summary>at e o canto da caixa do texto, nas duas direcoes.</summary>
    static void Write(DrawingContext dc, FormattedText text, Point at) =>
        Upright(dc, at.X + text.MaxTextWidth / 2, () => dc.DrawText(text, at));

    static void Paint(DrawingContext dc, ImageSource image, Rect box) => Upright(dc, box.X + box.Width / 2, () => dc.DrawImage(image, box));

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        if (ActualWidth < 40 || ActualHeight < 20) return;
        Brush fg = Theme.Of("Fg"), dim = Theme.Of("Dim"), accent = Theme.Of("Accent"), hover = Theme.Of("HoverBrush"), open = Theme.Of("OpenBrush");
        var alive = IsKeyboardFocusWithin;
        if (Grid) DrawGrid(dc, fg, accent, hover, open, alive); else if (!Flat) DrawCards(dc, fg, dim, accent, hover, open, alive); else DrawRows(dc, fg, dim, accent, hover, open, alive);
        if (_banding)
        {
            var band = new Rect(new Point(_from.X, _from.Y - _offset), _to);
            dc.PushOpacity(0.18); dc.DrawRoundedRectangle(accent, null, band, 4, 4); dc.Pop();
            dc.PushOpacity(0.7); dc.DrawRoundedRectangle(null, new Pen(accent, 1), band, 4, 4); dc.Pop();
        }
    }

    FormattedText Label(Entry e, Func<FormattedText> make)
    {
        if (e.Label is null || e.LabelOf != _stamp) (e.Label, e.LabelOf) = (make(), _stamp);
        return e.Label;
    }

    void DrawGrid(DrawingContext dc, Brush fg, Brush accent, Brush hover, Brush open, bool alive)
    {
        DrawHeads(dc, fg, Theme.Of("Dim"));
        var first = FirstAt(_offset);
        for (var i = first; i < _items.Length; i++)
        {
            var c = Cell(i);
            if (c.Y > ActualHeight) break;
            var (n, e) = (i, _items[i]);
            Moved(dc, e, c, () => Tile(n, e, c));
        }
        DrawGhosts(dc, Tile);

        void Tile(int i, Entry e, Rect c)
        {
            var box = IconBox(c);
            var back = Rect.Inflate(box, 6, 4);
            if (e.Selected || i == _drop) dc.DrawRoundedRectangle(open, null, back, 10, 10);
            else if (i == _hover) dc.DrawRoundedRectangle(hover, null, back, 10, 10);
            Faded(dc, e, () => DrawIcon(dc, e, box));
            var white = e.Selected && alive;
            var label = white ? Text(e.Shown, c.Width - 12, Brushes.White, lines: 2, align: TextAlignment.Center, name: true) : Label(e, () => Text(e.Shown, c.Width - 12, fg, lines: 2, align: TextAlignment.Center, name: true));
            var at = new Point(c.X + 6, box.Bottom + 8);
            if (e.Selected)
            {
                var w = Math.Min(label.Width + 14, c.Width);
                dc.DrawRoundedRectangle(alive ? accent : open, null, new(c.X + (c.Width - w) / 2, at.Y - 2, w, label.Height + 4), 6, 6);
            }
            Faded(dc, e, () => Write(dc, label, at));
            if (!e.IsDrive) return;
            DrawUse(dc, e, new(c.X + 14, at.Y + label.Height + 7, c.Width - 28, 5), accent);
            Write(dc, Text(Folder.FreeText(e.Free, e.Size), c.Width - 8, Theme.Of("Dim"), size: 11.5, align: TextAlignment.Center), new(c.X + 4, at.Y + label.Height + 16));
        }
    }

    /// <summary>A coluna da direita em Conteudo.</summary>
    double Aside => ActualWidth > 480 ? 210 : 0;

    /// <summary>Compacta, lado a lado e conteudo: icone a esquerda e texto ao lado.</summary>
    void DrawCards(DrawingContext dc, Brush fg, Brush dim, Brush accent, Brush hover, Brush open, bool alive)
    {
        DrawHeads(dc, fg, dim);
        for (var i = FirstAt(_offset); i < _items.Length; i++)
        {
            var c = Cell(i);
            if (c.Y > ActualHeight) break;
            var (n, e) = (i, _items[i]);
            Moved(dc, e, c, () => Card(n, e, c));
        }
        DrawGhosts(dc, Card);

        void Card(int i, Entry e, Rect c)
        {
            var white = e.Selected && alive;
            var back = e.Selected ? alive ? accent : open : i == _drop ? open : i == _hover ? hover : null;
            if (back is not null) dc.DrawRoundedRectangle(back, null, c, 8, 8);
            var soft = white ? Brushes.White : dim;
            var box = IconBox(c);
            var (x, content) = (box.Right + 10, Mode == ViewMode.Content);
            var width = Math.Max(20, c.Right - (content ? Aside : 0) - x - 10);
            var top = Mode == ViewMode.Compact ? c.Y + 4 : content ? c.Y + 10 : c.Y + 7;
            Faded(dc, e, () =>
            {
                DrawIcon(dc, e, box);
                Write(dc, white ? Text(e.Shown, width, Brushes.White, name: true) : Label(e, () => Text(e.Shown, width, fg, name: true)), new(x, top));
            });
            if (Mode == ViewMode.Compact) return;
            void Small(string text, double y, double at, double w) { if (text != "" && w > 0) Write(dc, Text(text, w, soft, size: 11.5), new(at, y)); }
            var size = e.IsFolder ? "" : Folder.SizeText(e.Size);
            if (e.IsDrive)
            {
                var (at, w) = content && Aside > 0 ? (c.Right - Aside, Aside - 14) : (x, width);
                DrawUse(dc, e, new(at, content && Aside > 0 ? c.Y + 15 : top + 23, w, 5), white ? Brushes.White : accent);
                Small(Folder.FreeText(e.Free, e.Size), content && Aside > 0 ? c.Y + 27 : top + 33, at, w);
                if (content && Aside > 0) Small(e.Kind, top + 19, x, width);
                return;
            }
            Small(ShowWhere && e.Where is { } where ? where : e.Kind, top + 19, x, width);
            if (!content) { Small(size != "" ? size : Folder.DateText(e.Modified), top + 35, x, width); return; }
            Small(Folder.DateText(e.Modified), top + (size == "" ? 9 : 1), c.Right - Aside, Aside - 14);
            Small(size, top + 19, c.Right - Aside, Aside - 14);
        }
    }

    /// <summary>A barra de quanto o disco esta cheio; vermelha quando falta espaco.</summary>
    static void DrawUse(DrawingContext dc, Entry e, Rect r, Brush color)
    {
        if (e.Size <= 0 || r.Width < 10) return;
        var used = Folder.Used(e);
        dc.DrawRoundedRectangle(Theme.Of("TrackBrush"), null, r, r.Height / 2, r.Height / 2);
        dc.DrawRoundedRectangle(used > 0.9 ? Full : color, null, new(r.X, r.Y, Math.Max(r.Height, r.Width * used), r.Height), r.Height / 2, r.Height / 2);
    }
    static readonly Brush Full = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A));

    void DrawRows(DrawingContext dc, Brush fg, Brush dim, Brush accent, Brush hover, Brush open, bool alive)
    {
        dc.PushClip(new RectangleGeometry(new(0, Head, ActualWidth, Math.Max(0, ActualHeight - Head))));
        var zebra = Theme.Of("Zebra");
        double nameAt = 44, dateAt = nameAt + NameWidth + 10, kindAt = dateAt + DateWidth, sizeAt = kindAt + KindWidth;
        DrawHeads(dc, fg, dim);
        for (var i = FirstAt(_offset + Head); i < _items.Length; i++)
        {
            var c = Cell(i);
            if (c.Y > ActualHeight) break;
            var (n, x) = (i, _items[i]);
            Moved(dc, x, c, () => Line(n, x, c));
        }
        DrawGhosts(dc, Line);
        dc.Pop();

        void Line(int i, Entry e, Rect c)
        {
            var white = e.Selected && alive;
            var back = e.Selected ? alive ? accent : open : i == _drop ? open : i == _hover ? hover : i % 2 == 1 ? zebra : null;
            if (back is not null) dc.DrawRoundedRectangle(back, null, c, 6, 6);
            var ink = white ? Brushes.White : fg;
            var soft = white ? Brushes.White : dim;
            var y = c.Y + 6;
            Faded(dc, e, () =>
            {
                DrawIcon(dc, e, IconBox(c));
                Write(dc, white ? Text(e.Shown, NameWidth, ink, name: true) : Label(e, () => Text(e.Shown, NameWidth, fg, name: true)), new(nameAt, y));
            });
            if (ShowWhere && e.Where is { } where) Write(dc, Text(where, Math.Max(1, DateWidth + KindWidth - 10), soft, size: 12, name: true), new(dateAt, y));
            else
            {
                if (e.IsDrive && DateWidth > 0)
                {
                    DrawUse(dc, e, new(dateAt, c.Y + Row / 2 - 3, DateWidth - 90, 6), white ? Brushes.White : accent);
                    Write(dc, Text(Folder.SizeText(e.Size - e.Free), 70, soft, size: 12), new(dateAt + DateWidth - 80, y));
                }
                if (DateWidth > 0 && !e.IsDrive) Write(dc, Text(Folder.DateText(e.Modified), DateWidth - 10, soft, size: 12), new(dateAt, y));
                if (KindWidth > 0) Write(dc, Text(e.IsDrive ? Folder.SizeText(e.Free) : e.Kind, KindWidth - 4, soft, size: 12), new(kindAt, y));
            }
            if (!e.IsFolder || e.IsDrive) Write(dc, Text(Folder.SizeText(e.Size), SizeWidth - 14, soft, size: 12, align: TextAlignment.Right), new(sizeAt, y));
        }
        // O cabecalho, que tambem ordena.
        void Title(string text, SortBy by, double x, double w)
        {
            if (w <= 0) return;
            Write(dc, Text(text + (Sort == by ? Descending ? "  ↓" : "  ↑" : ""), w - 10, Sort == by ? fg : dim, Sort == by ? Strong : Face, 11.5), new(x, 8));
        }
        Title(Tr("Nome"), SortBy.Name, nameAt - 24, NameWidth);
        Title(ShowWhere ? Tr("Local") : Disks ? Tr("Uso") : Tr("Modificado"), SortBy.Date, dateAt, DateWidth);
        if (!ShowWhere) Title(Disks ? Tr("Disponível") : Tr("Tipo"), SortBy.Kind, kindAt, KindWidth);
        Title(Tr("Tamanho"), SortBy.Size, sizeAt + 24, SizeWidth);
        dc.DrawRectangle(Theme.Of("LineBrush"), null, new(10, Head - 1, Math.Max(0, ActualWidth - 24), 1));
    }

    void Faded(DrawingContext dc, Entry e, Action draw)
    {
        var faint = e.Hidden || (Cut.Count > 0 && Cut.Contains(e.Path));
        if (faint) dc.PushOpacity(0.45);
        draw();
        if (faint) dc.Pop();
    }

    void DrawIcon(DrawingContext dc, Entry e, Rect box)
    {
        var (image, photo) = Pictures.Get(e, box.Width, _scale);
        if (image is null) { Paint(dc, Icons.Get("document"), box); return; }
        double k = Math.Min(box.Width / image.Width, box.Height / image.Height), w = image.Width * k, h = image.Height * k;
        var r = new Rect(Math.Round((box.X + (box.Width - w) / 2) * _scale) / _scale, Math.Round((box.Y + (box.Height - h) / 2) * _scale) / _scale, w, h);
        if (!photo || box.Width < 40) { Paint(dc, image, r); return; }
        Upright(dc, r.X + r.Width / 2, () => dc.DrawRoundedRectangle(new ImageBrush(image) { Stretch = Stretch.Fill }, null, r, 5, 5));
    }

    // ---- Rolagem ----

    public void ScrollTo(double y, bool smooth = false)
    {
        _goal = Math.Clamp(y, 0, Reach);
        if (!smooth) { Halt(); _offset = _goal; InvalidateVisual(); Scrolled?.Invoke(); return; }
        if (_moving) return;
        _moving = true;
        _lastFrame = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += Glide;
    }

    void Glide(object? s, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var passed = Math.Min(0.05, (now - _lastFrame) / (double)Stopwatch.Frequency);
        _lastFrame = now;
        _offset += (_goal - _offset) * (1 - Math.Exp(-passed * 22));
        if (Math.Abs(_goal - _offset) < 0.4) { _offset = _goal; Halt(); }
        InvalidateVisual();
        Scrolled?.Invoke();
    }

    void Halt() { if (!_moving) return; _moving = false; CompositionTarget.Rendering -= Glide; }

    void Bring(int i)
    {
        var c = Cell(i);
        var under = _grouped && i - _sections[SectionBy(s => s.Start <= i)].Start < Columns ? GroupHead : 0; // na primeira linha, o nome do grupo vem junto
        double top = c.Y + _offset - (Flat ? Head : 0) - under, bottom = c.Bottom + _offset;
        if (top < _goal) ScrollTo(top); else if (bottom > _goal + ActualHeight) ScrollTo(bottom - ActualHeight + 6);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        if (!Grid) _stamp = new();
        _goal = _offset = Math.Clamp(_offset, 0, Reach);
        Scrolled?.Invoke();
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control) { Zoomed?.Invoke(e.Delta > 0 ? 1 : -1); e.Handled = true; return; }
        ScrollTo(_goal - e.Delta * (Grid ? 1.1 : 0.9), true);
        e.Handled = true;
    }

    internal void TurnForTrial(int way) => Zoomed?.Invoke(way);
    /// <summary>Quantos itens sao achados no proprio centro.</summary>
    internal int HitsForTrial() => Enumerable.Range(0, _items.Length).Count(i => { var c = Cell(i); return HitTestIndex(new(c.X + c.Width / 2, c.Y + c.Height / 2), true) == i || (Flat && c.Y < Head); });

    // ---- Itens que mudam de lugar ----

    /// <param name="Leaving">Saiu da pasta: some onde estava. Se nao, desliza para fora da tela.</param>
    sealed record Ghost(Entry Entry, int Index, Rect From, double Away, bool Leaving);
    const double Span = 0.28;
    readonly Dictionary<string, Vector> _shifts = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _born = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Ghost> _ghosts = [];
    bool _shuffling;
    long _began;
    double _held = -1;
    double Progress => _held >= 0 ? _held : Motion.Ease(Stopwatch.GetElapsedTime(_began).TotalSeconds / Span);

    /// <summary>Onde cada item aparece agora, ate no meio de uma animacao. null: nao ha o que animar.</summary>
    Dictionary<string, (Entry Entry, int Index, Rect At)>? Snapshot()
    {
        if (!Motion.On || !IsVisible || ShowWhere || _items.Length == 0 || ActualWidth < 40 || ActualHeight < 20) return null;
        var seen = new Dictionary<string, (Entry, int, Rect)>(StringComparer.OrdinalIgnoreCase);
        var left = _shuffling ? 1 - Progress : 0;
        for (var i = FirstAt(_offset + (Flat ? Head : 0)); i < _items.Length; i++)
        {
            var c = Cell(i);
            if (c.Y > ActualHeight) break;
            if (left > 0 && _shifts.TryGetValue(_items[i].Path, out var s)) c.Offset(s * left);
            seen[_items[i].Path] = (_items[i], i, c);
        }
        return seen;
    }

    void Shuffle(Dictionary<string, (Entry Entry, int Index, Rect At)>? was, Entry[] old)
    {
        Settle();
        if (was is null || ShowWhere) return;
        static Dictionary<string, int> Places(Entry[] all) { var d = new Dictionary<string, int>(all.Length, StringComparer.OrdinalIgnoreCase); for (var i = 0; i < all.Length; i++) d[all[i].Path] = i; return d; }
        Dictionary<string, int>? before = null, after = null;
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = _items.Length == 0 ? 0 : FirstAt(_offset + (Flat ? Head : 0)); i < _items.Length; i++)
        {
            var c = Cell(i);
            if (c.Y > ActualHeight) break;
            var path = _items[i].Path;
            shown.Add(path);
            if (was.TryGetValue(path, out var w)) { if ((w.At.TopLeft - c.TopLeft).Length > 0.5) _shifts[path] = w.At.TopLeft - c.TopLeft; continue; }
            // Estava fora da tela: entra pelo lado em que estava. Nao existia: surge.
            if (!(before ??= Places(old)).TryGetValue(path, out var at)) _born.Add(path);
            else _shifts[path] = new(0, was.Count > 0 && at < was.Values.Min(x => x.Index) ? -c.Bottom : ActualHeight - c.Y);
        }
        foreach (var (path, w) in was)
        {
            if (shown.Contains(path)) continue;
            var there = (after ??= Places(_items)).TryGetValue(path, out var to);
            _ghosts.Add(new(w.Entry, w.Index, w.At, !there ? 0 : to < FirstAt(_offset) ? -w.At.Bottom : ActualHeight - w.At.Y, !there));
        }
        if (_shifts.Count + _born.Count + _ghosts.Count == 0) return;
        (_shuffling, _began) = (true, Stopwatch.GetTimestamp());
        CompositionTarget.Rendering += Shift1;
    }

    void Shift1(object? s, EventArgs e) { if (Progress >= 1) Settle(); InvalidateVisual(); }

    void Settle()
    {
        if (!_shuffling) return;
        _shuffling = false;
        CompositionTarget.Rendering -= Shift1;
        _shifts.Clear(); _born.Clear(); _ghosts.Clear();
    }

    /// <summary>Desenha um item no ponto do caminho em que ele esta.</summary>
    void Moved(DrawingContext dc, Entry e, Rect c, Action draw)
    {
        if (!_shuffling) { draw(); return; }
        var k = Progress;
        if (_born.Contains(e.Path)) { Popping(dc, c, k, draw); return; }
        if (!_shifts.TryGetValue(e.Path, out var s)) { draw(); return; }
        dc.PushTransform(new TranslateTransform(s.X * (1 - k), s.Y * (1 - k)));
        draw();
        dc.Pop();
    }

    void Popping(DrawingContext dc, Rect c, double k, Action draw)
    {
        dc.PushOpacity(k);
        var size = Grid ? 0.7 + 0.3 * k : 1;
        dc.PushTransform(new ScaleTransform(size, size, c.X + c.Width / 2, c.Y + c.Height / 2));
        draw();
        dc.Pop(); dc.Pop();
    }

    void DrawGhosts(DrawingContext dc, Action<int, Entry, Rect> draw)
    {
        if (!_shuffling) return;
        var k = Progress;
        foreach (var g in _ghosts)
            if (g.Leaving) Popping(dc, g.From, 1 - k, () => draw(g.Index, g.Entry, g.From));
            else { var c = g.From; c.Offset(0, g.Away * k); draw(g.Index, g.Entry, c); }
    }

    /// <summary>O meio de uma animacao, parado para a foto. negativo: segue.</summary>
    internal void HoldForTrial(double at) { _held = at; InvalidateVisual(); }
    internal string MotionForTrial => $"{_shifts.Count} deslizam, {_born.Count} surgem, {_ghosts.Count(g => g.Leaving)} somem, {_ghosts.Count(g => !g.Leaving)} saem da tela";

    /// <summary>O icone do item, em pontos da tela.</summary>
    public Point OnScreen(Entry e) { var i = Array.IndexOf(_items, e); return PointToScreen(i < 0 ? new() : Lang.IsRtl ? IconBox(Cell(i)).TopRight : IconBox(Cell(i)).TopLeft); }

    // ---- Mouse ----

    static bool Ctrl => (Keyboard.Modifiers & ModifierKeys.Control) != 0;
    static bool Shift => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var p = e.GetPosition(this);
        if (Flat && p.Y < Head && e.ChangedButton == MouseButton.Left) { AskSort(p.X); return; }
        var i = HitTestIndex(p);
        if (e.ChangedButton == MouseButton.Middle) { if (i >= 0) OpenedAside?.Invoke(_items[i]); return; }
        if (e.ChangedButton == MouseButton.Right) { if (i >= 0 && !_items[i].Selected) Select(i, false); else if (i < 0) SelectNone(); return; }
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2 && i >= 0) { _pressed = false; Opened?.Invoke(_items[i]); return; }
        (_pressed, _from, _pressedOn) = (true, new(p.X, p.Y + _offset), i);
        CaptureMouse();
        if (i < 0)
        {
            _before = Ctrl || Shift ? [.. Selection] : [];
            if (!Ctrl && !Shift) SelectNone();
            if (Many && HeadAt(p) is { } head)
            {
                for (var k = head.Start; k < head.Start + head.Count; k++) _items[k].Selected = true;
                _focus = _anchor = head.Start;
                _pressed = false;
                ReleaseMouseCapture();
                Count();
                InvalidateVisual();
            }
        }
        else if (Many && Shift) Range(i, Ctrl);
        else if (Many && Ctrl) { _items[i].Selected = !_items[i].Selected; _focus = _anchor = i; Count(); InvalidateVisual(); }
        else if (!_items[i].Selected) Select(i, false);
        e.Handled = true;
    }

    void Range(int i, bool add)
    {
        var a = Math.Max(0, _anchor);
        if (!add) foreach (var x in _items) x.Selected = false;
        for (var k = Math.Min(a, i); k <= Math.Max(a, i); k++) _items[k].Selected = true;
        _focus = i;
        Count();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (!_pressed)
        {
            var over = HitTestIndex(p);
            if (over != _hover) { _hover = over; InvalidateVisual(); }
            return;
        }
        var start = new Point(_from.X, _from.Y - _offset);
        if (!_banding && (Math.Abs(p.X - start.X) > 5 || Math.Abs(p.Y - start.Y) > 5))
        {
            if (_pressedOn >= 0)
            {
                _pressed = false;
                ReleaseMouseCapture();
                _dragging = true;
                try { if (_items[_pressedOn].Selected) DragAsked?.Invoke(); }
                finally { _dragging = false; }
                return;
            }
            if (!Many) return;
            _banding = true;
        }
        if (!_banding) return;
        _to = p;
        if (p.Y < 0) ScrollTo(_goal + p.Y); else if (p.Y > ActualHeight) ScrollTo(_goal + p.Y - ActualHeight);
        var band = new Rect(new Point(_from.X, _from.Y - _offset), p);
        for (var i = 0; i < _items.Length; i++) _items[i].Selected = _before.Contains(_items[i]) || band.IntersectsWith(Grid ? Rect.Inflate(Cell(i), -10, -6) : Cell(i));
        Count();
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Right)
        {
            if (!Flat || e.GetPosition(this).Y >= Head) MenuAsked?.Invoke(SelectedCount > 0 ? Selection.First() : null);
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        ReleaseMouseCapture();
        // Um clique sem arrastar em varios selecionados fica so com aquele.
        if (_pressed && !_banding && _pressedOn >= 0 && !Ctrl && !Shift && SelectedCount > 1) Select(_pressedOn, false);
        _pressed = _banding = false;
        _before = [];
        InvalidateVisual();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { if (_banding) { _banding = _pressed = false; InvalidateVisual(); } }
    protected override void OnMouseLeave(MouseEventArgs e) { if (_hover >= 0) { _hover = -1; InvalidateVisual(); } }
    protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e) => InvalidateVisual();

    void AskSort(double x)
    {
        double date = 54 + NameWidth, kind = date + DateWidth, size = kind + KindWidth;
        SortAsked?.Invoke(x < date ? SortBy.Name : x < kind ? SortBy.Date : x < size ? SortBy.Kind : SortBy.Size);
    }

    // ---- Arrastar para ca ----

    protected override void OnDragOver(DragEventArgs e)
    {
        var i = HitTestIndex(e.GetPosition(this));
        if (i >= 0 && (!_items[i].IsFolder || (_dragging && _items[i].Selected))) i = -1;
        if (InZip) i = -1;
        if (i != _drop) { _drop = i; InvalidateVisual(); }
        e.Effects = InZip || (_dragging && i < 0) ? DragDropEffects.None : Way(e, i >= 0 ? _items[i].Path : Here);
        e.Handled = true;
    }

    /// <summary>Mover ou copiar, como no Explorer: no mesmo disco move, em outro copia, e Ctrl ou Shift decidem.</summary>
    internal static DragDropEffects Way(DragEventArgs e, string to) =>
        !e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.None
        : e.Data.GetDataPresent(Zips.Format) ? DragDropEffects.Copy
        : (e.KeyStates & DragDropKeyStates.ControlKey) != 0 ? DragDropEffects.Copy : (e.KeyStates & DragDropKeyStates.ShiftKey) != 0 ? DragDropEffects.Move
        : (e.AllowedEffects & DragDropEffects.Move) != 0 && SameDrive(e, to) ? DragDropEffects.Move : DragDropEffects.Copy;
    public string Here { get; set; } = "";
    public bool InZip { get; set; }
    static bool SameDrive(DragEventArgs e, string to) => e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f && string.Equals(Path.GetPathRoot(f[0]), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase);
    protected override void OnDragLeave(DragEventArgs e) { _drop = -1; InvalidateVisual(); }
    protected override void OnDrop(DragEventArgs e)
    {
        OnDragOver(e);
        var to = _drop >= 0 ? _items[_drop] : null;
        _drop = -1;
        InvalidateVisual();
        if (e.Effects != DragDropEffects.None) Dropped?.Invoke(to, e);
    }

    // ---- Teclado ----

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_items.Length == 0) return;
        var page = Math.Max(1, (int)(ActualHeight / CellHeight) - 1) * Columns;
        int? to = e.Key switch
        {
            Key.Down => _focus < 0 ? 0 : Beside(_focus, 1), Key.Up => _focus < 0 ? 0 : Beside(_focus, -1),
            Key.Right when !Flat => Side(1), Key.Left when !Flat => Side(-1),
            Key.Home => 0, Key.End => _items.Length - 1, Key.PageDown => _focus + page, Key.PageUp => _focus - page, _ => null
        };
        if (to is not { } i || (Keyboard.Modifiers & ModifierKeys.Alt) != 0) return;
        i = Math.Clamp(i, 0, _items.Length - 1);
        if (Shift && Many) { Range(i, false); Bring(i); } else Select(i);
        e.Handled = true;
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        if (e.Text.Length == 0 || char.IsControl(e.Text[0]) || (e.Text == " " && _typed == "")) return;
        var now = Environment.TickCount64;
        _typed = now - _typedAt > 900 ? e.Text : _typed + e.Text;
        _typedAt = now;
        // A mesma letra de novo passa ao proximo que comeca com ela.
        var same = _typed.Length > 1 && _typed.All(c => c == _typed[0]);
        var text = same ? _typed[..1] : _typed;
        var start = same || _typed.Length == 1 ? _focus + 1 : Math.Max(0, _focus);
        for (var k = 0; k < _items.Length; k++)
        {
            var i = (start + k) % _items.Length;
            if (_items[i].Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase)) { Select(i); break; }
        }
        e.Handled = true;
    }
}
