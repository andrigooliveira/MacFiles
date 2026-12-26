global using static MacFiles.Lang;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;

namespace MacFiles;

/// <summary>
/// Idioma do app e do instalador: o do Windows, a menos que a pessoa escolha outro. No codigo os textos ficam em portugues; cada
/// idiomas\\codigo.txt tem uma traducao, e so a que esta em uso vai para a memoria.
/// </summary>
public static class Lang
{
    /// <summary>As linguas em que o Windows 11 tem telas. Code e o nome do arquivo; Culture da as datas e os numeros quando o Windows esta em outra.</summary>
    public static readonly (string Code, string Name, string Culture)[] All =
    [
        ("af", "Afrikaans", "af-ZA"), ("az", "Azərbaycan", "az-Latn-AZ"), ("bs", "Bosanski", "bs-Latn-BA"), ("ca", "Català", "ca-ES"),
        ("ca-valencia", "Valencià", "ca-ES-valencia"), ("cs", "Čeština", "cs-CZ"), ("cy", "Cymraeg", "cy-GB"), ("da", "Dansk", "da-DK"),
        ("de", "Deutsch", "de-DE"), ("et", "Eesti", "et-EE"), ("en-GB", "English (UK)", "en-GB"), ("en", "English (US)", "en-US"),
        ("es", "Español (España)", "es-ES"), ("es-MX", "Español (México)", "es-MX"), ("eu", "Euskara", "eu-ES"), ("fil", "Filipino", "fil-PH"),
        ("fr-CA", "Français (Canada)", "fr-CA"), ("fr", "Français (France)", "fr-FR"), ("ga", "Gaeilge", "ga-IE"), ("gd", "Gàidhlig", "gd-GB"),
        ("gl", "Galego", "gl-ES"), ("hr", "Hrvatski", "hr-HR"), ("id", "Indonesia", "id-ID"), ("is", "Íslenska", "is-IS"),
        ("it", "Italiano", "it-IT"), ("lv", "Latviešu", "lv-LV"), ("lb", "Lëtzebuergesch", "lb-LU"), ("lt", "Lietuvių", "lt-LT"),
        ("hu", "Magyar", "hu-HU"), ("mt", "Malti", "mt-MT"), ("mi", "Māori", "mi-NZ"), ("ms", "Melayu", "ms-MY"),
        ("nl", "Nederlands", "nl-NL"), ("nb", "Norsk bokmål", "nb-NO"), ("nn", "Norsk nynorsk", "nn-NO"), ("uz", "O‘zbek", "uz-Latn-UZ"),
        ("pl", "Polski", "pl-PL"), ("pt", "Português (Brasil)", "pt-BR"), ("pt-PT", "Português (Portugal)", "pt-PT"), ("ro", "Română", "ro-RO"),
        ("quz", "Runasimi", "quz-PE"), ("sq", "Shqip", "sq-AL"), ("sk", "Slovenčina", "sk-SK"), ("sl", "Slovenščina", "sl-SI"),
        ("sr-Latn", "Srpski", "sr-Latn-RS"), ("fi", "Suomi", "fi-FI"), ("sv", "Svenska", "sv-SE"), ("vi", "Tiếng Việt", "vi-VN"),
        ("tr", "Türkçe", "tr-TR"), ("el", "Ελληνικά", "el-GR"), ("be", "Беларуская", "be-BY"), ("bg", "Български", "bg-BG"),
        ("kk", "Қазақ тілі", "kk-KZ"), ("mk", "Македонски", "mk-MK"), ("ru", "Русский", "ru-RU"), ("sr-Cyrl-BA", "Српски (БиХ)", "sr-Cyrl-BA"),
        ("sr-Cyrl", "Српски (Србија)", "sr-Cyrl-RS"), ("tt", "Татар", "tt-RU"), ("uk", "Українська", "uk-UA"), ("ka", "ქართული", "ka-GE"),
        ("hy", "Հայերեն", "hy-AM"), ("he", "עברית", "he-IL"), ("ug", "ئۇيغۇرچە", "ug-CN"), ("ur", "اردو", "ur-PK"),
        ("ar", "العربية", "ar-SA"), ("fa", "فارسی", "fa-IR"), ("am", "አማርኛ", "am-ET"), ("kok", "कोंकणी", "kok-IN"),
        ("ne", "नेपाली", "ne-NP"), ("mr", "मराठी", "mr-IN"), ("hi", "हिन्दी", "hi-IN"), ("as", "অসমীয়া", "as-IN"),
        ("bn", "বাংলা", "bn-IN"), ("pa", "ਪੰਜਾਬੀ", "pa-IN"), ("gu", "ગુજરાતી", "gu-IN"), ("or", "ଓଡ଼ିଆ", "or-IN"),
        ("ta", "தமிழ்", "ta-IN"), ("te", "తెలుగు", "te-IN"), ("kn", "ಕನ್ನಡ", "kn-IN"), ("ml", "മലയാളം", "ml-IN"),
        ("th", "ไทย", "th-TH"), ("lo", "ລາວ", "lo-LA"), ("km", "ខ្មែរ", "km-KH"), ("chr", "ᏣᎳᎩ", "chr-Cher-US"),
        ("ko", "한국어", "ko-KR"), ("ja", "日本語", "ja-JP"), ("zh-Hans", "简体中文", "zh-CN"), ("zh-Hant", "繁體中文", "zh-TW"),
    ];

