using System.IO.Pipes;
using System.Text;

namespace MacFiles;

/// <summary>O MacBar, se estiver aberto neste computador. Sem ele, nada disto aparece.</summary>
static class MacBar
{
    static string _pipe = "MacBar.Dock";
    public static void Rehearse() => _pipe = "MacBar.Dock.Teste";

    /// <summary>Aberto, e em uma versao que atende.</summary>
    public static bool Here
    {
        get
        {
            try { return Directory.EnumerateFiles(@"\\.\pipe\", _pipe).Any(); }
            catch (IOException) { return false; }
        }
    }

    public static bool CanPin(Entry e) => e.IsFolder || e.Extension == ".exe";

    public static async void Pin(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
            try
            {
                await using var c = new NamedPipeClientStream(".", _pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await c.ConnectAsync(1500);
                await c.WriteAsync(Encoding.UTF8.GetBytes(path));
            }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return; } // fechou neste instante
    }
}
