using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MacFiles;

/// <summary>As animacoes. Respeita a escolha nos Ajustes e a do proprio Windows.</summary>
static class Motion
{
    public static bool On => Settings.Current.Animate && SystemParameters.ClientAreaAnimation;
    public static double Ease(double t) { t = 1 - Math.Clamp(t, 0, 1); return 1 - t * t * t; }

    /// <summary>Leva o elemento, na vertical, de onde ele aparece ate a posicao pedida.</summary>
    public static void Slide(UIElement e, double to, double? from = null, int ms = 190)
    {
        if (e.RenderTransform is not TranslateTransform { IsFrozen: false } t) e.RenderTransform = t = new();
        if (!On) { t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = to; return; }
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from ?? t.Y, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    public static void Appear(UIElement e) { if (On) e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))); }
}

/// <summary>A pilha de miniaturas que segue o mouse enquanto se arrasta. Nao recebe cliques: quem esta embaixo e que recebe o que foi solto.</summary>
sealed class DragStack : Window
{
    [DllImport("user32")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int t, uint flags);
    [DllImport("user32")] static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint h, int i, nint v);

    const double Icon = 56;
    readonly Point _home;
    readonly Grid _all = new() { RenderTransformOrigin = new(0.3, 0.3), RenderTransform = new ScaleTransform(1, 1) };
    nint _handle;
    Point _at, _left;
    long _leaving;

    /// <param name="home">De onde os itens sairam, em pontos da tela: para la eles voltam se nada for solto.</param>
    public DragStack(IReadOnlyList<Entry> items, Point home, double scale)
    {
        _home = home;
        (WindowStyle, AllowsTransparency, Background, Topmost, ShowInTaskbar, ShowActivated, Focusable, IsHitTestVisible, SizeToContent, ResizeMode) =
            (WindowStyle.None, true, null, true, false, false, false, false, SizeToContent.WidthAndHeight, ResizeMode.NoResize);
        WindowStartupLocation = WindowStartupLocation.Manual;
        var pile = new Grid { Margin = new(8), Opacity = 0.92 };
        for (var i = Math.Min(3, items.Count) - 1; i >= 0; i--)
            pile.Children.Add(new Image { Source = Pictures.Get(items[i], Icon, scale).Image ?? Icons.Get("document"), Width = Icon, Height = Icon, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(i * 7, i * 7, 0, 0) });
        _all.Children.Add(pile);
        if (items.Count > 1)
        {
            var count = new Border { CornerRadius = new(10), MinWidth = 20, Height = 20, Padding = new(6, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = items.Count.ToString("N0", Culture), Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            count.SetResourceReference(Border.BackgroundProperty, "Accent");
            _all.Children.Add(count);
        }
        Content = _all;
        var c = Native.Cursor();
        _at = new(c.X, c.Y);
        (Left, Top) = (-9000, -9000);
        SourceInitialized += (_, _) =>
        {
            const int ex = -20, transparent = 0x20, tool = 0x80, layered = 0x80000, noActivate = 0x8000000;
            _handle = new WindowInteropHelper(this).Handle;
            SetWindowLongPtrW(_handle, ex, GetWindowLongPtrW(_handle, ex) | transparent | tool | layered | noActivate);
        };
        CompositionTarget.Rendering += Follow;
        Closed += (_, _) => CompositionTarget.Rendering -= Follow;
    }

    void Follow(object? s, EventArgs e)
    {
        if (_handle == 0) return;
        if (_leaving == 0) { var c = Native.Cursor(); _at = new(c.X + 6, c.Y + 6); }
        else
        {
            var k = Motion.Ease(Stopwatch.GetElapsedTime(_leaving).TotalSeconds / 0.24);
            _at = _left + (_home - _left) * k;
            Opacity = 1 - k * k;
            if (k >= 1) { Close(); return; }
        }
        SetWindowPos(_handle, 0, (int)_at.X, (int)_at.Y, 0, 0, 0x1 | 0x4 | 0x10);
    }

    /// <summary>Soltou: some ali mesmo. Desistiu: volta para o lugar.</summary>
    public void End(bool dropped)
    {
        if (!Motion.On) { Close(); return; }
        if (!dropped) { (_left, _leaving) = (_at, Stopwatch.GetTimestamp()); return; }
        var time = TimeSpan.FromMilliseconds(170);
        var small = new DoubleAnimation(0.25, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        small.Completed += (_, _) => Close();
        _all.BeginAnimation(OpacityProperty, new DoubleAnimation(0, time));
        ((ScaleTransform)_all.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, small);
        ((ScaleTransform)_all.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, small);
    }
}
