using System.Diagnostics;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace MacFiles;

/// <summary>A janela: barra lateral, abas, lista e, quando outro programa pede um arquivo, a parte de escolher.</summary>
sealed class Browser : Window
{
    readonly List<Tab> _tabs = [];
    Tab _tab = null!;
    readonly StackPanel _side = new() { Margin = new(10, 4, 10, 10) }, _tabBar = new() { Orientation = Orientation.Horizontal };
    readonly Button _plus, _order;
    readonly StackPanel _tabRow;
    readonly List<string> _closed = [];
    readonly Border _tabHolder, _stage = new();
    readonly StackPanel _path = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox _edit = Field(), _find = Field(), _rename = new() { Visibility = Visibility.Collapsed, FontSize = 12.5, Padding = new(3, 1, 3, 1), BorderThickness = new(1.5) };
    readonly TextBlock _status = Dim(), _empty = Dim(13);
    readonly ScrollBar _bar = new() { Orientation = Orientation.Vertical, Margin = new(0, 2, 2, 2) };
    readonly Canvas _over = new() { ClipToBounds = false };
    readonly Slider _zoom = new() { Minimum = 48, Maximum = 220, Width = 110, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("Tamanho dos ícones") };
    readonly Button _backButton, _forwardButton;
    readonly RadioButton _asGrid, _asList;
    readonly Grid _root = new();
    Entry? _renaming;
    Peek? _peek;
    nint _handle;
    Picker? _picker;
    readonly Border _foot = new() { BorderThickness = new(0, 1, 0, 0) };
    readonly StackPanel _caption = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new(6, 0, 0, 0) };

    public Tab Current => _tab;

    static TextBox Field()
    {
        var t = new TextBox { BorderThickness = new(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12.5 };
        t.SetResourceReference(ForegroundProperty, "Fg");
        t.SetResourceReference(TextBoxBase.CaretBrushProperty, "Fg");
        t.SetResourceReference(TextBoxBase.SelectionBrushProperty, "Accent");
        return t;
    }

    static TextBlock Dim(double size = 12)
    {
        var t = new TextBlock { FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        return t;
    }

    static T Styled<T>(T c, string style) where T : FrameworkElement { c.SetResourceReference(StyleProperty, style); return c; }
    static TextBlock Glyph(string g, double size = 13) => new() { Text = g, FontFamily = new("Segoe Fluent Icons"), FontSize = size };
    static new Image Icon(string name, double size = 18) => new() { Source = Icons.Get(name), Width = size, Height = size };

    Button Tool(object content, string name, Action click)
    {
        var b = Styled(new Button { Content = content, ToolTip = name, Focusable = false }, "ToolButton");
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => click();
        return b;
    }

    static Border Pill(UIElement child, double width = double.NaN)
    {
        var b = new Border { CornerRadius = new(9), Height = 32, Padding = new(9, 0, 9, 0), Width = width, Child = child };
        b.SetResourceReference(Border.BackgroundProperty, "Field");
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }

    public Browser(string start, string? select = null, Picker? picker = null)
    {
        var s = Settings.Current;
        (Title, FontFamily, FontSize, UseLayoutRounding) = ("MacFiles", new("Segoe UI Variable Text"), 13, true);
        (Width, Height, MinWidth, MinHeight) = (s.Width, s.Height, 520, 340);
        SetResourceReference(ForegroundProperty, "Fg");
        Background = Brushes.Transparent;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 88, GlassFrameThickness = new(-1), ResizeBorderThickness = new(6), CornerRadius = new(0), UseAeroCaptionButtons = false });

        // ---- Barra lateral ----
        var side = new Border { Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _side, Margin = new(0, 14, 0, 0), Focusable = false } };
        side.SetResourceReference(Border.BackgroundProperty, "SidePane");

        // ---- Barra de cima ----
        _backButton = Tool(Glyph("\uE76B", 12), Tr("Voltar"), () => _tab.Back());
        _forwardButton = Tool(Glyph("\uE76C", 12), Tr("Avançar"), () => _tab.Forward());
        _edit.Visibility = Visibility.Collapsed;
        var address = Pill(new Grid { Children = { _path, _edit } });
        address.ClipToBounds = true;
        address.Cursor = Cursors.IBeam;
        address.SizeChanged += (_, e) => { if (e.WidthChanged && _tab is not null) DrawPath(); };
        address.MouseLeftButtonDown += (_, e) => { EditPath(); e.Handled = true; };
        _edit.LostKeyboardFocus += (_, _) => EndPath();
        _edit.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _tab.View.Focus(); e.Handled = true; }
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Visit(_edit.Text);
        };
        _asGrid = Styled(new RadioButton { Content = Glyph("\uF0E2", 14), ToolTip = Tr("Ícones") + "  Ctrl+1", Focusable = false, IsChecked = s.Grid }, "ToolToggle");
        _asList = Styled(new RadioButton { Content = Glyph("\uE8FD", 14), ToolTip = Tr("Lista") + "  Ctrl+2", Focusable = false, IsChecked = !s.Grid }, "ToolToggle");
        _asGrid.Click += (_, _) => SetGrid(true);
        _asList.Click += (_, _) => SetGrid(false);
        foreach (var r in new[] { _asGrid, _asList }) { r.Height = 32; r.Width = 34; WindowChrome.SetIsHitTestVisibleInChrome(r, true); }
        var hint = Dim(12.5);
        hint.Text = Tr("Buscar");
        hint.IsHitTestVisible = false;
        hint.Margin = new(3, 0, 0, 0);
        _find.TextChanged += (_, _) => { hint.Visibility = _find.Text == "" ? Visibility.Visible : Visibility.Hidden; _tab?.Find(_find.Text); };
        _find.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _find.Text = ""; _tab.View.Focus(); e.Handled = true; }
            if (e.Key is Key.Down or Key.Enter && _tab.View.Items.Length > 0) { _tab.View.Focus(); if (_tab.View.FocusIndex < 0) _tab.View.Select(0); e.Handled = true; }
        };
        var search = Pill(new DockPanel { Children = { Icon("search", 15), new Grid { Margin = new(6, 0, 0, 0), Children = { hint, _find } } } }, 170);

        var top = new DockPanel { Height = 48, Margin = new(8, 0, 10, 0), LastChildFill = true };
        void Put(UIElement e, Dock d) { DockPanel.SetDock(e, d); top.Children.Add(e); }
        Put(_backButton, Dock.Left);
        Put(_forwardButton, Dock.Left);
        void Cap(string glyph, string tag, Action a) { var b = Styled(new Button { Content = glyph, Tag = tag }, "CaptionButton"); b.Click += (_, _) => a(); _caption.Children.Add(b); }
        Cap("\uE921", "", () => WindowState = WindowState.Minimized);
        Cap("\uE922", "", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Cap("\uE8BB", "close", Close);
        Put(search, Dock.Right);
        var views = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Children = { _asGrid, _asList } };
        Put(views, Dock.Right);
        _order = Tool(Glyph("\uE8CB", 14), Tr("Ordenar e agrupar"), OrderMenu);
        Put(_order, Dock.Right);
        Put(Tool(Glyph("\uE8F4", 14), Tr("Nova pasta") + "  Ctrl+Shift+N", NewFolder), Dock.Right);
        address.Margin = new(6, 0, 6, 0);
        top.Children.Add(address);

        // ---- Abas ----
        // Na linha da janela, sempre a vista, como no Explorer.
        _plus = Styled(new Button { Content = "\uE710", FontSize = 11, Width = 28, Height = 28, ToolTip = Tr("Nova guia") + "  Ctrl+T", Margin = new(2, 0, 0, 0) }, "RoundButton");
        System.Windows.Automation.AutomationProperties.SetName(_plus, Tr("Nova guia"));
        WindowChrome.SetIsHitTestVisibleInChrome(_plus, true);
        _plus.Click += (_, _) => AddTab(Folder.Computer);
        _tabRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Children = { _tabBar, _plus } };
        var strip = new DockPanel { Height = 40, Margin = new(10, 0, 0, 0) };
        DockPanel.SetDock(_caption, Dock.Right);
        strip.Children.Add(_caption);
        strip.Children.Add(_tabRow);
        _tabHolder = new Border { Child = strip };
        _tabHolder.SizeChanged += (_, e) => { if (e.WidthChanged && _tabs.Count > 0) DrawTabs(); };

        // ---- Lista ----
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.IsHitTestVisible = false;
        _bar.HorizontalAlignment = HorizontalAlignment.Right;
        _bar.Scroll += (_, _) => _tab.View.ScrollTo(_bar.Value);
        _rename.SetResourceReference(BackgroundProperty, "FlyoutBrush");
        _rename.SetResourceReference(ForegroundProperty, "Fg");
        _rename.SetResourceReference(BorderBrushProperty, "Accent");
        _rename.SetResourceReference(TextBoxBase.CaretBrushProperty, "Fg");
        _rename.LostKeyboardFocus += (_, _) => EndRename(true);
        _rename.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { EndRename(e.Key == Key.Enter); _tab.View.Focus(); e.Handled = true; } };
        _over.Children.Add(_rename);
        var list = new Grid { Children = { _stage, _empty, _bar, _over } };

        // ---- Rodape ----
        _zoom.Value = s.IconSize;
        _zoom.Visibility = s.Grid ? Visibility.Visible : Visibility.Hidden;
        _zoom.ValueChanged += (_, _) => { Settings.Current.IconSize = Math.Round(_zoom.Value); foreach (var t in _tabs) t.View.IconSize = Settings.Current.IconSize; };
        _zoom.PreviewMouseLeftButtonUp += (_, _) => Settings.Current.Save(false);
        var dock = new DockPanel { Margin = new(16, 0, 8, 0), Height = 32 };
        var gear = Tool(Icon("gear", 16), Tr("Ajustes") + "  Ctrl+,", SettingsWindow.Open);
        (gear.Width, gear.Height, gear.Margin) = (30, 26, new(8, 0, 0, 0));
        foreach (var e in new UIElement[] { gear, _zoom }) { DockPanel.SetDock(e, Dock.Right); dock.Children.Add(e); }
        dock.Children.Add(_status);
        _foot.Child = dock;
        _foot.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        var main = new DockPanel();
        foreach (var (e, d) in new (UIElement, Dock)[] { (_tabHolder, Dock.Top), (top, Dock.Top), (_foot, Dock.Bottom) }) { DockPanel.SetDock(e, d); main.Children.Add(e); }
        main.Children.Add(list);
        var pane = new Border { Child = main };
        pane.SetResourceReference(Border.BackgroundProperty, "Knob");
        _root.ColumnDefinitions.Add(new() { Width = new(204) });
        _root.ColumnDefinitions.Add(new());
        Grid.SetColumn(pane, 1);
        _root.Children.Add(side);
        _root.Children.Add(pane);
        Content = _root;

        StateChanged += (_, _) => _root.Margin = WindowState == WindowState.Maximized ? new(7) : default;
        SourceInitialized += (_, _) => Dress();
        Theme.Changed += Dress;
        Closed += (_, _) => { Theme.Changed -= Dress; foreach (var t in _tabs) t.Dispose(); };
        Closing += (_, _) => { if (_picker is null && WindowState == WindowState.Normal) { (Settings.Current.Width, Settings.Current.Height) = (ActualWidth, ActualHeight); Settings.Current.Save(false); } };
        PreviewKeyDown += Keys;
        PreviewMouseDown += (_, e) => { if (e.ChangedButton == MouseButton.XButton1) _tab.Back(); if (e.ChangedButton == MouseButton.XButton2) _tab.Forward(); };
        Deactivated += (_, _) => HidePeek();

        FillSide();
        AddTab(start, select);
        if (picker is not null) Become(picker);
    }

    // ---- Uma janela pronta de reserva: abrir vira so mostrar ----

    static Browser? _spare;

    public static void Prepare()
    {
        if (_spare is not null) return;
        _spare = new Browser(Folder.Computer) { WindowStartupLocation = WindowStartupLocation.Manual };
        new WindowInteropHelper(_spare).EnsureHandle();
        var size = new Size(_spare.Width, _spare.Height);
        _spare._root.Measure(size);
        _spare._root.Arrange(new(size));
    }

    /// <summary>A janela de reserva, ou uma nova, ja na pasta pedida.</summary>
    public static Browser Take(string start, string? select = null, Picker? picker = null)
    {
        if (_spare is not { } w) return new(start, select, picker);
        _spare = null;
        if (picker is not null) w.Become(picker); else (w.Width, w.Height) = (Settings.Current.Width, Settings.Current.Height);
        w._tab.Look();
        (w._asGrid.IsChecked, w._asList.IsChecked) = (Settings.Current.Grid, !Settings.Current.Grid);
        w._zoom.Visibility = Settings.Current.Grid ? Visibility.Visible : Visibility.Hidden;
        _ = w._tab.Go(start, select, false);
        w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, w.FillSide); // os discos podem ter mudado
        return w;
    }
    /// <summary>Mostra a pasta: na janela que ja a tem aberta ou em uma nova.</summary>
    public static Tab Reveal(string path, string? select = null)
    {
        Browser? w = null;
        if (path != Folder.Computer)
            foreach (var b in Application.Current.Windows.OfType<Browser>().Where(b => b != _spare && b._picker is null && b.IsVisible))
                if (b._tabs.Find(t => t.Query == "" && t.Path.TrimEnd('\\').Equals(path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) is { } open) { w = b; if (open != b._tab) b.Pick(open); break; }
        if (w is null)
        {
            w = Take(path, select);
            w.Closed += (_, _) => { if (Application.Current.Windows.OfType<Browser>().All(IsSpare)) { Pictures.Drop(); Lean.Soon(); } };
            w.Show();
            w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Prepare);
        }
        else if (select is not null) w._tab.SelectWhenThere(select);
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        Native.Lead(new WindowInteropHelper(w).Handle);
        ShellMenu.Warm(w._handle);
        return w._tab;
    }

    public static bool IsSpare(Window w) => w == _spare;

    void Become(Picker picker)
    {
        _picker = picker;
        (Width, Height, MinWidth, MinHeight) = (900, 580, 640, 420);
        // Escolher um arquivo e uma tarefa so: no lugar das guias, o que o programa pediu.
        _tabRow.Children.Clear();
        var asked = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new(6, 0, 0, 7) };
        asked.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Title)) { Source = this });
        _tabRow.Children.Add(asked);
        for (var i = 0; i < 2; i++) _caption.Children[i].Visibility = Visibility.Collapsed;
        _tab.View.Many = picker.Many;
        _foot.Child = picker.Build(this);
        _tab.Filter = picker.Accepts;
    }

    /// <summary>Um ajuste mudou: todas as janelas acompanham.</summary>
    internal static void Follow(bool again = false)
    {
        var s = Settings.Current;
        if (again) Tab.ForgetAll();
        foreach (var b in All)
        {
            (b._asGrid.IsChecked, b._asList.IsChecked, b._zoom.Value) = (s.Grid, !s.Grid, s.IconSize);
            b._zoom.Visibility = s.Grid ? Visibility.Visible : Visibility.Hidden;
            foreach (var t in b._tabs) { t.Resort(); if (again) _ = t.Read(true); }
        }
    }

    /// <summary>Cantos, tema e o vidro do Windows atras da barra lateral.</summary>
    void Dress()
    {
        _handle = new WindowInteropHelper(this).Handle;
        if (_handle == 0) return;
        if (HwndSource.FromHwnd(_handle)?.CompositionTarget is { } t) t.BackgroundColor = Colors.Transparent;
        Native.Dwm(_handle, 20, Theme.IsLight ? 0 : 1);
        Native.Dwm(_handle, 33, 2);
        Native.Dwm(_handle, 38, 3);
    }

    // ---- Barra lateral ----

    List<Place> _pins = [], _recent = [], _clouds = [], _drives = [];
    int _filling;

    /// <summary>Desenha com o que ja se sabe e pergunta o resto; cada parte entra quando chega.</summary>
    void FillSide()
    {
        var turn = ++_filling;
        _clouds = Places.Clouds();
        DrawSide();
        async void Then(Task<List<Place>> ask, Action<List<Place>> put) { var l = await ask; if (turn != _filling) return; put(l); DrawSide(); }
        Then(Places.Drives(), l => _drives = l);
        Then(Places.Pinned(), l => _pins = l);
        Then(Places.Recent(), l => _recent = l);
    }

    void DrawSide()
    {
        _side.Children.Clear();
        Section(Tr("Favoritos"), Places.Top());
        Section(Tr("Galeria"), Places.Gallery());
        Section(Tr("Fixados"), _pins, Tr("Botão direito em uma pasta para fixar"));
        if (_recent.Count > 0) Section(Tr("Recentes"), _recent);
        if (_clouds.Count > 0) Section(Tr("Nuvem"), _clouds);
        Section(Tr("Locais"), [new(Tr("Este computador"), Folder.Computer, "laptop"), .. _drives]);
        MarkSide();
    }

    static IEnumerable<Browser> All => Application.Current.Windows.OfType<Browser>();
    internal static void FillSides() { foreach (var b in All) b.FillSide(); }

    static bool IsPinned(string path) => Settings.Current.Pins?.Contains(path, StringComparer.OrdinalIgnoreCase) == true;
    /// <summary>Fixa as que faltam ou, se ja estao todas, tira.</summary>
    static void TogglePin(params string[] paths)
    {
        var pins = Settings.Current.Pins ??= [];
        var all = paths.All(IsPinned);
        foreach (var path in paths) if (all) pins.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)); else if (!IsPinned(path)) pins.Add(path);
        if (!all) Settings.Current.Closed.Remove(Tr("Fixados")); // recolhida, pareceria que nada aconteceu
        Settings.Current.Save(false);
        FillSides();
    }

    void SideMenu(Place p)
    {
        var m = new ContextMenu { Placement = PlacementMode.MousePoint };
        void Add(string icon, string text, Action act) { var i = new MenuItem { Header = text, Icon = Icon(icon, 16) }; i.Click += (_, _) => act(); m.Items.Add(i); }
        var folder = p.Path == Folder.Computer || p.Icon != "document" || Directory.Exists(p.Path);
        Add("open", Tr("Abrir"), () => OpenPlace(p));
        if (folder && _picker is null) Add("newwindow", Tr("Abrir em nova guia"), () => AddTab(p.Path));
        if (!folder) Add("folder", Tr("Mostrar na pasta"), () => Go(Path.GetDirectoryName(p.Path)!, p.Path));
        if (folder && p.Path != Folder.Computer) Add(IsPinned(p.Path) ? "unpin" : "pin", IsPinned(p.Path) ? Tr("Desafixar") : Tr("Fixar na barra lateral"), () => TogglePin(p.Path));
        m.IsOpen = true;
    }

    void OpenPlace(Place p)
    {
        if (p.Picture is null) { Go(p.Path); return; }
        if (_picker is not null) Go(Path.GetDirectoryName(p.Path)!, p.Path); else ShellApi.Execute(p.Path, null, _handle);
    }

    void Section(string title, List<Place> places, string hint = "")
    {
        var closed = Settings.Current.Closed.Contains(title);
        var head = Dim(11);
        (head.Text, head.FontWeight) = (title, FontWeights.SemiBold);
        var arrow = Dim(8);
        (arrow.Text, arrow.FontFamily, arrow.Margin, arrow.Visibility) = (closed ? "\uE76C" : "\uE70D", new("Segoe Fluent Icons"), new(0, 0, 6, 0), closed ? Visibility.Visible : Visibility.Hidden);
        DockPanel.SetDock(arrow, Dock.Right);
        var bar = new DockPanel { Margin = new(9, 10, 0, 4), Background = Brushes.Transparent, Children = { arrow, head } };
        WindowChrome.SetIsHitTestVisibleInChrome(bar, true);
        bar.MouseEnter += (_, _) => arrow.Visibility = Visibility.Visible;
        bar.MouseLeave += (_, _) => arrow.Visibility = closed ? Visibility.Visible : Visibility.Hidden;
        bar.MouseLeftButtonUp += (_, _) => { if (!Settings.Current.Closed.Remove(title)) Settings.Current.Closed.Add(title); Settings.Current.Save(false); foreach (var w in All) w.DrawSide(); };
        _side.Children.Add(bar);
        if (closed) return;
        if (places.Count == 0 && hint != "") { var h = Dim(11.5); (h.Text, h.Margin, h.TextWrapping) = (hint, new(9, 0, 6, 4), TextWrapping.Wrap); _side.Children.Add(h); }
        foreach (var p in places)
        {
            var name = new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            var row = new DockPanel { Children = { p.Picture is { } own ? new Image { Source = own, Width = 17, Height = 17 } : Icon(p.Icon, 17), new StackPanel { Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name } } } };
            if (p.Used >= 0)
            {
                // Quanto do disco esta cheio, sem precisar abrir nada.
                var rail = new Grid { Height = 3, Margin = new(0, 4, 4, 1) };
                rail.ColumnDefinitions.Add(new() { Width = new(Math.Max(0.01, p.Used), GridUnitType.Star) });
                rail.ColumnDefinitions.Add(new() { Width = new(Math.Max(0.01, 1 - p.Used), GridUnitType.Star) });
                var all = new Border { CornerRadius = new(1.5) };
                all.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
                Grid.SetColumnSpan(all, 2);
                var full = new Border { CornerRadius = new(1.5) };
                if (p.Used > 0.9) full.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)); else full.SetResourceReference(Border.BackgroundProperty, "Accent");
                rail.Children.Add(all);
                rail.Children.Add(full);
                ((StackPanel)row.Children[1]).Children.Add(rail);
            }
            var b = new Border { CornerRadius = new(7), Padding = new(9, p.Used >= 0 ? 4 : 5, 6, p.Used >= 0 ? 4 : 5), Child = row, Tag = p.Path, Background = Brushes.Transparent, AllowDrop = p.Path != Folder.Computer && p.Picture is null };
            // O topo da barra fica na faixa que arrasta a janela: sem isto, o clique nao chegava na Area de Trabalho.
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.MouseRightButtonUp += (_, e) => { SideMenu(p); e.Handled = true; };
            if (p.Detail != "") b.ToolTip = p.Detail;
            b.MouseEnter += (_, _) => { if (!IsHere(b)) b.SetResourceReference(Border.BackgroundProperty, "HoverBrush"); };
            b.MouseLeave += (_, _) => MarkSide();
            b.MouseLeftButtonUp += (_, _) => OpenPlace(p);
            b.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && _picker is null && p.Picture is null) AddTab(p.Path); };
            b.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? (e.KeyStates & DragDropKeyStates.ShiftKey) != 0 ? DragDropEffects.Move : DragDropEffects.Copy : DragDropEffects.None; b.SetResourceReference(Border.BackgroundProperty, "OpenBrush"); e.Handled = true; };
            b.DragLeave += (_, _) => MarkSide();
            b.Drop += (_, e) => { MarkSide(); if (e.Data.GetData(DataFormats.FileDrop) is string[] f) _ = ShellApi.Transfer(f, p.Path, (e.KeyStates & DragDropKeyStates.ShiftKey) != 0, _handle); };
            _side.Children.Add(b);
        }
    }

    internal void ToggleForTrial(string title) => _side.Children.OfType<DockPanel>().First(d => d.Children.OfType<TextBlock>().Any(t => t.Text == title)).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
    internal List<(string, Point)> PointsForTrial() => [.. _side.Children.OfType<Border>().Where(b => b.TranslatePoint(new(0, 0), this).Y < ActualHeight - 30).Select(b => ((string)b.Tag, b.PointToScreen(new(60, 12))))];
    internal List<(string, Action)> SideForTrial() => [.. _side.Children.OfType<Border>().Select(b => ((string)b.Tag, (Action)(() => _side.Children.OfType<Border>().First(x => (string)x.Tag == (string)b.Tag).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent }))))];

    bool IsHere(Border b) => _tab is not null && string.Equals(((string)b.Tag).TrimEnd('\\'), _tab.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    void MarkSide() { foreach (var b in _side.Children.OfType<Border>()) if (IsHere(b)) b.SetResourceReference(Border.BackgroundProperty, "OpenBrush"); else b.Background = Brushes.Transparent; }

    // ---- Abas ----

    public void AddTab(string path, string? select = null)
    {
        var t = new Tab();
        var v = t.View;
        if (_picker is { } p) { v.Many = p.Many; t.Filter = p.Accepts; }
        t.Changed += () => { if (t == _tab) Refresh(); DrawTabs(); };
        v.Opened += e => OpenEntry(e);
        v.OpenedAside += e => { if (e.IsFolder && _picker is null) AddTab(e.Path); };
        v.SelectionChanged += () => { if (t != _tab) return; Count(); if (_peek is not null && v.Focused is { } f) _peek.Show(f); _picker?.Chose([.. v.Selection]); };
        v.Scrolled += () => { if (t == _tab) SyncBar(); EndRename(true); };
        v.SortAsked += by => { var s = Settings.Current; (s.Descending, s.Sort) = (s.Sort == by ? !s.Descending : by is SortBy.Date or SortBy.Size, by); s.Save(false); foreach (var x in _tabs) x.Resort(); };
        v.MenuAsked += e => OpenMenu(e);
        v.Zoomed += d =>
        {
            // Diminuir alem do menor icone vira lista; aumentar na lista volta aos icones.
            if (!v.Grid) { if (d > 0) { _zoom.Value = _zoom.Minimum; SetGrid(true); } }
            else if (d < 0 && _zoom.Value <= _zoom.Minimum) SetGrid(false);
            else _zoom.Value *= d > 0 ? 1.18 : 1 / 1.18;
        };
        v.DragAsked += () =>
        {
            var paths = v.Selection.Select(x => x.Path).ToList();
            DragDrop.DoDragDrop(v, ShellApi.Pack(paths, false), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        };
        v.Dropped += (to, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) _ = ShellApi.Transfer(f, to?.Path ?? t.Path, e.Effects == DragDropEffects.Move, _handle); };
        _tabs.Add(t);
        t.Start(path);
        Pick(t);
        _ = t.Go(path, select, false);
    }

    void Pick(Tab t)
    {
        _tab = t;
        _find.Text = t.Query;
        _stage.Child = t.View;
        DrawTabs();
        Refresh();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => t.View.Focus());
    }

    void CloseTab(Tab t)
    {
        if (_tabs.Count == 1) { Close(); return; }
        var i = _tabs.IndexOf(t);
        _tabs.Remove(t);
        _closed.Add(t.Path);
        t.Dispose();
        if (t == _tab) Pick(_tabs[Math.Min(i, _tabs.Count - 1)]); else DrawTabs();
    }

    void DrawTabs()
    {
        if (_picker is not null) return;
        _tabBar.Children.Clear();
        var room = _tabHolder.ActualWidth > 0 ? _tabHolder.ActualWidth - 200 : 600;
        var width = Math.Clamp(room / _tabs.Count - 4, 64, 200);
        foreach (var t in _tabs)
        {
            var here = t == _tab;
            var close = Styled(new Button { Content = "\uE8BB", FontSize = 8, Width = 20, Height = 20, ToolTip = Tr("Fechar guia") + "  Ctrl+W", Visibility = here || width > 110 ? Visibility.Visible : Visibility.Collapsed }, "RoundButton");
            close.Click += (_, _) => CloseTab(t);
            DockPanel.SetDock(close, Dock.Right);
            var name = new TextBlock { Text = t.Title, Margin = new(7, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, FontWeight = here ? FontWeights.SemiBold : FontWeights.Normal };
            var icon = t.Path == Folder.Computer ? "laptop" : t.Path.Length <= 3 ? "drive" : "winfolder";
            var b = new Border { CornerRadius = new(9), Height = 32, Width = width, Margin = new(0, 0, 4, 0), Padding = new(10, 0, 6, 0), AllowDrop = true, ToolTip = t.Path == Folder.Computer ? null : t.Path, Child = new DockPanel { Children = { Icon(icon, 15), close, name } } };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            if (here) b.SetResourceReference(Border.BackgroundProperty, "OpenBrush"); else b.Background = Brushes.Transparent;
            b.MouseEnter += (_, _) => { if (t != _tab) b.SetResourceReference(Border.BackgroundProperty, "HoverBrush"); };
            b.MouseLeave += (_, _) => { if (t != _tab) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += (_, _) => { if (t != _tab) Pick(t); };
            b.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(t); };
            b.MouseRightButtonUp += (_, e) => { TabMenu(t); e.Handled = true; };
            // Arrastar arquivos por cima mostra a guia, para soltar nela.
            b.DragEnter += (_, _) => { if (t != _tab) Dispatcher.BeginInvoke(() => Pick(t)); };
            _tabBar.Children.Add(b);
        }
    }

    void TabMenu(Tab t)
    {
        var m = new ContextMenu { Placement = PlacementMode.MousePoint };
        void Add(string text, Action act, bool enabled = true) { var i = new MenuItem { Header = text, IsEnabled = enabled }; i.Click += (_, _) => act(); m.Items.Add(i); }
        Add(Tr("Nova guia"), () => AddTab(Folder.Computer));
        Add(Tr("Duplicar guia"), () => AddTab(t.Path));
        m.Items.Add(new Separator());
        Add(Tr("Fechar guia"), () => CloseTab(t));
        Add(Tr("Fechar as outras guias"), () => { foreach (var o in _tabs.Where(o => o != t).ToList()) CloseTab(o); }, _tabs.Count > 1);
        m.IsOpen = true;
    }

    // ---- Andar pelas pastas ----

    public void Go(string path, string? select = null) { _find.Text = ""; _ = _tab.Go(path, select); _tab.View.Focus(); }

    void Visit(string text)
    {
        text = Environment.ExpandEnvironmentVariables(text.Trim().Trim('"'));
        _tab.View.Focus();
        if (Directory.Exists(text)) Go(text);
        else if (File.Exists(text)) Go(Path.GetDirectoryName(text)!, text);
        else if (text.Contains("://") || text.StartsWith("shell:") || text.StartsWith("ms-")) ShellApi.Execute(text);
        else System.Media.SystemSounds.Beep.Play();
    }

    void EditPath() { _path.Visibility = Visibility.Collapsed; _edit.Visibility = Visibility.Visible; _edit.Text = _tab.Path == Folder.Computer ? "" : _tab.Path; _edit.Focus(); _edit.SelectAll(); }
    void EndPath() { _edit.Visibility = Visibility.Collapsed; _path.Visibility = Visibility.Visible; }

    void Refresh()
    {
        if (_picker is null) Title = _tab.Title;
        _backButton.IsEnabled = _tab.CanBack;
        _forwardButton.IsEnabled = _tab.CanForward;
        if (_tab.Query == "" && _find.Text != "") _find.Text = "";
        DrawPath();
        MarkSide();
        Count();
        SyncBar();
        _empty.Text = _tab.Trouble != "" ? _tab.Trouble : _tab.View.Items.Length > 0 || _tab.Busy ? "" : _tab.Query != "" ? Tr("Nada encontrado") : Tr("Pasta vazia");
    }

    void DrawPath()
    {
        _path.Children.Clear();
        var parts = new List<string>();
        for (string? p = _tab.Path; p is not null && p != Folder.Computer; p = Folder.Parent(p)) parts.Insert(0, p);
        if (_tab.Path == Folder.Computer) parts.Add(Folder.Computer);
        // Caminho fundo: ficam as ultimas pastas, as que importam, ate onde couber.
        var room = _path.Parent is Grid { ActualWidth: > 0 } g ? g.ActualWidth : 400;
        for (var from = Math.Max(0, parts.Count - 4); from < parts.Count; from++)
        {
            Crumbs(parts.Skip(from));
            _path.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            if (_path.DesiredSize.Width <= room) break;
        }
    }

    void Crumbs(IEnumerable<string> parts)
    {
        _path.Children.Clear();
        foreach (var p in parts)
        {
            if (_path.Children.Count > 0) { var sep = Dim(9); (sep.Text, sep.FontFamily, sep.Margin) = ("\uE76C", new("Segoe Fluent Icons"), new(3, 1, 3, 0)); _path.Children.Add(sep); }
            var last = p == _tab.Path;
            var t = new TextBlock { Text = p.Length <= 3 ? p.TrimEnd('\\') : Folder.TitleOf(p), FontWeight = last ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 12.5, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
            var b = new Border { CornerRadius = new(6), Padding = new(5, 3, 5, 4), Child = t, Background = Brushes.Transparent, Cursor = Cursors.Arrow };
            b.MouseEnter += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonDown += (_, e) => { if (!last) { Go(p); e.Handled = true; } };
            _path.Children.Add(b);
        }
    }

    void Count()
    {
        var v = _tab.View;
        var n = v.Items.Length;
        var text = n == 1 ? Tr("1 item") : Tr("{0} itens", n.ToString("N0", Culture));
        if (v.SelectedCount > 0)
        {
            var bytes = v.Selection.Where(e => !e.IsFolder).Sum(e => e.Size);
            text = Tr("{0} de {1} selecionados", v.SelectedCount.ToString("N0", Culture), n.ToString("N0", Culture)) + (bytes > 0 ? " · " + Folder.SizeText(bytes) : "");
        }
        _status.Text = _tab.Query != "" && _tab.Busy ? text + " · " + Tr("procurando…") : text;
    }

    void SyncBar()
    {
        var v = _tab.View;
        (_bar.Maximum, _bar.ViewportSize, _bar.LargeChange, _bar.Value) = (v.Reach, v.ActualHeight, Math.Max(1, v.ActualHeight * 0.9), v.Offset);
        _bar.Visibility = v.Reach > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    void SetGrid(bool on)
    {
        (_asGrid.IsChecked, _asList.IsChecked) = (on, !on);
        Settings.Current.Grid = on;
        Settings.Current.Save(false);
        foreach (var t in _tabs) t.Look();
        _zoom.Visibility = on ? Visibility.Visible : Visibility.Hidden;
    }

    // ---- Acoes ----

    void OpenEntry(Entry e)
    {
        if (e.IsFolder) { Go(e.Path); return; }
        if (_picker is { } p) { p.Accept(); return; }
        Places.Used(e.Path);
        if (!ShellApi.Execute(e.Path, null, _handle)) ShellApi.Execute(e.Path, "openas", _handle);
    }

    List<string> Chosen => [.. _tab.View.Selection.Select(e => e.Path)];

    void Copy(bool cut)
    {
        var paths = Chosen;
        if (paths.Count == 0) return;
        try { Clipboard.SetDataObject(ShellApi.Pack(paths, cut), true); }
        catch (System.Runtime.InteropServices.COMException) { return; } // outro programa segurava a area de transferencia
        foreach (var t in _tabs) { t.View.Cut.Clear(); if (cut) t.View.Cut.UnionWith(paths); t.View.InvalidateVisual(); }
    }

    async void Paste()
    {
        if (_tab.Path == Folder.Computer) return;
        IDataObject? data;
        try { data = Clipboard.GetDataObject(); } catch (System.Runtime.InteropServices.COMException) { return; }
        if (data?.GetData(DataFormats.FileDrop) is string[] files)
        {
            var cut = ShellApi.WasCut(data);
            var ok = await ShellApi.Transfer(files, _tab.Path, cut, _handle);
            if (cut && ok) { try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.COMException) { } foreach (var t in _tabs) t.View.Cut.Clear(); }
            return;
        }
        // Uma imagem ou um texto copiado vira arquivo.
        if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
        {
            var to = Free(Path.Combine(_tab.Path, Tr("Imagem colada") + ".png"));
            using (var f = File.Create(to)) { var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); png.Save(f); }
            _tab.SelectWhenThere(to);
        }
        else if (Clipboard.ContainsText())
        {
            var to = Free(Path.Combine(_tab.Path, Tr("Texto colado") + ".txt"));
            File.WriteAllText(to, Clipboard.GetText());
            _tab.SelectWhenThere(to);
        }
    }

    static string Free(string path)
    {
        var (dir, name, ext) = (Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path), Path.GetExtension(path));
        for (var i = 2; Path.Exists(path); i++) path = Path.Combine(dir, $"{name} {i}{ext}");
        return path;
    }

    async void NewFolder()
    {
        if (_tab.Path == Folder.Computer) return;
        try
        {
            var to = Free(Path.Combine(_tab.Path, Tr("Nova pasta")));
            Directory.CreateDirectory(to);
            await _tab.Read(true);
            if (_tab.View.Select(to)) BeginRename();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(this, e.Message, "MacFiles"); }
    }

    void BeginRename()
    {
        var v = _tab.View;
        if (v.Focused is not { IsDrive: false } e) return;
        var r = v.NameBox(v.FocusIndex);
        _renaming = e;
        _rename.Text = e.Name;
        (_rename.Width, _rename.TextAlignment) = (Math.Min(r.Width, 420), v.Grid ? TextAlignment.Center : TextAlignment.Left);
        Canvas.SetLeft(_rename, r.X);
        Canvas.SetTop(_rename, r.Y - 1);
        _rename.Visibility = Visibility.Visible;
        _rename.Focus();
        _rename.Select(0, e.IsFolder ? e.Name.Length : Path.GetFileNameWithoutExtension(e.Name).Length);
    }

    async void EndRename(bool keep)
    {
        if (_renaming is not { } e) return;
        _renaming = null;
        _rename.Visibility = Visibility.Collapsed;
        var name = _rename.Text.Trim();
        if (!keep || name == "" || name == e.Name) return;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { System.Media.SystemSounds.Beep.Play(); return; }
        if (await ShellApi.Rename(e.Path, name, _handle)) { _tab.SelectWhenThere(Path.Combine(Path.GetDirectoryName(e.Path)!, name)); }
    }

    async void Delete(bool forever)
    {
        var paths = Chosen;
        if (paths.Count == 0 || _tab.Path == Folder.Computer) return;
        await ShellApi.Delete(paths, forever, _handle);
    }

    async void Zip()
    {
        var items = _tab.View.Selection.ToList();
        if (items.Count == 0) return;
        var to = Free(Path.Combine(_tab.Path, (items.Count == 1 ? Path.GetFileNameWithoutExtension(items[0].Name) : _tab.Title) + ".zip"));
        await Trying(() =>
        {
            using var z = ZipFile.Open(to + ".tmp", ZipArchiveMode.Create);
            foreach (var e in items)
            {
                if (!e.IsFolder) { z.CreateEntryFromFile(e.Path, e.Name); continue; }
                foreach (var f in Directory.EnumerateFiles(e.Path, "*", SearchOption.AllDirectories)) z.CreateEntryFromFile(f, e.Name + "/" + Path.GetRelativePath(e.Path, f).Replace('\\', '/'));
            }
        }, () => File.Move(to + ".tmp", to), () => File.Delete(to + ".tmp"));
        _tab.SelectWhenThere(to);
    }

    async void Unzip(string zip)
    {
        var to = Free(Path.Combine(Path.GetDirectoryName(zip)!, Path.GetFileNameWithoutExtension(zip)));
        await Trying(() => ZipFile.ExtractToDirectory(zip, to), () => { }, () => { });
        _tab.SelectWhenThere(to);
    }

    async Task Trying(Action work, Action after, Action undo)
    {
        Mouse.OverrideCursor = Cursors.AppStarting;
        try { await Task.Run(() => { work(); after(); }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { undo(); MessageBox.Show(this, e.Message, "MacFiles"); }
        finally { Mouse.OverrideCursor = null; }
    }

    // ---- O menu do botao direito: as nossas opcoes e, no meio, todas as do Windows ----

    static readonly HashSet<string> Ours = ["open", "opennewwindow", "opennewtab", "explore", "cut", "copy", "paste", "delete", "rename", "properties", "copyaspath", "pintohome", "unpinfromhome"];

    async void OpenMenu(Entry? on)
    {
        var v = _tab.View;
        var m = MenuFor(on);
        var at = Mouse.GetPosition(v);
        (m.Placement, m.PlacementRectangle) = (PlacementMode.RelativePoint, new(at, new Size(0, 0)));
        if (on is null && _tab.Path == Folder.Computer) { m.IsOpen = true; return; }
        var ask = ShellMenu.Ask(Chosen, on is null ? _tab.Path : Path.GetDirectoryName(on.Path) ?? on.Path, on is null, _handle, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        // Quase sempre chega a tempo; se um programa demorar, o nosso menu abre e o resto entra depois.
        await Task.WhenAny(ask, Task.Delay(250));
        if (ask.IsCompleted) { Merge(m, await ask); m.IsOpen = true; return; }
        m.IsOpen = true;
        Merge(m, await ask);
    }

    internal static void Merge(ContextMenu m, ShellMenu? shell)
    {
        if (shell is null) return;
        var at = Native.Cursor();
        MenuItem Turn(ShellMenu.Item x)
        {
            var i = new MenuItem { Header = new TextBlock { Text = x.Text, MaxWidth = 330, TextTrimming = TextTrimming.CharacterEllipsis }, IsEnabled = x.Enabled };
            i.Icon = x.Checked ? Glyph("\uE73E", 12) : x.Icon is { } p ? new Image { Source = p, Width = 16, Height = 16 } : null;
            if (x.Sub == 0) { i.Click += (_, e) => { if (e.OriginalSource == i) shell.Run(x, at.X, at.Y); }; return i; }
            i.Items.Add(new MenuItem { Header = "…", IsEnabled = false });
            var asked = false;
            i.SubmenuOpened += async (_, e) =>
            {
                if (e.OriginalSource != i || asked) return;
                asked = true;
                var all = await shell.Open(x);
                i.Items.Clear();
                foreach (var y in all) i.Items.Add(y.IsLine ? new Separator() : Turn(y));
                if (all.Count == 0) i.Items.Add(new MenuItem { Header = Tr("Vazio"), IsEnabled = false });
            };
            return i;
        }
        var mark = m.Items.OfType<Separator>().First(s => Equals(s.Tag, "windows"));
        var to = m.Items.IndexOf(mark);
        foreach (var x in shell.Items)
        {
            if (x.IsLine) { m.Items.Insert(to++, new Separator()); continue; }
            if (Ours.Contains(x.Verb)) continue;
            m.Items.Insert(to++, Turn(x));
        }
        foreach (var ours in m.Items.OfType<MenuItem>().Where(i => Equals(i.Tag, "terminal") && shell.Items.Any(x => x.Text == (string)i.Header)).ToList()) m.Items.Remove(ours);
        // O "Abrir com" do Windows ja traz os programas: o nosso sai.
        if (shell.Items.Any(x => x.Sub != 0 && x.Text.StartsWith(Tr("Abrir com"), StringComparison.CurrentCultureIgnoreCase)) && m.Items.OfType<MenuItem>().FirstOrDefault(i => Equals(i.Tag, "openas")) is { } old) m.Items.Remove(old);
        for (var i = m.Items.Count - 1; i >= 0; i--)
            if (m.Items[i] is Separator && (i == 0 || i == m.Items.Count - 1 || m.Items[i - 1] is Separator)) m.Items.RemoveAt(i);
        // A escolha roda logo depois de o menu fechar.
        m.Closed += async (_, _) => { await Task.Delay(400); shell.Drop(); };
    }

    MenuItem Choice(string text, bool on, Action act) { var i = new MenuItem { Header = text, Icon = on ? Glyph("\uE73E", 12) : null }; i.Click += (_, _) => act(); return i; }

    void SortTo(SortBy by, bool down) { var s = Settings.Current; (s.Sort, s.Descending) = (by, down); s.Save(false); foreach (var t in _tabs) t.Resort(); }

    MenuItem SortItems()
    {
        var s = Settings.Current;
        var m = new MenuItem { Header = Tr("Ordenar por"), Icon = Icon("sliders", 16) };
        foreach (var (by, text) in new[] { (SortBy.Name, Tr("Nome")), (SortBy.Date, Tr("Data")), (SortBy.Kind, Tr("Tipo")), (SortBy.Size, Tr("Tamanho")) }) m.Items.Add(Choice(text, s.Sort == by, () => SortTo(by, by is SortBy.Date or SortBy.Size)));
        m.Items.Add(new Separator());
        m.Items.Add(Choice(Tr("Crescente"), !s.Descending, () => SortTo(s.Sort, false)));
        m.Items.Add(Choice(Tr("Decrescente"), s.Descending, () => SortTo(s.Sort, true)));
        return m;
    }

    MenuItem GroupItems()
    {
        var now = Settings.Current.GroupOf(_tab.Path);
        var m = new MenuItem { Header = Tr("Agrupar por"), Icon = Icon("layers", 16), IsEnabled = _tab.Path != Folder.Computer };
        foreach (var (by, text) in Groupings) m.Items.Add(Choice(text, now == by, () => { Settings.Current.SetGroup(_tab.Path, by); foreach (var t in All.SelectMany(b => b._tabs)) t.Resort(); }));
        return m;
    }
    internal static (GroupBy, string)[] Groupings => [(GroupBy.None, Tr("Nenhum")), (GroupBy.Name, Tr("Nome")), (GroupBy.Date, Tr("Data")), (GroupBy.Kind, Tr("Tipo")), (GroupBy.Size, Tr("Tamanho"))];

    void OrderMenu()
    {
        var m = new ContextMenu { PlacementTarget = _order, Placement = PlacementMode.Bottom };
        void Title(string text) { var t = Dim(11); (t.Text, t.FontWeight) = (text, FontWeights.SemiBold); m.Items.Add(new MenuItem { Header = t, IsEnabled = false }); }
        void Move(MenuItem from) { foreach (var i in from.Items.Cast<object>().ToList()) { from.Items.Remove(i); m.Items.Add(i); } }
        Title(Tr("Ordenar por"));
        Move(SortItems());
        if (_tab.Path != Folder.Computer) { m.Items.Add(new Separator()); Title(Tr("Agrupar esta pasta por")); Move(GroupItems()); }
        m.IsOpen = true;
    }

    internal ContextMenu MenuFor(Entry? on)
    {
        var v = _tab.View;
        var m = new ContextMenu { PlacementTarget = v };
        MenuItem Add(string text, string? icon, Action act, string keys = "", bool enabled = true)
        {
            var i = new MenuItem { Header = text, InputGestureText = keys, IsEnabled = enabled };
            if (icon is not null) i.Icon = Icon(icon, 16);
            i.Click += (_, _) => act();
            m.Items.Add(i);
            return i;
        }
        void Line(string? tag = null) => m.Items.Add(new Separator { Tag = tag });
        void Pin(params string[] paths) { var on = paths.All(IsPinned); Add(on ? Tr("Desafixar da barra lateral") : Tr("Fixar na barra lateral"), on ? "unpin" : "pin", () => TogglePin(paths)); }
        var (real, one) = (_tab.Path != Folder.Computer, v.SelectedCount == 1);
        if (on is not null)
        {
            Add(Tr("Abrir"), "open", () => OpenEntry(on), "Enter");
            if (on.IsFolder && _picker is null) Add(Tr("Abrir em nova guia"), "newwindow", () => AddTab(on.Path));
            if (!on.IsFolder) Add(Tr("Espiar"), "hide", TogglePeek, Tr("Espaço"));
            if (!on.IsFolder && _picker is null) Add(Tr("Abrir com…"), "apps", () => ShellApi.Execute(on.Path, "openas", _handle)).Tag = "openas";
            if (_tab.Query != "") Add(Tr("Mostrar na pasta"), "folder", () => Go(Path.GetDirectoryName(on.Path)!, on.Path));
            if (on.IsFolder && v.Selection.All(x => x.IsFolder)) Pin([.. v.Selection.Select(x => x.Path)]);
            if (_picker is null && MacBar.CanPin(on) && MacBar.Here) Add(Tr("Manter no Dock"), "dock", () => MacBar.Pin([on.Path]));
            Line();
            Line("windows");
            Add(Tr("Recortar"), "crop", () => Copy(true), "Ctrl+X", real);
            Add(Tr("Copiar"), "copy", () => Copy(false), "Ctrl+C");
            Add(Tr("Copiar caminho"), "text", () => { try { Clipboard.SetText(string.Join(Environment.NewLine, Chosen)); } catch (System.Runtime.InteropServices.COMException) { } }, "Ctrl+Shift+C");
            Add(Tr("Duplicar"), "layers", () => _ = ShellApi.Transfer(Chosen, _tab.Path, false, _handle), "Ctrl+D", real);
            Line();
            if (on.Extension == ".zip" && one) Add(Tr("Extrair aqui"), "save", () => Unzip(on.Path));
            Add(Tr("Compactar"), "divider", Zip, enabled: real);
            Add(Tr("Renomear"), "pen", BeginRename, "F2", real && one);
            Add(Tr("Mover para a Lixeira"), "trash", () => Delete(false), "Del", real);
            Line();
            Add(Tr("Propriedades"), "info", () => ShellApi.Execute(on.Path, "properties", _handle), "Alt+Enter");
        }
        else
        {
            Add(Tr("Nova pasta"), "winfolder", NewFolder, "Ctrl+Shift+N", real);
            Add(Tr("Colar"), "copy", Paste, "Ctrl+V", real);
            Line();
            m.Items.Add(SortItems());
            m.Items.Add(GroupItems());
            Add(v.Grid ? Tr("Ver como lista") : Tr("Ver como ícones"), "apps", () => SetGrid(!v.Grid), v.Grid ? "Ctrl+2" : "Ctrl+1");
            Add(Settings.Current.ShowHidden ? Tr("Esconder arquivos ocultos") : Tr("Mostrar arquivos ocultos"), "hide", ToggleHidden, "Ctrl+H");
            Add(Tr("Atualizar"), "restart", () => _ = _tab.Read(true), "F5");
            Line();
            Line("windows");
            if (real) Pin(_tab.Path);
            if (real && _picker is null && MacBar.Here) Add(Tr("Manter esta pasta no Dock"), "dock", () => MacBar.Pin([_tab.Path]));
            Add(Tr("Abrir no Terminal"), "terminal", OpenTerminal, enabled: real).Tag = "terminal";
            Add(Tr("Abrir no Explorer do Windows"), "window", () => Explorer.Real(_tab.Path));
            Line();
            Add(Tr("Propriedades"), "info", () => ShellApi.Execute(_tab.Path, "properties", _handle), enabled: real);
        }
        return m;
    }

    void OpenTerminal()
    {
        try { Process.Start(new ProcessStartInfo("wt.exe") { UseShellExecute = true, ArgumentList = { "-d", _tab.Path } }); }
        catch (System.ComponentModel.Win32Exception) { Process.Start(new ProcessStartInfo("powershell.exe") { UseShellExecute = true, WorkingDirectory = _tab.Path }); }
    }

    void ToggleHidden() { Settings.Current.ShowHidden ^= true; Settings.Current.Save(false); Tab.ForgetAll(); foreach (var t in _tabs) _ = t.Read(true); }

    void TogglePeek()
    {
        if (_peek is not null) { HidePeek(); return; }
        if (_tab.View.Focused is not { } e) return;
        _peek = new Peek(this);
        _peek.Show(e);
    }
    void HidePeek() { _peek?.Close(); _peek = null; }

    void Keys(object s, KeyEventArgs e)
    {
        var typing = Keyboard.FocusedElement is TextBox;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var (ctrl, shift, alt) = ((Keyboard.Modifiers & ModifierKeys.Control) != 0, (Keyboard.Modifiers & ModifierKeys.Shift) != 0, (Keyboard.Modifiers & ModifierKeys.Alt) != 0);
        var browse = _picker is null;
        Action? act = (ctrl, shift, alt, key) switch
        {
            (true, false, false, Key.T) when browse => () => AddTab(Folder.Computer),
            (true, true, false, Key.T) when browse && _closed.Count > 0 => () => { var last = _closed[^1]; _closed.RemoveAt(_closed.Count - 1); AddTab(last); },
            (true, false, false, Key.W) when browse => () => CloseTab(_tab),
            (true, false, false, Key.N) when browse => () => { Take(_tab.Path).Show(); Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Prepare); },
            (true, _, false, Key.Tab) when _tabs.Count > 1 => () => Pick(_tabs[(_tabs.IndexOf(_tab) + (shift ? _tabs.Count - 1 : 1)) % _tabs.Count]),
            (true, false, false, Key.F) => () => { _find.Focus(); _find.SelectAll(); },
            (true, false, false, Key.L) or (false, false, true, Key.D) => EditPath,
            (true, true, false, Key.N) => NewFolder,
            (true, false, false, Key.H) => ToggleHidden,
            (true, false, false, Key.OemComma) => SettingsWindow.Open,
            (true, false, false, Key.D1) => () => SetGrid(true),
            (true, false, false, Key.D2) => () => SetGrid(false),
            (false, false, true, Key.Left) => _tab.Back,
            (false, false, true, Key.Right) => _tab.Forward,
            (false, false, true, Key.Up) => _tab.Up,
            (false, false, false, Key.F5) => () => _ = _tab.Read(true),
            _ => null
        };
        if (act is null && !typing) act = (ctrl, shift, alt, key) switch
        {
            (false, false, false, Key.Escape) when _peek is not null => HidePeek,
            (false, false, false, Key.Escape) when _picker is not null => Close,
            (false, false, false, Key.Space) => TogglePeek,
            (false, false, false, Key.Back) => _tab.Back,
            (false, false, false, Key.F2) => BeginRename,
            (false, false, false, Key.Enter) => () => { if (_tab.View.Selection.ToList() is { Count: > 0 } l) { if (l.Count == 1 || _picker is not null) OpenEntry(l[0]); else foreach (var x in l.Where(x => !x.IsFolder).Take(15)) OpenEntry(x); } else _picker?.Accept(); },
            (false, false, true, Key.Enter) => () => { if (_tab.View.Focused is { } f) ShellApi.Execute(f.Path, "properties", _handle); },
            (false, _, false, Key.Delete) => () => Delete(shift),
            (true, false, false, Key.A) => _tab.View.SelectAll,
            (true, false, false, Key.C) => () => Copy(false),
            (true, true, false, Key.C) => () => { if (Chosen is { Count: > 0 } c) Clipboard.SetText(string.Join(Environment.NewLine, c)); },
            (true, false, false, Key.X) => () => Copy(true),
            (true, false, false, Key.V) => Paste,
            (true, false, false, Key.D) => () => { if (_tab.Path != Folder.Computer && Chosen is { Count: > 0 } c) _ = ShellApi.Transfer(c, _tab.Path, false, _handle); },
            _ => null
        };
        if (act is null) return;
        e.Handled = true;
        act();
    }
}
