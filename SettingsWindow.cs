using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace MacFiles;

/// <summary>Os Ajustes, no desenho dos do MacBar e do MacSnap: secoes com icone ao lado e cartoes de opcoes. Tudo vale na hora.</summary>
sealed class SettingsWindow : Window
{
    static SettingsWindow? _open;
    readonly StackPanel _list = new() { Margin = new(8, 16, 8, 8) }, _page = new() { Margin = new(24, 18, 22, 16) };
    readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly List<(string Icon, string Name, Action Fill)> _sections;
    StackPanel _card = new();
    int _at;

    public static void Open()
    {
        if (_open is null) { _open = new(); _open.Closed += (_, _) => _open = null; _open.Show(); }
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    internal SettingsWindow()
    {
        (Title, Width, Height, ResizeMode, WindowStartupLocation) = (Tr("Ajustes do MacFiles"), 796, 620, ResizeMode.CanMinimize, WindowStartupLocation.CenterScreen);
        (FontFamily, FontSize, UseLayoutRounding) = (new("Segoe UI Variable Text"), 13, true);
        MaxHeight = SystemParameters.WorkArea.Height;
        SetResourceReference(BackgroundProperty, "Knob");
        SetResourceReference(ForegroundProperty, "Fg");
        _sections = [("gear", Tr("Geral"), General), ("apps", Tr("Visualização"), Views), ("dock", Tr("Barra lateral"), Side), ("window", Tr("No lugar do Explorer"), Instead), ("keyboard", Tr("Atalhos"), Keys), ("info", Tr("Sobre"), About)];
        var side = new Border { Width = 216, Child = _list, BorderThickness = new(0, 0, 1, 0) };
        side.SetResourceReference(Border.BackgroundProperty, "SideBrush");
        side.SetResourceReference(Border.BorderBrushProperty, "HoverBrush");
        DockPanel.SetDock(side, Dock.Left);
        _scroll.Content = _page;
        Content = new DockPanel { Children = { side, _scroll }, FlowDirection = Lang.Flow };
        SourceInitialized += (_, _) => Dress();
        Theme.Changed += Dress;
        Closed += (_, _) => Theme.Changed -= Dress;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Show(0);
    }

    void Dress() { var h = new WindowInteropHelper(this).Handle; if (h != 0) Native.Dwm(h, 20, Theme.IsLight ? 0 : 1); }

    internal int Count => _sections.Count;
    internal void Show(int at)
    {
        _at = at;
        _list.Children.Clear();
        for (var i = 0; i < _sections.Count; i++)
        {
            var k = i;
            var line = Line(_sections[i].Icon, _sections[i].Name);
            (((TextBlock)line.Children[1]).MaxWidth, ((TextBlock)line.Children[1]).TextWrapping) = (150, TextWrapping.Wrap);
            var b = new RadioButton { Content = line, IsChecked = i == at, Margin = new(0, 0, 0, 2), GroupName = "secoes" };
            b.SetResourceReference(StyleProperty, "SideRow");
            b.Checked += (_, _) => Show(k);
            _list.Children.Add(b);
        }
        _page.Children.Clear();
        _page.Children.Add(new TextBlock { Text = _sections[at].Name, FontFamily = new("Segoe UI Variable Display"), FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new(2, 0, 0, 14) });
        _sections[at].Fill();
        _scroll.ScrollToTop();
    }

    // ---- Pecas ----

    static StackPanel Line(string icon, string text) => new() { Orientation = Orientation.Horizontal, Children = { new Image { Source = Icons.Get(icon), Width = 20, Height = 20, Margin = new(0, 0, 11, 0) }, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };

    void Group(string heading = "")
    {
        if (heading != "")
        {
            var h = new TextBlock { Text = heading, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new(15, 0, 0, 6) };
            h.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            _page.Children.Add(h);
        }
        _card = new();
        var b = new Border { BorderThickness = new(1), CornerRadius = new(12), Padding = new(14, 2, 14, 2), Margin = new(0, 0, 0, 16), Child = _card };
        b.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        b.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        _page.Children.Add(b);
    }

    /// <summary>A largura de um cartao por dentro.</summary>
    const double Room = 796 - 16 - 216 - 1 - 46 - 30;

    void Row(string icon, string text, FrameworkElement? control = null)
    {
        if (_card.Children.Count > 0)
        {
            var line = new Rectangle { Height = 1, Margin = new(32, 0, 0, 0) };
            line.SetResourceReference(Shape.FillProperty, "HoverBrush");
            _card.Children.Add(line);
        }
        var row = new DockPanel { MinHeight = 38, LastChildFill = false, Children = { Line(icon, text) } };
        if (control is not null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(control, Dock.Right);
            System.Windows.Automation.AutomationProperties.SetName(control, text);
            row.Children.Add(control);
        }
        _card.Children.Add(row);
        var label = (StackPanel)row.Children[0];
        (((TextBlock)label.Children[1]).MaxWidth, ((TextBlock)label.Children[1]).TextWrapping) = (Room - 31, TextWrapping.Wrap);
        if (control is null) return;
        // Em algumas linguas os dois nao cabem lado a lado: o controle desce. Medido ja dentro da janela, com a fonte dela.
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        label.Measure(any);
        control.Measure(any);
        if (label.DesiredSize.Width + control.DesiredSize.Width + 12 <= Room) return;
        DockPanel.SetDock(label, Dock.Top);
        (label.Margin, control.Margin) = (new(0, 9, 0, 0), new(0, 6, 0, 9));
    }

    void Note(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(15, -8, 15, 16) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        _page.Children.Add(t);
    }

    void Switch(string icon, string text, bool on, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = on };
        c.SetResourceReference(StyleProperty, "Switch");
        c.Click += (_, _) => set(c.IsChecked == true);
        Row(icon, text, c);
    }

    void Choice<T>(string icon, string text, T now, (T, string)[] all, Action<T> set)
    {
        var line = new WrapPanel { MaxWidth = Room - 4 };
        foreach (var (value, name) in all)
        {
            var r = new RadioButton { Content = name, IsChecked = Equals(value, now), GroupName = text };
            r.SetResourceReference(StyleProperty, "Segment");
            r.Click += (_, _) => set(value);
            line.Children.Add(r);
        }
        var track = new Border { CornerRadius = new(8), Padding = new(2), Child = line };
        track.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        Row(icon, text, track);
    }

    Button Plain(string text, Action act)
    {
        var b = new Button { Content = text };
        b.SetResourceReference(StyleProperty, "PlainButton");
        b.Click += (_, _) => act();
        return b;
    }

    // ---- Secoes ----

    static Settings S => Settings.Current;

    void General()
    {
        Group();
        Switch("power", Tr("Iniciar com o Windows"), Startup.On, on => Startup.On = on);
        Note(Tr("Fica pronto em segundo plano, para as pastas abrirem na hora."));
        Group(Tr("Aparência"));
        Choice("contrast", Tr("Tema"), S.Theme, [(ThemeChoice.Auto, Tr("Automático")), (ThemeChoice.Light, Tr("Claro")), (ThemeChoice.Dark, Tr("Escuro"))], v => { S.Theme = v; S.Save(); });
        var colors = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (color, name) in new[] { ("#0A84FF", Tr("Azul")), ("#BF5AF2", Tr("Roxo")), ("#FF375F", Tr("Rosa")), ("#FF453A", Tr("Vermelho")), ("#FF9F0A", Tr("Laranja")), ("#30D158", Tr("Verde")), ("#8E8E93", Tr("Grafite")) })
        {
            var r = new RadioButton { Background = (Brush)new BrushConverter().ConvertFromString(color)!, ToolTip = name, IsChecked = S.Accent == color, GroupName = "cor" };
            System.Windows.Automation.AutomationProperties.SetName(r, name);
            r.SetResourceReference(StyleProperty, "Swatch");
            r.Click += (_, _) => { S.Accent = color; S.Save(); };
            colors.Children.Add(r);
        }
        Row("palette", Tr("Cor de destaque"), colors);
        Tongue();
        Group();
        Row("close", Tr("Encerrar o MacFiles"), Plain(Tr("Encerrar"), () => Application.Current.Shutdown()));
    }

