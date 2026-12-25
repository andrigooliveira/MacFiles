using System.Runtime.InteropServices;
using System.Text;

namespace MacFiles;

[StructLayout(LayoutKind.Sequential)]
public struct RECT { public int Left, Top, Right, Bottom; public readonly int Width => Right - Left; public readonly int Height => Bottom - Top; }

static class Native
{
    public delegate bool Each(nint h, nint l);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    [DllImport("user32")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, StringBuilder l, uint f, uint t, out nint r);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, string l, uint f, uint t, out nint r);
    [DllImport("user32")] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint f, uint t, out nint r);
    [DllImport("user32")] public static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] static extern bool EnumChildWindows(nint h, Each f, nint l);
    [DllImport("user32")] static extern bool EnumWindows(Each f, nint l);
    [DllImport("user32")] public static extern int GetDlgCtrlID(nint h);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] public static extern bool IsWindow(nint h);
    [DllImport("user32")] public static extern nint GetAncestor(nint h, uint f);
    [DllImport("user32")] public static extern nint GetParent(nint h);
    [DllImport("user32")] public static extern nint GetWindow(nint h, uint what);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] static extern bool BringWindowToTop(nint h);
    [DllImport("user32")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint h, int i, nint v);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern bool GetLayeredWindowAttributes(nint h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32")] public static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32")] static extern nint MonitorFromRect(ref RECT r, uint flags);
    [DllImport("user32")] static extern bool GetMonitorInfoW(nint m, ref MONITORINFO i);
    [DllImport("shcore")] static extern int GetDpiForMonitor(nint m, int kind, out uint x, out uint y);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint h, int what, ref int value, int size);

    [DllImport("user32")] public static extern nint GetDlgItem(nint h, int id);

    /// <summary>A janela tem uma pergunta aberta por cima.</summary>
    public static bool Popup(nint owner) => TopWindows().Any(h => IsWindowVisible(h) && GetWindow(h, 4) == owner);

    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h, int what, out int value, int size);
    /// <summary>A mostra de verdade, e nao so pronta e coberta pelo Windows.</summary>
    public static bool OnScreen(nint h) => IsWindowVisible(h) && !(DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0);

    public static POINT Cursor() { GetCursorPos(out var p); return p; }
    public static void Dwm(nint h, int what, int value) => DwmSetWindowAttribute(h, what, ref value, 4);
    public static string ClassOf(nint h) { var s = new StringBuilder(96); GetClassNameW(h, s, 96); return s.ToString(); }

    // Com limite de tempo: o outro programa pode estar travado.
    public static nint Send(nint h, uint m, nint w = 0, nint l = 0) { SendMessageTimeoutW(h, m, w, l, 2, 400, out var r); return r; }
    public static string TextOf(nint h) { var s = new StringBuilder(4096); SendMessageTimeoutW(h, 0xD, 4096, s, 2, 400, out _); return s.ToString(); }
    public static bool SetText(nint h, string text) => SendMessageTimeoutW(h, 0xC, 0, text, 2, 1500, out _) != 0;
    public static string ComboText(nint h, int i)
    {
        var n = (int)Send(h, 0x149, i);
        if (n is <= 0 or > 8000) return "";
        var s = new StringBuilder(n + 2);
        SendMessageTimeoutW(h, 0x148, i, s, 2, 400, out _);
        return s.ToString();
    }

    public static List<nint> Children(nint h) { var l = new List<nint>(); EnumChildWindows(h, (c, _) => { l.Add(c); return true; }, 0); return l; }
    public static List<nint> TopWindows() { var l = new List<nint>(); EnumWindows((c, _) => { l.Add(c); return true; }, 0); return l; }

    /// <summary>Deixa a janela de outro programa transparente, ou a traz de volta. false: o Windows nao deixou (programa de administrador).</summary>
    public static bool Fade(nint h, bool hide)
    {
        const int ex = -20, layered = 0x80000;
        var style = GetWindowLongPtrW(h, ex);
        if (hide) { SetWindowLongPtrW(h, ex, style | layered); return SetLayeredWindowAttributes(h, 0, 0, 2); }
        SetLayeredWindowAttributes(h, 0, 255, 2);
        SetWindowLongPtrW(h, ex, style & ~(nint)layered);
        return true;
    }
    public static bool IsFaded(nint h) => (GetWindowLongPtrW(h, -20) & 0x80000) != 0 && GetLayeredWindowAttributes(h, out _, out var a, out var f) && (f & 2) != 0 && a == 0;

    /// <summary>Traz a janela para a frente mesmo com outro programa ativo.</summary>
    public static void Front(nint h)
    {
        var active = GetForegroundWindow();
        if (active == h) return;
        uint other = GetWindowThreadProcessId(active, out _), own = GetCurrentThreadId();
        var joined = other != 0 && other != own && AttachThreadInput(own, other, true);
        BringWindowToTop(h);
        SetForegroundWindow(h);
        if (joined) AttachThreadInput(own, other, false);
        if (GetForegroundWindow() == h) return;
        // O Windows so deixa passar a frente quem recebeu a ultima entrada: um movimento de mouse de zero pixel resolve.
        mouse_event(1, 0, 0, 0, 0);
        SetForegroundWindow(h);
    }
    [DllImport("user32")] static extern void mouse_event(uint flags, int x, int y, uint data, nuint extra);

    /// <summary>Insiste por um instante: a janela que trocamos ainda pode se ativar logo depois da nossa.</summary>
    public static async void Lead(nint h)
    {
        for (var i = 0; i < 8 && IsWindowVisible(h); i++) { Front(h); await Task.Delay(40); }
    }

    public static (RECT Work, double Scale) MonitorOf(RECT r)
    {
        var m = MonitorFromRect(ref r, 2);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfoW(m, ref info);
        GetDpiForMonitor(m, 0, out var dpi, out _);
        return (info.Work, Math.Max(dpi, 96) / 96.0);
    }
}
