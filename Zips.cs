using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Windows;

namespace MacFiles;

/// <summary>
/// Um zip visto como pasta: "C:\fotos.zip\ferias". Le por conta propria, porque o Explorer so faz isso quando o .zip e dele, e nao do WinRAR ou do 7-Zip.
/// So leitura: o que sai e sempre uma copia.
/// </summary>
static class Zips
{
    public const string Format = "MacFiles.Zip";
    const string Ending = ".zip";

    /// <param name="At">A posicao dentro do zip; -1 para uma pasta que so existe no caminho dos arquivos.</param>
    sealed record Item(string Path, bool IsFolder, long Size, DateTime Modified, int At);
    sealed record Listing(DateTime Changed, long Length, Dictionary<string, List<Item>> Folders);
    static readonly ConcurrentDictionary<string, Listing> Known = new(StringComparer.OrdinalIgnoreCase);

    // ---- Caminhos ----

    /// <summary>O arquivo zip e o caminho dentro dele. null: nao e um lugar dentro de um zip.</summary>
    public static (string File, string Inner)? Split(string path)
    {
        for (var i = path.IndexOf(Ending, StringComparison.OrdinalIgnoreCase); i >= 0; i = path.IndexOf(Ending, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + Ending.Length;
            if (end < path.Length && path[end] != '\\') continue;
            if (File.Exists(path[..end])) return (path[..end], path[end..].Trim('\\')); // uma pasta tambem pode se chamar "algo.zip"
        }
        return null;
    }
    public static bool Has(string path) => Split(path) is not null;
    public static bool IsZip(Entry e) => !e.IsFolder && e.Extension == Ending;

    /// <summary>O nome como pode existir no Windows. Nada sai da pasta escolhida: ".." e letras de disco viram nomes comuns.</summary>
    static string Clean(string name)
    {
        var parts = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").Select(p =>
        {
            var c = p.ToCharArray();
            for (var i = 0; i < c.Length; i++) if (c[i] < ' ' || "<>:\"|?*".Contains(c[i])) c[i] = '_';
            var s = new string(c).TrimEnd(' ', '.');
            return s == "" ? "_" : s;
        });
        return string.Join('\\', parts);
    }

    /// <summary>Zips antigos nao dizem em que alfabeto estao os nomes: UTF-8 se servir, e senao o do DOS, que e o que o Windows usava.</summary>
    sealed class NameCode : Encoding
    {
        static readonly UTF8Encoding Strict = new(false, true);
        static readonly Encoding Dos = Old();
        static Encoding Old()
        {
            RegisterProvider(CodePagesEncodingProvider.Instance);
            try { return GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch (Exception e) when (e is ArgumentException or NotSupportedException) { return Latin1; }
        }
        static Encoding For(byte[] b, int i, int n) { try { Strict.GetCharCount(b, i, n); return Strict; } catch (DecoderFallbackException) { return Dos; } }
        public override int GetByteCount(char[] c, int i, int n) => Strict.GetByteCount(c, i, n);
        public override int GetBytes(char[] c, int i, int n, byte[] b, int at) => Strict.GetBytes(c, i, n, b, at);
        public override int GetCharCount(byte[] b, int i, int n) => For(b, i, n).GetCharCount(b, i, n);
        public override int GetChars(byte[] b, int i, int n, char[] c, int at) => For(b, i, n).GetChars(b, i, n, c, at);
        public override int GetMaxByteCount(int n) => Strict.GetMaxByteCount(n);
        public override int GetMaxCharCount(int n) => Math.Max(Strict.GetMaxCharCount(n), Dos.GetMaxCharCount(n));
    }
    static readonly NameCode Names = new();

    static ZipArchive Open(string file) => new(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16), ZipArchiveMode.Read, false, Names);

    // ---- Ler ----

