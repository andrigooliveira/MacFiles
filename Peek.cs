using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace MacFiles;

/// <summary>A espiada do Mac: Espaco mostra o arquivo sem abrir programa nenhum.</summary>
sealed class Peek : Window
{
    static readonly HashSet<string> Texts = [".txt", ".md", ".json", ".xml", ".csv", ".log", ".ini", ".cs", ".js", ".mjs", ".ts", ".tsx", ".jsx", ".css", ".html", ".py", ".rs", ".go", ".java", ".c", ".cpp", ".h", ".yml", ".yaml", ".toml", ".ps1", ".bat", ".sh", ".sql", ".srt", ".xaml", ".csproj"];
    static readonly HashSet<string> Movies = [".mp4", ".mov", ".m4v", ".wmv", ".avi", ".mkv", ".webm", ".mp3", ".wav", ".m4a", ".flac"];
    readonly Border _body = new() { Margin = new(14, 0, 14, 14) };
    readonly TextBlock _name = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, _detail = new() { FontSize = 12, Margin = new(10, 1, 0, 0) };
    int _turn;

    public Peek(Window owner)
    {
        (Owner, WindowStyle, AllowsTransparency, ShowInTaskbar, ShowActivated) = (owner, WindowStyle.None, true, false, false);
        (Background, ResizeMode, FontFamily, FontSize) = (Brushes.Transparent, ResizeMode.NoResize, new("Segoe UI Variable Text"), 13);
        SetResourceReference(ForegroundProperty, "Fg");
        _detail.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        var bar = new DockPanel { Margin = new(18, 13, 18, 11), Children = { _name, _detail } };
        var dock = new DockPanel { Children = { bar, _body } };
        DockPanel.SetDock(bar, Dock.Top);
        var back = new Border { CornerRadius = new(16), Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.45 } };
        back.SetResourceReference(Border.BackgroundProperty, "FlyoutBrush");
        var frame = new Border { CornerRadius = new(16), BorderThickness = new(1), Child = dock };
        frame.SetResourceReference(Border.BorderBrushProperty, "PanelRim");
        Content = new Grid { Margin = new(40), Children = { back, frame } };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
    }

    public async void Show(Entry e)
    {
        var turn = ++_turn;
        _name.Text = e.Name;
        Lang.Named(_name, e.Name);
        _detail.Text = e.IsFolder ? e.Kind : $"{e.Kind} · {Folder.SizeText(e.Size)}";
        double w = Math.Min(980, Owner.ActualWidth * 0.86), h = Math.Min(760, Owner.ActualHeight * 0.9);
        FrameworkElement body;
        double bw = w, bh = h;
        if (!e.InCloud && Movies.Contains(e.Extension))
            body = new MediaElement { Source = new(e.Path), LoadedBehavior = MediaState.Play, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform };
        else if (!e.InCloud && Texts.Contains(e.Extension))
        {
            var text = await Task.Run(() => { try { using var r = new StreamReader(e.Path); var b = new char[60000]; return new string(b, 0, r.ReadBlock(b)); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return x.Message; } });
            if (turn != _turn) return;
            var box = new TextBox { Text = text, IsReadOnly = true, BorderThickness = new(0), Background = Brushes.Transparent, FontFamily = new("Cascadia Mono, Consolas"), FontSize = 12.5, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, Focusable = false };
            box.SetResourceReference(ForegroundProperty, "Fg");
            body = box;
        }
        else
        {
            var image = await Places.OnSta(() => ShellApi.Image(e.Path, 1024, e.IsFolder, e.InCloud) ?? ShellApi.Image(e.Path, 256, true), null);
            if (turn != _turn) return;
            if (image is null) return;
            double k = Math.Min(1, Math.Min((w - 30) / image.PixelWidth, (h - 70) / image.PixelHeight));
            (bw, bh) = (Math.Max(380, image.PixelWidth * k + 30), Math.Max(240, image.PixelHeight * k + 66));
            body = new Image { Source = image, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            RenderOptions.SetBitmapScalingMode(body, BitmapScalingMode.HighQuality);
        }
        _body.Child = body;
        (Width, Height) = (bw + 80, bh + 80);
        var at = Owner.WindowState == WindowState.Maximized ? new Point(SystemParameters.WorkArea.X, SystemParameters.WorkArea.Y) : new Point(Owner.Left, Owner.Top);
        (Left, Top) = (at.X + (Owner.ActualWidth - Width) / 2, at.Y + (Owner.ActualHeight - Height) / 2);
        if (!IsVisible) Show();
    }
}
