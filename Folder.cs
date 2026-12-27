using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Enumeration;
using System.Windows.Media;

namespace MacFiles;

/// <summary>Um arquivo, pasta ou disco na lista. Guarda so o que o Windows ja devolve ao listar: nada abre o arquivo.</summary>
public sealed class Entry
{
    const FileAttributes Remote = FileAttributes.Offline | (FileAttributes)0x400000 | (FileAttributes)0x40000;

    public required string Name;
    public required string Path;
    public bool IsFolder;
    public long Size;
    /// <summary>Em um disco, o espaco livre.</summary>
    public long Free;
    public DateTime Modified;
    public FileAttributes Attributes;
    /// <summary>Em uma busca, a pasta onde o arquivo esta.</summary>
    public string? Where;
    /// <summary>Esta dentro de um zip: nao existe como arquivo.</summary>
    public bool InZip;
    public bool Selected;
    public SortKey? Key;
    /// <summary>O grupo em que aparece, quando a pasta esta agrupada.</summary>
    public (int Rank, string Title) Group = (0, "");
    /// <summary>O nome ja medido, e para qual lista: tema, largura ou zoom diferentes pedem outro.</summary>
    public FormattedText? Label;
    public object? LabelOf;

    /// <summary>Cada aba tem os seus, para a selecao de uma nao aparecer na outra.</summary>
    public Entry Copy() { var e = (Entry)MemberwiseClone(); e.Selected = false; e.Label = null; return e; }

    /// <summary>Atalhos aparecem sem o final, como no Explorer.</summary>
    public string Shown => !IsFolder && Extension is ".lnk" or ".url" ? System.IO.Path.GetFileNameWithoutExtension(Name) : Name;

    public string Extension => IsFolder ? "" : System.IO.Path.GetExtension(Name).ToLowerInvariant();
    /// <summary>So existe na nuvem: ler o conteudo faria baixar.</summary>
    public bool InCloud => (Attributes & Remote) != 0;
    public bool Hidden => (Attributes & FileAttributes.Hidden) != 0;
    public bool IsDrive => Path.Length <= 3 && Path.EndsWith(":\\");
    /// <summary>Pasta com icone proprio, como Downloads ou Dropbox.</summary>
    public bool Customized => IsFolder && (Attributes & (FileAttributes.ReadOnly | FileAttributes.System)) != 0;

    string? _kind;
    public string Kind => _kind ??= IsDrive ? Tr("Disco") : IsFolder ? Tr("Pasta") : Kinds.Of(Extension);
}

static class Kinds
{
    static readonly ConcurrentDictionary<string, string> Known = new();
    public static string Of(string ext) => Known.GetOrAdd(ext, e => ShellApi.KindOf(e));
}

/// <summary>Le e ordena pastas.</summary>
public static class Folder
{
    /// <summary>O lugar que mostra os discos.</summary>
    public const string Computer = "computador:";
    static readonly CompareInfo Words = CultureInfo.CurrentCulture.CompareInfo;

    public static string TitleOf(string path)
    {
        if (path == Computer) return Tr("Este computador");
        var name = Path.GetFileName(path.TrimEnd('\\'));
        return name == "" ? path.TrimEnd('\\') : ShellApi.DisplayName(path) ?? name;
    }

    public static string? Parent(string path) => path == Computer ? null : Path.GetDirectoryName(path.TrimEnd('\\') is { Length: 2 } d ? d + "\\" : path.TrimEnd('\\')) ?? (path.StartsWith(@"\\") ? null : Computer);

    static EnumerationOptions Rules(bool hidden, bool deep) => new()
    {
        AttributesToSkip = hidden ? 0 : FileAttributes.Hidden | FileAttributes.System,
        IgnoreInaccessible = deep, RecurseSubdirectories = deep, BufferSize = 65536, ReturnSpecialDirectories = false
    };

    static Entry Make(ref FileSystemEntry e) => new()
    {
        Name = e.FileName.ToString(), Path = Path.Join(e.Directory, e.FileName), IsFolder = e.IsDirectory,
        Size = e.IsDirectory ? 0 : e.Length, Modified = e.LastWriteTimeUtc.LocalDateTime, Attributes = e.Attributes
    };

    public static Entry[] Read(string path, bool hidden)
    {
        if (path == Computer) return Drives();
        if (Zips.Split(path) is { } z) return Zips.Read(z.File, z.Inner);
        // Oculto com "sistema" (desktop.ini, Thumbs.db) nunca interessa, como no Explorer.
        var list = new FileSystemEnumerable<Entry>(path, Make, Rules(hidden, false))
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => (e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != (FileAttributes.Hidden | FileAttributes.System)
        };
        return [.. list];
    }