    /// <summary>Automatico e a lingua do Windows. A troca vale ao reabrir: as janelas ja abertas nao mudam no meio.</summary>
    void Tongue()
    {
        Group();
        var auto = Tr("Automático") + " · " + Lang.NameOf(Lang.OfWindows());
        var pick = Plain((Lang.Choice is { } code ? Lang.NameOf(code) : auto) + "  ⌄", () => { });
        pick.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = pick, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            void Add(string name, string? to)
            {
                var i = new MenuItem { Header = name, IsCheckable = false, Icon = Lang.Choice == to ? new TextBlock { Text = "\uE73E", FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12 } : null };
                i.Click += (_, _) => { Lang.Choose(to); Show(_at); };
                menu.Items.Add(i);
            }
            Add(auto, null);
            menu.Items.Add(new Separator());
            foreach (var l in Lang.All) Add(l.Name, l.Code);
            // A lista e longa: abre ja na lingua em uso.
            menu.Opened += (_, _) => Dispatcher.BeginInvoke(() => menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.Icon is not null)?.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
            menu.IsOpen = true;
        };
        Row("text", Tr("Idioma"), pick);
        if ((Lang.Choice ?? Lang.OfWindows()) == Lang.Code) return;
        Row("restart", Tr("O idioma novo aparece quando o MacFiles reabrir."), Plain(Tr("Reabrir agora"), () => Updater.Restart(true)));
    }

    void Views()
    {
        Group();
        Choice("apps", Tr("Mostrar como"), S.Mode, Browser.Looks, v => { S.Mode = v; Kept(); });
        var size = new Slider { Minimum = 48, Maximum = 220, Width = 190, Value = S.IconSize };
        size.ValueChanged += (_, _) => { S.IconSize = Math.Round(size.Value); Browser.Follow(); };
        size.LostMouseCapture += (_, _) => S.Save(false);
        Row("size", Tr("Tamanho dos ícones"), size);
        Note(Tr("Em qualquer pasta, Ctrl e a roda do mouse mudam o tamanho. Abaixo do menor ícone, vira detalhes."));
        Group(Tr("Ordem"));
        Choice("sliders", Tr("Ordenar por"), S.Sort, [(SortBy.Name, Tr("Nome")), (SortBy.Date, Tr("Data")), (SortBy.Kind, Tr("Tipo")), (SortBy.Size, Tr("Tamanho"))], v => { S.Sort = v; Kept(); });
        Choice("scroll", Tr("Sentido"), S.Descending, [(false, Tr("Crescente")), (true, Tr("Decrescente"))], v => { S.Descending = v; Kept(); });
        Choice("layers", Tr("Agrupar por"), S.Group, Browser.Groupings, v => { S.Group = v; Kept(); });
        Note(Tr("Para agrupar só uma pasta, use o botão de ordem no alto da janela dela."));
        Group();
        Switch("play", Tr("Animar os arquivos ao mover"), S.Animate, on => { S.Animate = on; S.Save(false); });
        Switch("hide", Tr("Mostrar arquivos ocultos"), S.ShowHidden, on => { S.ShowHidden = on; S.Save(false); Browser.Follow(true); });
        static void Kept() { S.Save(false); Browser.Follow(); }
    }

    void Side()
    {
        Group();
        foreach (var (icon, key, name) in new[] { ("start", "Favoritos", Tr("Favoritos")), ("picture", "Galeria", Tr("Galeria")), ("pin", "Fixados", Tr("Fixados")), ("cloud", "Nuvem", Tr("Nuvem")), ("drive", "Locais", Tr("Locais")) })
            Switch(icon, name, !S.Closed.Contains(key), on => { S.Closed.Remove(key); if (!on) S.Closed.Add(key); S.Save(false); Browser.FillSides(); });
        Switch("clock", Tr("Recentes"), S.Recents, on => { S.Recents = on; S.Save(false); Browser.FillSides(); });
        Note(Tr("Uma seção desligada fica recolhida: clique no nome dela para abrir. Recentes some por completo."));
        Group(Tr("Pastas fixadas"));
        var pins = S.Pins ?? [];
        if (pins.Count == 0) Row("pin", Tr("Nenhuma: use o botão direito em uma pasta para fixar"));
        foreach (var p in pins.ToList()) Row("winfolder", Path.GetFileName(p.TrimEnd('\\')) is { Length: > 0 } n ? n : p, Plain(Tr("Desafixar"), () => { S.Pins!.Remove(p); S.Save(false); Browser.FillSides(); Show(_at); }));
    }

    void Instead()
    {
        Group();
        Switch("folder", Tr("Abrir pastas e discos no MacFiles"), FolderLink.On, on => FolderLink.On = on);
        Switch("window", Tr("Trocar as janelas do Explorer"), S.Explorer, on => { S.Explorer = on; S.Save(); });
        Switch("save", Tr("Trocar as janelas de Abrir e Salvar"), S.Dialogs, on => { S.Dialogs = on; S.Save(); });
        Note(Tr("A primeira muda o registro do seu usuário e volta ao que era quando você desliga. A segunda cuida do Win+E e dos programas que chamam o Explorer. Lixeira e Painel de Controle continuam nele."));
        Group(Tr("Programas que ficam com a janela do Windows"));
        var box = new TextBox { Text = string.Join(", ", S.KeepDialogs), Width = 260, BorderThickness = new(0), Padding = new(8, 5, 8, 5) };
        foreach (var (p, key) in new[] { (BackgroundProperty, "Field"), (ForegroundProperty, "Fg"), (System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg") }) box.SetResourceReference(p, key);
        box.LostKeyboardFocus += (_, _) => { S.KeepDialogs = [.. box.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n)]; S.Save(); };
        Row("lock", Tr("Nomes, separados por vírgula"), box);
        Note(Tr("Exemplo: photoshop, winword."));
        Bar();
    }

    void Bar(string trouble = "")
    {
        Group("MacBar");
        TextBlock Quiet(string text) { var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 250, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text }; t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); return t; }
        var (found, here) = (MacBar.Find(), MacBar.Here);
        var old = found is { } f && f.Version < MacBar.Needs;
        Row("dock", Tr("Fixar pastas e programas no Dock"), Quiet(here ? Tr("Conectado") : found is null ? Tr("Não encontrado") : old ? Tr("Precisa da versão {0}", MacBar.Needs) : Tr("O MacBar está fechado")));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { Quiet(found is { } at ? Path.GetDirectoryName(at.Exe)! : Tr("Não encontrada")) } };
        var pick = Plain(Tr("Escolher…"), () =>
        {
            var ask = new Microsoft.Win32.OpenFolderDialog { Title = Tr("Onde está o MacBar?") };
            if (found is { } now) ask.InitialDirectory = Path.GetDirectoryName(now.Exe);
            if (ask.ShowDialog(this) == true) ChooseBar(ask.FolderName);
        });
        pick.Margin = new(10, 0, 0, 0);
        line.Children.Add(pick);
        Row("folder", Tr("Pasta do MacBar"), line);
        if (trouble != "") Note(trouble);
        else if (old && !here) Note(Tr("A versão {0} está instalada. Atualize pelos Ajustes do MacBar e abra esta página de novo.", found!.Value.Version));
    }

    internal void ChooseBar(string folder)
    {
        var good = MacBar.In(folder) is not null;
        if (good) { S.MacBarFolder = folder; S.Save(false); }
        // So a parte do MacBar muda: a pagina fica onde esta.
        var from = _page.Children.OfType<TextBlock>().First(t => t.Text == "MacBar");
        for (var i = _page.Children.IndexOf(from); i < _page.Children.Count;) _page.Children.RemoveAt(i);
        Bar(good ? "" : Tr("Não há um MacBar.exe nessa pasta."));
        _scroll.ScrollToBottom();
    }

    void Keys()
    {
        void Key(string icon, string text, string keys) { var k = Lang.Named(new TextBlock { Text = keys }, keys); k.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); Row(icon, text, k); }
        Group(Tr("Guias"));
        Key("newwindow", Tr("Nova guia"), "Ctrl+T");
        Key("close", Tr("Fechar guia"), "Ctrl+W");
        Key("undo", Tr("Reabrir a última fechada"), "Ctrl+Shift+T");
        Key("window", Tr("Nova janela"), "Ctrl+N");
        Group(Tr("Ver"));
        Key("hide", Tr("Espiar o arquivo"), Tr("Espaço"));
        Key("size", Tr("Mudar o tamanho, até virar detalhes"), "Ctrl+" + Tr("roda do mouse"));
        Key("apps", Tr("Trocar a visualização"), Tr("Ctrl+1 a Ctrl+5"));
        Key("search", Tr("Buscar"), "Ctrl+F");
        Key("text", Tr("Digitar um caminho"), "Ctrl+L");
        Key("gear", Tr("Ajustes"), "Ctrl+,");
        Group(Tr("Arquivos"));
        Key("winfolder", Tr("Nova pasta"), "Ctrl+Shift+N");
        Key("pen", Tr("Renomear"), "F2");
        Key("layers", Tr("Duplicar"), "Ctrl+D");
        Key("copy", Tr("Copiar caminho"), "Ctrl+Shift+C");
        Key("trash", Tr("Mover para a Lixeira"), "Del");
        Key("info", Tr("Propriedades"), "Alt+Enter");
    }

    void About()
    {
        Group();
        var v = new TextBlock { Text = typeof(Program).Assembly.GetName().Version!.ToString(3) };
        Lang.Named(v, v.Text);
        v.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        Row("info", Tr("Versão"), v);
        Group(Tr("Atualização"));
        Switch("restart", Tr("Atualizar sozinho"), S.AutoUpdate, on => { S.AutoUpdate = on; S.Save(); });
        var state = new TextBlock { Text = Updater.Available is { } ready ? Tr("Há a versão {0}", ready.Version) : Tr("Versão nova"), VerticalAlignment = VerticalAlignment.Center };
        Lang.Named(state, Tr("Versão"));
        Button look = null!;
        look = Plain(Updater.Available is null ? Tr("Procurar") : Tr("Atualizar agora"), async () =>
        {
            look.IsEnabled = false;
            try
            {
                if (Updater.Available is { } release)
                {
                    if (await Updater.Install(release, p => state.Text = Tr("Baixando: {0}%", (int)(p * 100)))) { Updater.Restart(true); return; }
                }
                else if (await Updater.Check() is { } found) { state.Text = Tr("Há a versão {0}", found.Version); look.Content = Tr("Atualizar agora"); }
                else state.Text = Tr("Você já tem a última");
            }
            catch (Exception e) when (Updater.IsExpected(e)) { state.Text = e is InvalidDataException ? e.Message : Tr("Sem conexão para procurar agora"); }
            look.IsEnabled = true;
        });
        var row = new DockPanel { MinHeight = 38, LastChildFill = false };
        DockPanel.SetDock(look, Dock.Right);
        look.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(new Image { Source = Icons.Get("save"), Width = 20, Height = 20, Margin = new(0, 0, 11, 0) });
        row.Children.Add(look);
        row.Children.Add(state);
        _card.Children.Add(row);
        Note(Tr("Procura no GitHub a cada seis horas e troca quando nenhuma janela do MacFiles está aberta."));
        Group();
        Row("folder", Tr("Pasta dos ajustes"), Plain(Tr("Abrir"), () => Browser.Reveal(Settings.Home)));
    }
}
