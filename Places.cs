using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using Microsoft.Win32;

namespace MacFiles;

/// <param name="Icon">Desenho nosso; vazio usa o do Windows.</param>
public sealed record Place(string Name, string Path, string Icon, double Used = -1, string Detail = "")
{
    public System.Windows.Media.ImageSource? Picture { get; init; }
}

/// <summary>O que vai na barra lateral.</summary>
static class Places
{
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out string path);
    static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");

    static Place? Known(string path, string icon) => path != "" && Directory.Exists(path) ? new(Folder.TitleOf(path), path, icon) : null;
    static string Special(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    /// <summary>As pastas da pessoa, sem depender do Explorer: aparecem na hora.</summary>
    public static List<Place> Home() => [.. Top(), .. Gallery()];

    public static List<Place> Top() => [.. new[]
    {
        Known(Special(Environment.SpecialFolder.DesktopDirectory), "desktop"),
        Known(SHGetKnownFolderPath(Downloads, 0, 0, out var d) == 0 ? d : "", "download")
    }.OfType<Place>()];

    public static List<Place> Gallery() => [.. new[]
    {
        Known(Special(Environment.SpecialFolder.MyDocuments), "document"),
        Known(Special(Environment.SpecialFolder.MyPictures), "picture"),
        Known(Special(Environment.SpecialFolder.MyVideos), "film"),
        Known(Special(Environment.SpecialFolder.MyMusic), "music")
    }.OfType<Place>()];

    /// <summary>As pastas fixadas. Uma em disco de rede pode demorar a responder: sempre a parte.</summary>
    public static async Task<List<Place>> Pinned()
    {
        if (Settings.Current.Pins is null)
        {
            // Na primeira vez, comeca com o que ja estava no Acesso rapido do Windows.
            var old = await OnSta(QuickAccess, null);
            if (old is null) return [];
            Settings.Current.Pins ??= old;
            Settings.Current.Save(false);
        }
        var pins = Settings.Current.Pins.ToList();
        return await OnSta<List<Place>>(() => [.. pins.Select(p => new Place(Folder.TitleOf(p), p, p.Length <= 3 ? "drive" : "winfolder"))], []);
    }

    /// <summary>Os ultimos arquivos e pastas abertos, da lista do proprio Windows.</summary>
    public static Task<List<Place>> Recent()
    {
        if (!Settings.Current.Recents) return Task.FromResult<List<Place>>([]);
        // Varias janelas pedem juntas: uma leitura serve a todas.
        if (_recent is { IsCompleted: false } now) return now;
        return _recent = ReadRecent();
    }
    static Task<List<Place>>? _recent;

    static Task<List<Place>> ReadRecent() => OnSta<List<Place>>(() =>
    {
        const int most = 6;
        var list = new List<Place>();
        var from = new DirectoryInfo(Special(Environment.SpecialFolder.Recent));
        foreach (var link in from.GetFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(40))
        {
            var path = ShellApi.TargetOf(link.FullName);
            if (path.Length < 4 || !Path.IsPathRooted(path) || path.StartsWith(@"\\") || list.Any(p => p.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;
            var folder = Directory.Exists(path);
            if (!folder && !File.Exists(path)) continue;
            list.Add(new(Path.GetFileName(path), path, folder ? "winfolder" : "document", Detail: path) { Picture = folder ? null : ShellApi.Image(path, 32, true) });
            if (list.Count == most) break;
        }
        return list;
    }, []);

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern void SHAddToRecentDocs(uint kind, string path);
    public static void Used(string path) => SHAddToRecentDocs(3, path);

    static List<string>? QuickAccess()
    {
        var list = new List<string>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        var home = Home().Select(h => h.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (dynamic i in shell.NameSpace("shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}").Items())
        {
            string path = i.Path;
            if (!(bool)i.IsFolder || !Path.IsPathRooted(path) || home.Contains(path)) continue;
            if (i.ExtendedProperty("System.Home.IsPinned") is true) list.Add(path);
        }
        return list;
    }

    /// <summary>Nuvens que se registram ao lado de "Este Computador": Dropbox, OneDrive e outras.</summary>
    public static List<Place> Clouds()
    {
        var list = new List<Place>();
        using var names = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace");
        foreach (var id in names?.GetSubKeyNames() ?? [])
        {
            using var c = Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\" + id);
            using var bag = c?.OpenSubKey(@"Instance\InitPropertyBag");
            if (bag?.GetValue("TargetFolderPath") is not string path) continue;
            path = Environment.ExpandEnvironmentVariables(path);
            if (Directory.Exists(path) && list.All(p => p.Path != path)) list.Add(new(c!.GetValue(null) as string is { Length: > 0 } n ? n : Path.GetFileName(path), path, "cloud"));
        }
        return list;
    }

    /// <summary>Um disco de rede desligado pode travar por segundos: sempre fora da tela.</summary>
    public static Task<List<Place>> Drives() => Task.Run(() => DriveInfo.GetDrives().AsParallel().AsOrdered().Select(d =>
    {
        try
        {
            if (!d.IsReady) return null;
            var name = $"{(d.VolumeLabel is { Length: > 0 } l ? l : Tr("Disco local"))} ({d.Name[..2]})";
            return new Place(name, d.Name, "drive", 1 - d.TotalFreeSpace / (double)d.TotalSize, Tr("{0} livres de {1}", Folder.SizeText(d.TotalFreeSpace), Folder.SizeText(d.TotalSize)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }).OfType<Place>().ToList());

    public static Task<T> OnSta<T>(Func<T> read, T fallback)
    {
        var done = new TaskCompletionSource<T>();
        var t = new Thread(() =>
        {
            var r = fallback;
            try { r = read(); }
            catch (Exception e) when (e is COMException or InvalidComObjectException or RuntimeBinderException or InvalidCastException or IOException or UnauthorizedAccessException) { }
            done.SetResult(r);
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }
}
