using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacFiles;

switch (args)
{
    // Refaz o logo.ico a partir do mesmo desenho do logo.svg.
    case ["icone", var svg, var ico]: Ico(File.ReadAllText(svg), ico); return 0;
    // Cria a chave que assina as atualizacoes e imprime a parte publica. Nunca troca uma que ja existe.
    case ["chave", var file]:
        using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            using (var to = new FileStream(file, FileMode.CreateNew)) to.Write(Encoding.ASCII.GetBytes(key.ExportPkcs8PrivateKeyPem()));
            Console.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
        }
        return 0;
    case ["assinar", var file, var version, var hash]:
        using (var key = ECDsa.Create())
        {
            key.ImportFromPem(File.ReadAllText(file));
            Console.WriteLine(Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes($"MacFiles|{version}|{hash}"), HashAlgorithmName.SHA256)));
        }
        return 0;
}

var bad = 0;
using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    var good = Convert.ToBase64String(key.SignData("MacFiles|1.0.0|abc"u8, HashAlgorithmName.SHA256));
    foreach (var (name, ok, wanted) in new[]
    {
        ("certa", Updater.Signed(pub, "1.0.0", "abc", good), true), ("outra versao", Updater.Signed(pub, "1.0.1", "abc", good), false),
        ("outro hash", Updater.Signed(pub, "1.0.0", "abd", good), false), ("vazia", Updater.Signed(pub, "1.0.0", "abc", ""), false), ("lixo", Updater.Signed(pub, "1.0.0", "abc", "@@"), false),
    })
        if (ok != wanted) { bad++; Console.WriteLine($"ERRO assinatura {name}"); }
}

// A lingua do Windows vira uma das do app.
foreach (var (names, wanted) in new[]
{
    ("pt-BR", "pt"), ("pt-PT", "pt-PT"), ("pt", "pt"), ("es-MX", "es-MX"), ("es-AR", "es-MX"), ("de-AT", "de"), ("fr-CA", "fr-CA"), ("fr-CH", "fr"), ("en-GB", "en-GB"), ("en-US", "en"), ("sr-Latn-RS", "sr-Latn"), ("sr-Cyrl-RS", "sr-Cyrl"), ("sr-Cyrl-BA", "sr-Cyrl-BA"), ("ca-ES-valencia", "ca-valencia"), ("chr-CHER-US", "chr"), ("az-Latn-AZ", "az"), ("nn-NO", "nn"), ("fil-PH", "fil"), ("zh-CN", "zh-Hans"), ("zh-SG", "zh-Hans"), ("zh-Hans-HK", "zh-Hans"),
    ("zh-TW", "zh-Hant"), ("zh-HK", "zh-Hant"), ("zh-Hant-TW", "zh-Hant"), ("JA-jp", "ja"), ("eo", "en"), ("zu-ZA,es-ES", "es"), ("zu-ZA,de-DE,en-US", "de"), ("", "en"),
})
    if (Lang.Pick(names.Split(',')) is var got && got != wanted) { bad++; Console.WriteLine($"ERRO lingua {names}: {got}, e nao {wanted}"); }
foreach (var (code, _, culture) in Lang.All)
{
    if (Lang.Pick([culture]) != code) { bad++; Console.WriteLine($"ERRO {culture} vira {Lang.Pick([culture])}, e nao {code}"); }
    Lang.Use(code);
    if (Lang.Code != code || Lang.Culture.Name == "" || (!code.StartsWith("pt") && Lang.Tr("Nova pasta") == "Nova pasta")) { bad++; Console.WriteLine($"ERRO lingua {code} ({culture}) nao carregou"); }
}
Console.WriteLine(bad == 0 ? "Tudo certo" : $"{bad} erros");
return bad;

static void Ico(string svg, string ico)
{
    string Between(string a, string b, int from = 0) { var i = svg.IndexOf(a, from) + a.Length; return svg[i..svg.IndexOf(b, i)]; }
    Color Stop(int from) => (Color)ColorConverter.ConvertFromString(Between("stop-color=\"", "\"", from));
    var pngs = new List<(int Size, byte[] Data)>();
    foreach (var size in new[] { 16, 20, 24, 32, 48, 64, 256 })
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            dc.DrawRoundedRectangle(new LinearGradientBrush(Stop(0), Stop(svg.LastIndexOf("<stop")), 90), null, new(8, 8, 240, 240), 56, 56);
            dc.DrawGeometry(Brushes.White, null, Geometry.Parse(Between(" d=\"", "\"")));
        }
        var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var png = new MemoryStream();
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(b) } }.Save(png);
        pngs.Add((size, png.ToArray()));
    }
    using var w = new BinaryWriter(File.Create(ico));
    w.Write((short)0); w.Write((short)1); w.Write((short)pngs.Count);
    var at = 6 + 16 * pngs.Count;
    foreach (var (size, data) in pngs) { w.Write((byte)size); w.Write((byte)size); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(data.Length); w.Write(at); at += data.Length; }
    foreach (var (_, data) in pngs) w.Write(data);
}
