using System.IO.Enumeration;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MacFiles;

enum Pick { Open, Save, Folder }

/// <summary>A parte de escolher da janela: nome, tipo e os botoes, no lugar do rodape.</summary>
sealed class Picker
{
    public Pick Kind { get; init; }
    public bool Many { get; set; }
    public string Name { get; init; } = "";
    public string Ok { get; init; } = "";
    /// <summary>Texto e padroes, como "*.png". Sem padroes, serve tudo.</summary>
    public List<(string Label, string[] Patterns)> Filters { get; init; } = [];
    public int Index { get; set; }
    public Action<List<string>>? Done { get; init; }
    public Action<int>? Filtered { get; init; }
    public Action? Original { get; init; }

    Browser _window = null!;
    readonly TextBox _name = new() { BorderThickness = new(0), Background = System.Windows.Media.Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12.5 };
    List<Entry> _chosen = [];

    public bool Accepts(Entry e)
    {
        if (Kind == Pick.Folder) return false;
        if (Index < 0 || Index >= Filters.Count || Filters[Index].Patterns is not { Length: > 0 } all) return true;
        foreach (var p in all) if (p is "*" or "*.*" || FileSystemName.MatchesSimpleExpression(p, e.Name)) return true;
        return false;
    }

    public UIElement Build(Browser window)
    {
        _window = window;
        var dock = new DockPanel { Margin = new(14, 10, 14, 12), Height = 32 };
        void Put(FrameworkElement e, Dock d, Thickness m) { e.Margin = m; DockPanel.SetDock(e, d); dock.Children.Add(e); }
        Button Capsule(string text, Action act)
        {
            var b = new Button { Content = text, Height = 30, Focusable = false };
            b.SetResourceReference(FrameworkElement.StyleProperty, "BarButton");
            b.SetResourceReference(Control.BackgroundProperty, "CircleBrush");
            b.Click += (_, _) => act();
            return b;
        }
        var ok = Capsule(Ok != "" ? Ok : Kind == Pick.Save ? Tr("Salvar") : Kind == Pick.Folder ? Tr("Selecionar pasta") : Tr("Abrir"), Accept);
        ok.SetResourceReference(Control.BackgroundProperty, "Accent");
        ok.Foreground = System.Windows.Media.Brushes.White;
        Put(ok, Dock.Right, new(8, 0, 0, 0));
        Put(Capsule(Tr("Cancelar"), window.Close), Dock.Right, new(8, 0, 0, 0));
        if (Filters.Count > 0)
        {
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170, FontSize = 12.5 };
            void Say() { var t = Filters[Index].Label; var cut = t.IndexOf(" ("); label.Text = cut > 0 ? t[..cut] : t; label.ToolTip = t; }
            Index = Math.Clamp(Index, 0, Filters.Count - 1);
            Say();
            var types = Capsule("", () => { });
            types.Content = label;
            types.Click += (_, _) =>
            {
                var m = new ContextMenu { PlacementTarget = types, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
                for (var i = 0; i < Filters.Count; i++)
                {
                    var at = i;
                    var item = new MenuItem { Header = new TextBlock { Text = Filters[i].Label, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis } };
                    item.Click += (_, _) => { Index = at; Say(); Filtered?.Invoke(at); window.Current.Filter = Accepts; };
                    m.Items.Add(item);
                }
                m.IsOpen = true;
            };
            Put(types, Dock.Right, new(8, 0, 0, 0));
        }
        if (Original is not null)
        {
            var back = new Button { Content = new TextBlock { Text = "\uE8A7", FontFamily = new("Segoe Fluent Icons") }, ToolTip = Tr("Usar a janela do Windows desta vez"), Focusable = false };
            back.SetResourceReference(FrameworkElement.StyleProperty, "ToolButton");
            back.Click += (_, _) => Original();
            Put(back, Dock.Left, new(0, 0, 8, 0));
        }
        foreach (var p in new[] { Control.ForegroundProperty, System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty }) _name.SetResourceReference(p, "Fg");
        _name.Text = Name;
        Lang.Follow(_name);
        var pill = new Border { CornerRadius = new(9), Padding = new(9, 0, 9, 0), Child = _name };
        pill.SetResourceReference(Border.BackgroundProperty, "Field");
        dock.Children.Add(pill);
        _name.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Typed(); e.Handled = true; }
            if (e.Key == Key.Escape) { window.Close(); e.Handled = true; }
        };
        if (Kind == Pick.Save) window.ContentRendered += (_, _) => { _name.Focus(); _name.Select(0, Path.GetFileNameWithoutExtension(_name.Text).Length); };
        return dock;
    }

    public void Chose(List<Entry> items)
    {
        _chosen = items;
        var names = items.Where(e => e.IsFolder == (Kind == Pick.Folder)).Select(e => e.Name).ToList();
        if (names.Count == 0) { if (Kind != Pick.Save) _name.Text = ""; return; }
        _name.Text = names.Count == 1 ? names[0] : string.Join(" ", names.Select(n => $"\"{n}\""));
    }

    void Typed()
    {
        var text = Environment.ExpandEnvironmentVariables(_name.Text.Trim());
        var full = Path.Combine(_window.Current.Path == Folder.Computer ? "" : _window.Current.Path, text.Trim('"'));
        if (text != "" && Kind != Pick.Folder && Directory.Exists(full)) { _window.Go(full); _name.Text = Kind == Pick.Save ? Name : ""; return; }
        Accept();
    }

    public void Accept()
    {
        var here = _window.Current.Path;
        List<string> paths;
        if (Kind == Pick.Folder)
        {
            var folder = _chosen.FirstOrDefault(e => e.IsFolder)?.Path ?? (_name.Text.Trim() != "" ? Path.Combine(here, _name.Text.Trim()) : here);
            if (!Directory.Exists(folder)) { System.Media.SystemSounds.Beep.Play(); return; }
            paths = [folder];
        }
        else if (Kind == Pick.Save)
        {
            if (_chosen is [{ IsFolder: true } into] && _window.Current.View.IsKeyboardFocusWithin) { _window.Go(into.Path); return; }
            var name = _name.Text.Trim().Trim('"');
            if (name == "" || (here == Folder.Computer && !Path.IsPathRooted(name))) { System.Media.SystemSounds.Beep.Play(); return; }
            paths = [Path.Combine(here, name)];
        }
        else
        {
            paths = [.. _chosen.Where(e => !e.IsFolder).Select(e => e.Path)];
            if (paths.Count == 0 && _chosen is [{ IsFolder: true } into]) { _window.Go(into.Path); return; }
            var typed = _name.Text.Trim().Trim('"');
            if (paths.Count == 0 && typed != "") paths = [Path.IsPathRooted(typed) || typed.Contains("://") ? typed : Path.Combine(here, typed)];
            if (paths.Count == 0) { System.Media.SystemSounds.Beep.Play(); return; }
        }
        Done?.Invoke(paths);
    }
}