    static Entry[] Drives() => [.. DriveInfo.GetDrives().AsParallel().AsOrdered().Select(d =>
    {
        var letter = d.Name.TrimEnd('\\');
        try
        {
            if (!d.IsReady) return null;
            var label = d.VolumeLabel is { Length: > 0 } l ? l : d.DriveType == DriveType.Removable ? Tr("Disco removível") : Tr("Disco local");
            return new Entry { Name = $"{label} ({letter})", Path = d.Name, IsFolder = true, Size = d.TotalSize, Free = d.TotalFreeSpace };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }).OfType<Entry>()];

    /// <summary>Procura pelo nome em toda a arvore e entrega aos poucos.</summary>
    public static void Search(string root, string text, bool hidden, Action<List<Entry>> found, CancellationToken stop)
    {
        const int most = 5000;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var roots = root == Computer ? Drives().Select(d => d.Path) : [root];
        var batch = new List<Entry>();
        var total = 0;
        var last = Environment.TickCount64;
        if (Zips.Split(root) is { } z)
        {
            foreach (var e in Zips.Search(z.File, z.Inner, words).Take(most)) { stop.ThrowIfCancellationRequested(); e.Where = Path.GetDirectoryName(e.Path); batch.Add(e); }
            found(batch);
            return;
        }
        foreach (var from in roots)
        {
            var all = new FileSystemEnumerable<Entry>(from, Make, Rules(hidden, true))
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) =>
                {
                    stop.ThrowIfCancellationRequested();
                    foreach (var w in words) if (!e.FileName.Contains(w, StringComparison.CurrentCultureIgnoreCase)) return false;
                    return true;
                },
                ShouldRecursePredicate = Deeper
            };
            foreach (var e in all)
            {
                e.Where = Path.GetDirectoryName(e.Path);
                batch.Add(e);
                if (Environment.TickCount64 - last > 90) { found(batch); batch = []; last = Environment.TickCount64; }
                if (++total >= most) break;
            }
            if (total >= most) break;
        }
        found(batch);
    }

    /// <summary>Pastas primeiro; nomes na ordem natural, com "foto 2" antes de "foto 10".</summary>
    public static void Sort(Entry[] items, SortBy by, bool down, GroupBy group = GroupBy.None)
    {
        Assign(items, group);
        const CompareOptions natural = CompareOptions.IgnoreCase | CompareOptions.NumericOrdering;
        // A chave pronta deixa cada comparacao ser so de bytes.
        if (items.Length > 1500) Parallel.ForEach(Partitioner.Create(0, items.Length), r => { for (var i = r.Item1; i < r.Item2; i++) items[i].Key ??= Words.GetSortKey(items[i].Name, natural); });
        else foreach (var e in items) e.Key ??= Words.GetSortKey(e.IsDrive ? e.Path : e.Name, natural); // discos vao pela letra
        var sign = down ? -1 : 1;
        Array.Sort(items, (a, b) =>
        {
            if (a.Group.Rank != b.Group.Rank) return a.Group.Rank.CompareTo(b.Group.Rank);
            if (!ReferenceEquals(a.Group.Title, b.Group.Title) && string.Compare(a.Group.Title, b.Group.Title, StringComparison.CurrentCulture) is not 0 and var g) return g;
            if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
            var c = by switch
            {
                SortBy.Date when a.IsDrive && b.IsDrive => Used(a).CompareTo(Used(b)),
                SortBy.Kind when a.IsDrive && b.IsDrive => a.Free.CompareTo(b.Free),
                SortBy.Date => a.Modified.CompareTo(b.Modified),
                SortBy.Size => a.Size.CompareTo(b.Size),
                SortBy.Kind => string.Compare(a.Extension, b.Extension, StringComparison.Ordinal),
                _ => 0
            };
            return c != 0 ? c * sign : SortKey.Compare(a.Key!, b.Key!) * (by == SortBy.Name ? sign : 1);
        });
    }

    /// <summary>De 0 a 1, quanto do disco esta cheio.</summary>
    public static double Used(Entry drive) => drive.Size <= 0 ? 0 : Math.Clamp(1 - drive.Free / (double)drive.Size, 0, 1);

    static void Assign(Entry[] items, GroupBy group)
    {
        if (group == GroupBy.None) { foreach (var e in items) e.Group = (0, ""); return; }
        var folders = (-1, Tr("Pastas"));
        if (group == GroupBy.Date)
        {
            var today = DateTime.Today;
            var week = today.AddDays(-(((int)today.DayOfWeek - (int)Culture.DateTimeFormat.FirstDayOfWeek + 7) % 7));
            var month = new DateTime(today.Year, today.Month, 1);
            (DateTime From, string Title)[] spans = [(today.AddDays(1), Tr("No futuro")), (today, Tr("Hoje")), (today.AddDays(-1), Tr("Ontem")), (week, Tr("Nesta semana")), (week.AddDays(-7), Tr("Semana passada")),
                (month, Tr("Neste mês")), (month.AddMonths(-1), Tr("Mês passado")), (new(today.Year, 1, 1), Tr("Neste ano")), (DateTime.MinValue, Tr("Há mais tempo"))];
            foreach (var e in items) { var i = Array.FindIndex(spans, s => e.Modified >= s.From); e.Group = (i, spans[i].Title); }
            return;
        }
        if (group == GroupBy.Size)
        {
            (long From, string Title)[] spans = [(1L << 30, Tr("Enormes, de 1 GB ou mais")), (128L << 20, Tr("Muito grandes, de 128 MB a 1 GB")), (16L << 20, Tr("Grandes, de 16 a 128 MB")), (1L << 20, Tr("Médios, de 1 a 16 MB")), (16L << 10, Tr("Pequenos, de 16 KB a 1 MB")), (1, Tr("Minúsculos, até 16 KB")), (0, Tr("Vazios"))];
            foreach (var e in items) { if (e.IsFolder) { e.Group = folders; continue; } var i = Array.FindIndex(spans, s => e.Size >= s.From); e.Group = (i, spans[i].Title); }
            return;
        }
        foreach (var e in items) e.Group = group == GroupBy.Kind ? e.IsFolder ? folders : (0, e.Kind) : Letter(e.Name);
    }

    static (int, string) Letter(string name)
    {
        var c = name.Normalize(System.Text.NormalizationForm.FormD)[0];
        return char.IsDigit(c) ? (0, "0 – 9") : char.IsLetter(c) ? (1, char.ToUpper(c, Culture).ToString()) : (-1, "#");
    }

    /// <summary>"164 GB livres de 476 GB".</summary>
    public static string FreeText(long free, long size) => Tr("{0} livres de {1}", SizeText(free), SizeText(size));

    /// <summary>Soma os arquivos e tudo o que ha dentro das pastas, e vai contando quanto ja somou.</summary>
    public static long Weigh(Entry[] items, Action<long> soFar, CancellationToken stop)
    {
        var total = 0L;
        var last = Environment.TickCount64;
        // Em uma busca, uma pasta e um arquivo de dentro dela podem estar escolhidos juntos.
        var folders = items.Where(e => e.IsFolder).Select(e => e.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Inside(Entry e) { for (var up = Path.GetDirectoryName(e.Path); up is not null; up = Path.GetDirectoryName(up)) if (folders.Contains(up)) return true; return false; }
        void Add(long bytes)
        {
            stop.ThrowIfCancellationRequested();
            total += bytes;
            if (Environment.TickCount64 - last > 250) { soFar(total); last = Environment.TickCount64; }
        }
        foreach (var e in items)
        {
            if (Inside(e)) continue;
            if (!e.IsFolder) { Add(e.Size); continue; }
            try
            {
                if (Zips.Split(e.Path) is { } z) { foreach (var i in Zips.Search(z.File, z.Inner, [])) Add(i.Size); continue; }
                foreach (var bytes in new FileSystemEnumerable<long>(e.Path, (ref FileSystemEntry f) => f.IsDirectory ? 0 : f.Length, Rules(true, true)) { ShouldRecursePredicate = Deeper }) Add(bytes);
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException) { } // sumiu ou nao abre: fica de fora
        }
        return total;
    }

    /// <summary>Atalhos de pasta podem dar voltas sem fim.</summary>
    static bool Deeper(ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0 || (e.Attributes & (FileAttributes)0x400000) != 0;

    public static string SizeText(long bytes)
    {
        var units = Tr("bytes KB MB GB TB").Split(' ');
        double n = bytes;
        var u = 0;
        while (n >= 1000 && u < 4) { n /= 1024; u++; }
        return n.ToString(u == 0 || n >= 100 ? "0" : n >= 10 ? "0.#" : "0.##", Culture) + " " + units[u];
    }

    public static string DateText(DateTime d) => d.Date == DateTime.Today ? Tr("Hoje, {0}", d.ToString("t", Culture))
        : d.Date == DateTime.Today.AddDays(-1) ? Tr("Ontem, {0}", d.ToString("t", Culture)) : d.ToString("d", Culture) + " " + d.ToString("t", Culture);
}