    /// <summary>Estas so trazem os textos que mudam; os outros vem da lingua de base.</summary>
    static string? BaseOf(string code) => code switch
    {
        "pt-PT" => "pt", "en-GB" => "en", "es-MX" => "es", "fr-CA" => "fr", "ca-valencia" => "ca", "sr-Cyrl-BA" => "sr-Cyrl", _ => null
    };

    static readonly CultureInfo Region = CultureInfo.CurrentCulture; // a do Windows, antes de o app mudar a dele
    static Dictionary<string, string> _texts = new();

    /// <summary>Onde a escolha fica gravada. Mudar antes de usar.</summary>
    public static string Folder { get; set; } = Environment.GetEnvironmentVariable("MACFILES_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".macfiles");

    public static string Code { get; private set; } = "pt";
    /// <summary>A lingua que a pessoa escolheu; null para seguir o Windows.</summary>
    public static string? Choice { get; private set; }
    /// <summary>Para datas e numeros.</summary>
    public static CultureInfo Culture { get; private set; } = new("pt-BR");
    /// <summary>Nao e o idioma.txt: ate a 0.3.0 o instalador gravava "pt" nele para todo mundo, sem perguntar.</summary>
    static string FilePath => Path.Combine(Folder, "lingua.txt");

    public static void Start()
    {
        Choice = Saved();
        Use(Choice ?? OfWindows());
    }

    static string? Saved()
    {
        try { return File.Exists(FilePath) && File.ReadAllText(FilePath).Trim() is var code && All.Any(l => l.Code == code) ? code : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string NameOf(string code) => All.First(l => l.Code == code).Name;

    // ---- A lingua do Windows ----

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool GetUserPreferredUILanguages(uint flags, out uint count, [Out] char[]? names, ref uint size);

    /// <summary>A lingua das telas do Windows, e nao a do pais. Quando o app nao tem a primeira, vale a proxima que a pessoa tambem usa.</summary>
    public static string OfWindows()
    {
        var size = 0u;
        const uint byName = 8;
        if (GetUserPreferredUILanguages(byName, out _, null, ref size) && size > 0)
        {
            var names = new char[size];
            if (GetUserPreferredUILanguages(byName, out _, names, ref size)) return Pick(new string(names).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries));
        }
        return Pick(new[] { CultureInfo.CurrentUICulture.Name });
    }

    /// <summary>A primeira que o app tem. Sem nenhuma, ingles.</summary>
    public static string Pick(IEnumerable<string> names) => names.Select(Match).FirstOrDefault(c => c is not null) ?? "en";

    /// <summary>"de-AT" vira "de". Onde ha mais de uma escrita ou variante, o resto do nome decide.</summary>
    static string? Match(string name)
    {
        var parts = name.Split('-');
        bool Has(params string[] any) => parts.Skip(1).Any(p => any.Contains(p, StringComparer.OrdinalIgnoreCase));
        switch (parts[0].ToLowerInvariant())
        {
            case "zh": return Has("Hant", "TW", "HK", "MO") && !Has("Hans") ? "zh-Hant" : "zh-Hans";
            case "sr": return !Has("Cyrl") ? "sr-Latn" : Has("BA") ? "sr-Cyrl-BA" : "sr-Cyrl";
            case "pt": return parts.Length == 1 || Has("BR") ? "pt" : "pt-PT";
            case "en": return Has("GB", "AU", "NZ", "IE", "IN", "ZA") ? "en-GB" : "en";
            case "es": return parts.Length == 1 || Has("ES") ? "es" : "es-MX"; // a America toda
            case "fr": return Has("CA") ? "fr-CA" : "fr";
            case "ca": return Has("valencia") ? "ca-valencia" : "ca";
            case "no": return "nb";
        }
        return All.Select(l => l.Code).FirstOrDefault(c => c.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
    }

    // ---- Da direita para a esquerda ----

    public static bool IsRtl => Code is "ar" or "he" or "fa" or "ur" or "ug";
    public static FlowDirection Flow => IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>A direcao de um texto e a da primeira letra dele.</summary>
    public static FlowDirection FlowOf(string text)
    {
        foreach (var c in text)
        {
            if (c is >= '\u0590' and < '\u0900' or >= '\uFB1D' and < '\uFEFD') return FlowDirection.RightToLeft;
            if (char.IsLetter(c)) return FlowDirection.LeftToRight;
        }
        return Flow;
    }

    /// <summary>Um nome de arquivo no meio de uma tela da direita para a esquerda segue a direcao dele: "1. Fotos" nao pode virar "Fotos .1".</summary>
    public static T Named<T>(T e, string name) where T : FrameworkElement
    {
        if (!IsRtl) return e;
        e.FlowDirection = FlowOf(name);
        System.Windows.Media.NumberSubstitution.SetSubstitution(e, System.Windows.Media.NumberSubstitutionMethod.European); // o nome com os algarismos que ele tem
        // Continua encostado no lado em que a tela comeca.
        var at = e.FlowDirection == FlowDirection.LeftToRight ? TextAlignment.Right : TextAlignment.Left;
        if (e is TextBlock t && t.TextAlignment != TextAlignment.Center) t.TextAlignment = at;
        if (e is System.Windows.Controls.TextBox { TextAlignment: not TextAlignment.Center } box) box.TextAlignment = at;
        return e;
    }

    /// <summary>O campo muda de direcao conforme o que se digita.</summary>
    public static void Follow(System.Windows.Controls.TextBox box)
    {
        if (!IsRtl) return;
        Named(box, box.Text);
        box.TextChanged += (_, _) => Named(box, box.Text);
    }

    // ---- Troca ----

    public static void Use(string code)
    {
        Code = code;
        _texts = new();
        if (BaseOf(code) is { } from && from != "pt") Read(from);
        if (code != "pt") Read(code);
        // Quem ja usa o Windows nesta lingua fica com os formatos do proprio pais.
        Culture = !Region.IsNeutralCulture && Match(Region.Name) is { } here && (BaseOf(here) ?? here) == (BaseOf(code) ?? code) ? Region : Plain(All.First(l => l.Code == code).Culture);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = Culture;
    }

    /// <summary>Quem escolhe arabe, persa ou tailandes em um Windows de outro pais segue vendo o ano que o Windows mostra.</summary>
    static CultureInfo Plain(string name)
    {
        var culture = (CultureInfo)new CultureInfo(name).Clone();
        if (culture.Calendar is not GregorianCalendar && culture.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() is { } common) culture.DateTimeFormat.Calendar = common;
        culture.DateTimeFormat.ShortDatePattern = System.Text.RegularExpressions.Regex.Replace(culture.DateTimeFormat.ShortDatePattern, @"\s*g+", ""); // sem a era
        return culture;
    }

    /// <summary>Grava a escolha, que vale na proxima vez que o app abrir. null volta a seguir o Windows.</summary>
    public static void Choose(string? code)
    {
        Choice = code;
        if (code is null) { File.Delete(FilePath); return; }
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, code);
    }

    static void Read(string code)
    {
        using var file = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(code + ".txt")!, Encoding.UTF8);
        while (file.ReadLine() is { } line)
        {
            if (line == "" || line[0] == '#') continue;
            var cut = line.IndexOf(" | ", StringComparison.Ordinal);
            _texts[line.Substring(0, cut)] = line.Substring(cut + 3);
        }
    }

    /// <summary>O texto na lingua em uso. Sem traducao, sai em portugues.</summary>
    public static string Tr(string text) => _texts.TryGetValue(text, out var other) ? other : text;

    public static string Tr(string text, params object?[] values) => string.Format(Culture, Tr(text), values);

    // ---- Telas em XAML ----

    /// <summary>Todas as janelas e menus usam a fonte e os formatos da lingua. So uma vez, antes da primeira janela.</summary>
    public static void Everywhere()
    {
        if (Code != "pt") FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(Culture.IetfLanguageTag)));
    }

    /// <summary>Traduz os textos escritos no XAML de uma janela. Chamar logo depois de InitializeComponent.</summary>
    public static void Apply(FrameworkElement root)
    {
        if (Code == "pt") return;
        root.Language = XmlLanguage.GetLanguage(Culture.IetfLanguageTag);
        if (IsRtl && root is Window { Content: FrameworkElement all }) all.FlowDirection = Flow;
        Visit(root);
    }

    static void Visit(DependencyObject item)
    {
        Change(item, AutomationProperties.NameProperty);
        Change(item, FrameworkElement.ToolTipProperty);
        if (item is Window) Change(item, Window.TitleProperty);
        if (item is ContentControl) Change(item, ContentControl.ContentProperty);
        if (item is HeaderedContentControl) Change(item, HeaderedContentControl.HeaderProperty);
        if (item is TextBox) Change(item, FrameworkElement.TagProperty); // o texto que aparece com o campo vazio
        if (item is Run run && run.Parent is TextBlock) run.Text = Around(run.Text);
        if (item is TextBlock text && !BindingOperations.IsDataBound(text, TextBlock.TextProperty) && text.Inlines.Count < 2) { Change(text, TextBlock.TextProperty); return; }
        foreach (var child in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>().ToList()) Visit(child);
    }

    static void Change(DependencyObject item, DependencyProperty property)
    {
        if (item.ReadLocalValue(property) is string { Length: > 1 } text) item.SetValue(property, Around(text));
    }

    /// <summary>Traduz sem mexer nos espacos das pontas. "Vidro: Menus" vai em duas partes.</summary>
    static string Around(string text)
    {
        var core = text.Trim();
        if (_texts.TryGetValue(core, out var whole)) return core == "" ? text : text.Replace(core, whole);
        var cut = core.IndexOf(": ", StringComparison.Ordinal);
        return cut < 0 ? text : Tr(core.Substring(0, cut)) + ": " + Tr(core.Substring(cut + 2));
    }
}
