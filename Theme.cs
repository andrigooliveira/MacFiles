using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace MacFiles;

/// <summary>As cores do MacBar e do MacSnap.</summary>
public static class Theme
{
    static readonly (string Key, string Dark, string Light)[] Colors =
    [
        ("Fg", "#FFFFFFFF", "#FF1D1D1F"), ("Dim", "#A0FFFFFF", "#A61D1D1F"), ("PaneDim", "#A0FFFFFF", "#A61D1D1F"),
        ("Knob", "#FF1E1E20", "#FFFFFFFF"), ("SidePane", "#C0262628", "#C0ECECEF"),
        ("PanelRim", "#48FFFFFF", "#30000000"), ("FlyoutBrush", "#FF2B2B2E", "#FFF4F4F6"),
        ("CardBrush", "#16FFFFFF", "#B8FFFFFF"), ("CardBorder", "#18FFFFFF", "#18000000"), ("CircleBrush", "#30FFFFFF", "#1C000000"),
        ("HoverBrush", "#1EFFFFFF", "#10000000"), ("PickBrush", "#3CFFFFFF", "#FFFFFFFF"), ("OpenBrush", "#30FFFFFF", "#1C000000"),
        ("LineBrush", "#20FFFFFF", "#18000000"), ("TrackBrush", "#40FFFFFF", "#28000000"), ("SideBrush", "#0EFFFFFF", "#0D000000"),
        ("Zebra", "#08FFFFFF", "#07000000"), ("Field", "#18FFFFFF", "#0F000000"),
    ];

    public static bool IsLight { get; private set; }
    public static event Action? Changed;

    /// <summary>A seta de "mais adiante".</summary>
    public static string Onward => Lang.IsRtl ? "\uE76B" : "\uE76C";

    public static void Start(Application app)
    {
        (app.Resources["Flow"], app.Resources["Onward"]) = (Lang.Flow, Onward);
        Icons.Register(app.Resources);
        Paint(app);
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/MacFiles;component/Theme.xaml") });
        Settings.Changed += () => Paint(app);
        SystemEvents.UserPreferenceChanged += (_, e) => { if (e.Category == UserPreferenceCategory.General) app.Dispatcher.BeginInvoke(() => Paint(app)); };
    }

    public static Brush Of(string key) => (Brush)Application.Current.Resources[key];

    static void Paint(Application app)
    {
        IsLight = Settings.Current.Theme switch
        {
            ThemeChoice.Light => true,
            ThemeChoice.Dark => false,
            _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is 1
        };
        void Put(string key, string color)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            b.Freeze();
            app.Resources[key] = b;
        }
        foreach (var (key, dark, light) in Colors) Put(key, IsLight ? light : dark);
        Put("Accent", Settings.Current.Accent);
        Put("SliderFill", Settings.Current.Accent);
        Changed?.Invoke();
    }
}