    static Listing Load(string file)
    {
        var info = new FileInfo(file);
        if (Known.TryGetValue(file, out var old) && old.Changed == info.LastWriteTimeUtc && old.Length == info.Length) return old;
        var folders = new Dictionary<string, List<Item>>(StringComparer.OrdinalIgnoreCase) { [""] = [] };
        var made = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        using (var zip = Open(file))
        {
            void Folder(string path)
            {
                if (path == "" || folders.ContainsKey(path)) return;
                folders[path] = [];
                var up = Path.GetDirectoryName(path) ?? "";
                Folder(up);
                folders[up].Add(new(path, true, 0, default, -1));
            }
            for (var i = 0; i < zip.Entries.Count; i++)
            {
                var e = zip.Entries[i];
                var path = Clean(e.FullName);
                if (path == "") continue;
                if (e.FullName[^1] is '/' or '\\') { Folder(path); made[path] = e.LastWriteTime.DateTime; continue; }
                var up = Path.GetDirectoryName(path) ?? "";
                Folder(up);
                folders[up].Add(new(path, false, e.Length, e.LastWriteTime.DateTime, i));
            }
        }
        // Uma pasta sem data propria mostra a do zip.
        foreach (var all in folders.Values)
            for (var i = 0; i < all.Count; i++) if (all[i].IsFolder) all[i] = all[i] with { Modified = made.TryGetValue(all[i].Path, out var d) ? d : info.LastWriteTime };
        if (Known.Count >= 8) Known.Clear();
        return Known[file] = new(info.LastWriteTimeUtc, info.Length, folders);
    }

    static Entry Make(string file, Item i) => new() { Name = Path.GetFileName(i.Path), Path = file + "\\" + i.Path, IsFolder = i.IsFolder, Size = i.Size, Modified = i.Modified, Attributes = FileAttributes.Normal, InZip = true };

    public static Entry[] Read(string file, string inner) =>
        Load(file).Folders.TryGetValue(inner, out var all) ? [.. all.Select(i => Make(file, i))] : throw new DirectoryNotFoundException();

    public static IEnumerable<Entry> Search(string file, string inner, string[] words)
    {
        foreach (var (folder, all) in Load(file).Folders)
        {
            if (inner != "" && !folder.Equals(inner, StringComparison.OrdinalIgnoreCase) && !folder.StartsWith(inner + "\\", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var i in all) if (Make(file, i) is var e && words.All(w => e.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase))) yield return e;
        }
    }

    // ---- Extrair ----

    /// <summary>Criar um arquivo custa mesmo que ele seja minusculo: na barra, vale como estes bytes a mais.</summary>
    const long Each = 64 << 10;

