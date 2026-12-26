using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace MacFiles;

/// <summary>Uma tarefa demorada com barra e Cancelar. So aparece se passar de meio segundo.</summary>
sealed class Working : Window
{
    readonly CancellationTokenSource _stop = new();
    readonly ProgressBar _bar = new() { Height = 6, Maximum = 1, Margin = new(0, 12, 0, 14) };
    bool _over;

    Working(Window owner, string text)
    {
        (Owner, Title, Width, SizeToContent, ResizeMode, WindowStartupLocation, ShowInTaskbar) = (owner, "MacFiles", 380, SizeToContent.Height, ResizeMode.NoResize, WindowStartupLocation.CenterOwner, false);
        (FontFamily, FontSize) = (new("Segoe UI Variable Text"), 13);
        SetResourceReference(BackgroundProperty, "FlyoutBrush");
        SetResourceReference(ForegroundProperty, "Fg");
        _bar.SetResourceReference(ForegroundProperty, "Accent");
        _bar.SetResourceReference(BackgroundProperty, "TrackBrush");
        _bar.BorderThickness = new(0);
        var no = new Button { Content = Tr("Cancelar"), Height = 30, HorizontalAlignment = HorizontalAlignment.Right, IsCancel = true };
        no.SetResourceReference(StyleProperty, "BarButton");
        no.SetResourceReference(BackgroundProperty, "CircleBrush");
        no.Click += (_, _) => _stop.Cancel();
        Content = new StackPanel { FlowDirection = Lang.Flow, Margin = new(20, 16, 20, 16), Children = { new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis }, _bar, no } };
        Closing += (_, e) => { if (!_over) { e.Cancel = true; _stop.Cancel(); } };
    }

    /// <summary>null: a pessoa desistiu, ou deu errado e ela ja foi avisada.</summary>
    public static async Task<T?> Run<T>(Window owner, string text, Func<IProgress<double>, CancellationToken, T> work) where T : class
    {
        var w = new Working(owner, text);
        var last = 0L;
        var report = new Direct(v => { var now = Environment.TickCount64; if (now - last < 40) return; last = now; w.Dispatcher.BeginInvoke(() => w._bar.Value = v); });
        var task = Task.Run(() => work(report, w._stop.Token));
        try
        {
            await Task.WhenAny(task, Task.Delay(500));
            if (!task.IsCompleted && owner.IsVisible) w.Show();
            return await task;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            w._over = true; w.Close();
            Failed(owner, e);
            return null;
        }
        finally { w._over = true; w.Close(); }
    }

    /// <summary>Nos testes, no lugar da caixa de aviso.</summary>
    internal static Action<string>? Told;
    static void Failed(Window owner, Exception e)
    {
        var text = e is InvalidDataException && !e.Message.Contains("MacFiles") ? Tr("Este zip está danificado ou incompleto.") : e.Message;
        if (Told is { } t) t(text); else MessageBox.Show(owner, text, "MacFiles");
    }

    sealed class Direct(Action<double> act) : IProgress<double> { public void Report(double v) => act(v); }
}
