using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacFiles;

/// <summary>Icones e miniaturas, carregados fora da tela. O pedido mais novo sai primeiro: e o que a pessoa esta vendo.</summary>
static class Pictures
{
    const int Most = 1800;
    /// <summary>Pelo tamanho, e nao so pela quantidade: 1800 fotos grandes passariam de um gigabyte.</summary>
    const long MostBytes = 72 << 20;
    static long _bytes;
    static long Weight(ImageSource? i) => i is BitmapSource b ? (long)b.PixelWidth * b.PixelHeight * 4 : 0;
    static readonly HashSet<string> OwnIcon = [".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".scr", ".msi", ".appref-ms", ".library-ms"];
    static readonly HashSet<string> Seen = [".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".heif", ".avif", ".jxl", ".svg", ".psd", ".ai", ".eps", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng",
        ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v", ".pdf", ".docx", ".xlsx", ".pptx", ".mp3", ".flac", ".m4a", ".blend", ".stl", ".3mf", ".fig", ".sketch", ".html"];

    sealed record Job(string Key, string Path, int Size, bool Icon, bool Cached);
    static readonly Dictionary<string, LinkedListNode<(string Key, ImageSource? Image)>> Cache = [];
    static readonly LinkedList<(string Key, ImageSource? Image)> Order = [];
    static readonly HashSet<string> Asked = [];
    static readonly LinkedList<Job> Waiting = [];
    static readonly object Gate = new();
    static bool _started, _told;

    /// <summary>Chegou alguma imagem: hora de redesenhar.</summary>
    public static event Action? Arrived;
    public static int Pending { get { lock (Gate) return Asked.Count; } }

    /// <summary>A melhor imagem que ja existe; pede a certa se faltar.</summary>
    public static (ImageSource? Image, bool Photo) Get(Entry e, double size, double scale)
    {
        if (e.IsDrive) return (Icons.Get("drive"), false);
        if (e.IsFolder && !e.Customized) return (Icons.Get("winfolder"), false);
        // Poucos tamanhos: mudar o zoom nao refaz tudo a cada passo.
        var need = size * scale;
        var px = need <= 20 ? 20 : need <= 32 ? 32 : need <= 48 ? 48 : need <= 96 ? 96 : need <= 160 ? 160 : need <= 256 ? 256 : 512;
        var ext = e.Extension;
        if (e.InZip) return e.IsFolder ? (Icons.Get("winfolder"), false) : (Find("e|" + (OwnIcon.Contains(ext) ? "zip" : "") + ext + "|" + px, Zips.Sample(ext), px, true, false), false);
        var icon = e.IsFolder || OwnIcon.Contains(ext) ? Find("i|" + e.Path + "|" + px, e.Path, px, true, false) : Find("e|" + ext + "|" + px, e.Path, px, true, false);
        if (!e.IsFolder && size >= 28 && Seen.Contains(ext) && Find($"t|{e.Path}|{e.Modified.Ticks}|{px}", e.Path, px, false, e.InCloud) is { } photo) return (photo, true);
        return (icon ?? (e.IsFolder ? Icons.Get("winfolder") : null), false);
    }

    static ImageSource? Find(string key, string path, int px, bool icon, bool cached)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var hit)) { Order.Remove(hit); Order.AddLast(hit); return hit.Value.Image; }
            if (!Asked.Add(key)) return null;
            Waiting.AddLast(new Job(key, path, px, icon, cached));
            if (!_started) Start();
            Monitor.Pulse(Gate);
            return null;
        }
    }

    static void Start()
    {
        _started = true;
        for (var i = 0; i < Math.Clamp(Environment.ProcessorCount / 2, 2, 6); i++)
        {
            var t = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Miniaturas" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }

    static void Work()
    {
        while (true)
        {
            Job job;
            lock (Gate)
            {
                while (Waiting.Count == 0) Monitor.Wait(Gate);
                job = Waiting.Last!.Value;
                Waiting.RemoveLast();
            }
            ImageSource? image = null;
            try { image = ShellApi.Image(job.Path, job.Size, job.Icon, job.Cached); }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException or OutOfMemoryException) { }
            lock (Gate)
            {
                Asked.Remove(job.Key);
                Cache[job.Key] = Order.AddLast((job.Key, image));
                _bytes += Weight(image);
                while (Order.Count > Most || (_bytes > MostBytes && Order.Count > 1)) { var old = Order.First!.Value; _bytes -= Weight(old.Image); Cache.Remove(old.Key); Order.RemoveFirst(); }
                if (_told) continue;
                _told = true;
            }
            Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { lock (Gate) _told = false; Arrived?.Invoke(); });
        }
    }

    /// <summary>Mudou de pasta: o que ainda nao comecou nao interessa mais.</summary>
    public static void Forget()
    {
        lock (Gate) { foreach (var j in Waiting) Asked.Remove(j.Key); Waiting.Clear(); }
    }

    internal static (int Count, long Bytes) HeldForTrial() { lock (Gate) return (Order.Count, Order.Sum(x => x.Image is BitmapSource b ? (long)b.PixelWidth * b.PixelHeight * 4 : 0)); }

    /// <summary>Sem janela aberta, devolve a memoria.</summary>
    public static void Drop() { lock (Gate) { Cache.Clear(); Order.Clear(); _bytes = 0; } }
}