    /// <summary>Copia estes itens, com o que ha dentro das pastas, para o destino. Devolve onde cada um ficou.</summary>
    public static List<string> Extract(string file, IEnumerable<string> inner, string to, IProgress<double>? progress, CancellationToken stop)
    {
        var folders = Load(file).Folders;
        var files = new List<(Item Item, string To)>();
        var tops = new List<string>();
        long total = 1, done = 0;
        void Take(Item i, string at)
        {
            if (!i.IsFolder) { files.Add((i, at)); total += i.Size + Each; return; }
            Directory.CreateDirectory(at);
            foreach (var x in folders[i.Path]) Take(x, Path.Combine(at, Path.GetFileName(x.Path)));
        }
        Directory.CreateDirectory(to);
        foreach (var path in inner)
        {
            var item = folders.GetValueOrDefault(Path.GetDirectoryName(path) ?? "")?.Find(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? throw new FileNotFoundException(Tr("Este item não está mais no zip."));
            var at = Path.Combine(to, Path.GetFileName(path));
            Take(item, at);
            tops.Add(at);
        }
        var mark = Mark(file);
        using var zip = Open(file);
        var buffer = new byte[1 << 17];
        foreach (var (item, at) in files)
        {
            stop.ThrowIfCancellationRequested();
            var e = zip.Entries[item.At];
            if (e.IsEncrypted) throw new InvalidDataException(Tr("Este zip tem senha, e o MacFiles ainda não abre zips com senha. Use “Abrir com…” para escolher outro programa."));
            using (var from = e.Open())
            using (var f = new FileStream(at, FileMode.Create, FileAccess.Write))
                for (int n; (n = from.Read(buffer)) > 0;)
                {
                    stop.ThrowIfCancellationRequested();
                    f.Write(buffer, 0, n);
                    progress?.Report(Math.Min(1, (done += n) / (double)total));
                }
            progress?.Report(Math.Min(1, (done += Each) / (double)total));
            // Primeiro a marca: escrever nela mudaria a data.
            if (mark is not null) try { File.WriteAllBytes(at + Zone, mark); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            try { File.SetLastWriteTime(at, item.Modified); } catch (Exception x) when (x is IOException or ArgumentException or UnauthorizedAccessException) { }
        }
        return tops;
    }

    /// <summary>Tudo, ao lado do zip ou onde pedirem. Um item so na raiz sai direto; varios ganham uma pasta com o nome do zip.</summary>
    public static string ExtractAll(string file, string folder, IProgress<double>? progress, CancellationToken stop)
    {
        var root = Load(file).Folders[""];
        // Prepara ao lado e so entao poe no lugar: desistir ou falhar no meio nao deixa nada pela metade.
        var staging = Path.Combine(folder, ".macfiles-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(staging);
            File.SetAttributes(staging, FileAttributes.Directory | FileAttributes.Hidden);
            var tops = Extract(file, root.Select(i => i.Path), staging, progress, stop);
            stop.ThrowIfCancellationRequested();
            var to = Browser.Free(Path.Combine(folder, tops.Count == 1 ? Path.GetFileName(tops[0]) : Path.GetFileNameWithoutExtension(file)));
            if (tops.Count == 1 && !root[0].IsFolder) File.Move(tops[0], to);
            else if (tops.Count == 1) Directory.Move(tops[0], to);
            else { Directory.CreateDirectory(to); foreach (var t in tops) Directory.Move(t, Path.Combine(to, Path.GetFileName(t))); }
            return to;
        }
        finally { Remove(staging); }
    }

    // O aviso de "veio da internet" passa do zip para o que sai dele, como o Explorer faz: sem isso o Windows deixaria de conferir um programa baixado.
    const string Zone = ":Zone.Identifier";
    static byte[]? Mark(string file) { try { return File.ReadAllBytes(file + Zone); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { return null; } }

    // ---- Copias passageiras ----

    static string Temp => Path.Combine(Path.GetTempPath(), "MacFiles");
    public static string NewTemp() => Directory.CreateDirectory(Path.Combine(Temp, Guid.NewGuid().ToString("N"))).FullName;

    static void Remove(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // algum programa ainda usa: fica para a proxima
    }

    /// <summary>Tira as copias de mais de dois dias. So as pastas que nos criamos, com nome de Guid.</summary>
    public static void Sweep() => Task.Run(() =>
    {
        try
        {
            if (!Directory.Exists(Temp)) return;
            foreach (var d in new DirectoryInfo(Temp).EnumerateDirectories())
            {
                if (!Guid.TryParseExact(d.Name, "N", out _) || d.CreationTimeUtc > DateTime.UtcNow.AddDays(-2)) continue;
                foreach (var f in d.EnumerateFiles("*", SearchOption.AllDirectories)) if (f.IsReadOnly) f.IsReadOnly = false;
                Remove(d.FullName);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    });

    static readonly ConcurrentDictionary<string, string> Samples = new();
    /// <summary>Um arquivo vazio com este final: o icone de quem esta dentro do zip sai dele.</summary>
    public static string Sample(string ext) => Samples.GetOrAdd(ext, e =>
    {
        var file = Path.Combine(Temp, "tipos", "x" + e);
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); if (!File.Exists(file)) File.Create(file).Dispose(); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        return file;
    });

    /// <summary>O que se arrasta de dentro de um zip. So extrai quando alguem pede os arquivos de fato.</summary>
    public sealed class Carried(string[] paths, Func<string[]?> extract) : IDataObject
    {
        string[]? _files;
        bool _asked;
        public object? GetData(string format, bool autoConvert)
        {
            if (format == Format) return paths;
            if (format == "Preferred DropEffect") return new MemoryStream(BitConverter.GetBytes(1));
            if (format != DataFormats.FileDrop) return null;
            if (!_asked) { _asked = true; _files = extract(); }
            return _files;
        }
        public object? GetData(string format) => GetData(format, true);
        public object? GetData(Type format) => null;
        public bool GetDataPresent(string format, bool autoConvert) => GetFormats().Contains(format);
        public bool GetDataPresent(string format) => GetDataPresent(format, true);
        public bool GetDataPresent(Type format) => false;
        public string[] GetFormats(bool autoConvert) => [DataFormats.FileDrop, Format, "Preferred DropEffect"];
        public string[] GetFormats() => GetFormats(true);
        public void SetData(object data) { }
        public void SetData(string format, object data) { }
        public void SetData(Type format, object data) { }
        public void SetData(string format, object data, bool autoConvert) { }
    }
}
