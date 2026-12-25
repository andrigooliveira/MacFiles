using System.Text.Json;
using System.Text.Json.Serialization;

namespace MacFiles;

public enum ThemeChoice { Auto, Light, Dark }
public enum SortBy { Name, Date, Kind, Size }
/// <summary>Como os arquivos aparecem. Compact: so icone e nome, em colunas. Tiles: lado a lado.</summary>
public enum ViewMode { Icons, Details, Compact, Tiles, Content }
public enum GroupBy { None, Name, Date, Kind, Size }

/// <summary>Ajustes da pessoa, em %USERPROFILE%\.macfiles\settings.json.</summary>
public sealed class Settings
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    static string _file = "";
    public static string Home => Path.GetDirectoryName(_file)!;

    public static Settings Current { get; private set; } = new();
    public static event Action? Changed;

    public ThemeChoice Theme { get; set; }
    public string Accent { get; set; } = "#0A84FF";
    /// <summary>Ate a 0.2.0 so havia icones ou lista. Continua gravado, para quem voltar de versao.</summary>
    public bool Grid { get; set; } = true;
    public ViewMode? View { get; set; }
    [JsonIgnore] public ViewMode Mode { get => View ?? (Grid ? ViewMode.Icons : ViewMode.Details); set => (View, Grid) = (value, value == ViewMode.Icons); }
    public double IconSize { get; set; } = 84;
    public bool ShowHidden { get; set; }
    public SortBy Sort { get; set; }
    public bool Descending { get; set; }
    /// <summary>Como agrupar onde a pessoa nao escolheu nada.</summary>
    public GroupBy Group { get; set; }
    /// <summary>A escolha de cada pasta.</summary>
    public Dictionary<string, GroupBy> FolderGroups { get; set; } = [];
    /// <summary>Pastas fixadas na barra lateral. null: ainda nao trouxe as do Acesso rapido.</summary>
    public List<string>? Pins { get; set; }
    public bool Animate { get; set; } = true;
    public bool Recents { get; set; } = true;
    /// <summary>Secoes da barra lateral recolhidas.</summary>
    public List<string> Closed { get; set; } = [];
    public double Width { get; set; } = 1080;
    public double Height { get; set; } = 680;
    /// <summary>Trocar as janelas de Abrir e Salvar dos outros programas.</summary>
    public bool Dialogs { get; set; } = true;
    /// <summary>Abrir aqui o que abriria uma janela do Explorer.</summary>
    public bool Explorer { get; set; } = true;
    /// <summary>Onde o MacBar esta, se a pessoa precisou mostrar.</summary>
    public string MacBarFolder { get; set; } = "";
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Programas, sem .exe, que ficam com a janela do Windows.</summary>
    public List<string> KeepDialogs { get; set; } = [];

    public GroupBy GroupOf(string path) => path == Folder.Computer ? GroupBy.None : FolderGroups.TryGetValue(path.ToLowerInvariant(), out var g) ? g : Group;
    public void SetGroup(string path, GroupBy by)
    {
        if (by == Group) FolderGroups.Remove(path.ToLowerInvariant()); else FolderGroups[path.ToLowerInvariant()] = by;
        Save(false);
    }

    public const double Narrowest = 520, Lowest = 340;

    public static void Load(string folder)
    {
        Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "settings.json");
        try { if (File.Exists(_file)) Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_file), Options) ?? new(); }
        catch (JsonException) { File.Copy(_file, _file + ".invalido", true); }
        // A 0.2.0 gravava 0 por 0 ao encerrar, e tudo abria no menor tamanho.
        if (!(Current.Width >= Narrowest && Current.Height >= Lowest)) (Current.Width, Current.Height) = (new Settings().Width, new Settings().Height);
    }

    public void Save(bool tell = true)
    {
        try
        {
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(this, Options));
            File.Move(_file + ".tmp", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (tell) Changed?.Invoke();
    }
}
