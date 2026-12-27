using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacFiles;

/// <summary>Fotos e medidas para os testes, com as janelas fora da tela.</summary>
static class Trials
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Region { public nint Base, Alloc; public uint First; public nint Size; public uint State, Protect, Type; }
    [System.Runtime.InteropServices.DllImport("kernel32")] static extern unsafe nint VirtualQuery(nint at, Region* r, nint size);
    /// <summary>Megabytes que o driver de video reservou neste processo.</summary>
    static unsafe long OfVideo()
    {
        long sum = 0; nint at = 0; Region r;
        while (VirtualQuery(at, &r, sizeof(Region)) != 0) { if (r.State == 0x1000 && (r.Protect & 0x400) != 0) sum += r.Size; at = r.Base + r.Size; if (at <= 0 || at > 0x7fffffff0000) break; }
        return sum >> 20;
    }
    static string _dir = "";
    public static void Say(string text) { try { File.AppendAllText(Path.Combine(_dir, "passos.txt"), text + "\n"); } catch (IOException) { } }

    public static Action<string> Note(string dir) { _dir = dir; return Say; }

    [System.Runtime.InteropServices.DllImport("gdi32")] static extern bool BitBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, uint op);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint CreateCompatibleDC(nint d);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint d, int w, int h);
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint SelectObject(nint d, nint o);
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint GetDC(nint h);

    /// <summary>So a area da nossa janela, como a pessoa a ve.</summary>
    static void Real(nint h, string name)
    {
        Native.GetWindowRect(h, out var r);
        nint screen = GetDC(0), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, r.Width, r.Height);
        SelectObject(dc, bmp);
        BitBlt(dc, 0, 0, r.Width, r.Height, screen, r.Left, r.Top, 0xCC0020);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())));
        using var f = File.Create(Path.Combine(_dir, name + ".png"));
        png.Save(f);
    }

    /// <summary>Escolhe sozinho, para testar a troca das janelas de Abrir e Salvar.</summary>
    public static async void Choose(Browser w, Picker p)
    {
        await Task.Delay(900);
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        Say($"  na frente: {Native.GetForegroundWindow() == h} ({Native.ClassOf(Native.GetForegroundWindow())}); itens: {string.Join(", ", w.Current.View.Items.Select(e => e.Name))}; nome \"{p.Name}\"; tipo {p.Index}");
        Real(h, "real-" + p.Kind + (p.Many ? "-varios" : ""));
        var v = w.Current.View;
        if (p.Kind == Pick.Open) { if (p.Many) v.SelectAll(); else v.Select(v.Items.Length - 1); }
        await Task.Delay(100);
        p.Accept();
    }

    static async Task Quiet(int ms = 250) { await Task.Delay(ms); for (var i = 0; i < 100 && Pictures.Pending > 0; i++) await Task.Delay(50); await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }

    static Browser Open(string path, Picker? p = null)
    {
        var w = new Browser(path, null, p) { Left = -9000, Top = -9000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        w.Show();
        return w;
    }

    static void Photo(Window w, string name) => PhotoOf((FrameworkElement)w.Content, name);

    static void PhotoOf(FrameworkElement root, string name)
    {
        const double k = 1.5;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            var r = new Rect(root.RenderSize);
            dc.DrawRectangle(new SolidColorBrush(Theme.IsLight ? Color.FromRgb(0xD8, 0xDC, 0xE6) : Color.FromRgb(0x30, 0x32, 0x3C)), null, r);
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = r }, null, r);
        }
        var b = new RenderTargetBitmap((int)(root.ActualWidth * k), (int)(root.ActualHeight * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
        b.Render(v);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(b));
        using var f = File.Create(Path.Combine(_dir, name + ".png"));
        png.Save(f);
    }

    public static async Task Run(string dir, string[] steps)
    {
        _dir = dir;
        for (var i = 0; i < steps.Length; i++)
            switch (steps[i])
            {
                case "tema": Settings.Current.Theme = Enum.Parse<ThemeChoice>(steps[++i]); Settings.Current.Save(); break;
                case "grade": Settings.Current.Mode = ViewMode.Icons; break;
                case "lista": Settings.Current.Mode = ViewMode.Details; break;
                case "foto":
                {
                    var (path, name) = (steps[++i], steps[++i]);
                    var w = Open(path);
                    await Quiet(600);
                    if (w.Current.View.Items.Length > 1) w.Current.View.Select(1);
                    await Quiet();
                    Photo(w, name);
                    Say($"{name}: {w.Current.View.Items.Length} itens, {w.Current.LastMs:0.0} ms");
                    w.Close();
                    break;
                }
                case "lateral": // clica em cada lugar da barra lateral
                {
                    var w = Open(Folder.Computer);
                    await Quiet(900);
                    foreach (var (at, click) in w.SideForTrial())
                    {
                        if (File.Exists(at)) continue; // um arquivo abriria na tela da pessoa
                        click();
                        await Task.Delay(350);
                        Say($"lateral {at}: {(w.Current.Path == at ? "ok" : "FALHA " + w.Current.Path)}, {w.Current.View.Items.Length} itens {w.Current.Trouble}");
                    }
                    w.Close();
                    break;
                }
                case "abrirmenu": // o menu de verdade, por um instante, para ver o desenho
                {
                    var (path, file, name) = (steps[++i], steps[++i], steps[++i]);
                    var w = Open(path);
                    await Quiet(900);
                    var v = w.Current.View;
                    var on = file == "-" ? null : v.Items.First(e => e.Name == file);
                    if (on is not null) v.Select(on.Path);
                    var m = w.MenuFor(on);
                    Browser.Merge(m, await ShellMenu.Ask(on is null ? [] : [on.Path], path, on is null, new System.Windows.Interop.WindowInteropHelper(w).Handle, false));
                    (m.Placement, m.PlacementRectangle) = (System.Windows.Controls.Primitives.PlacementMode.RelativePoint, new(200, 60, 0, 0));
                    m.IsOpen = true;
                    await Task.Delay(400);
                    PhotoOf(m, name);
                    var sub = m.Items.OfType<System.Windows.Controls.MenuItem>().First(x => x.HasItems);
                    sub.IsSubmenuOpen = true;
                    await Task.Delay(700);
                    Say($"{name}: submenu aberto com {sub.Items.Count} itens: {string.Join(", ", sub.Items.OfType<System.Windows.Controls.MenuItem>().Take(4).Select(x => x.Header is System.Windows.Controls.TextBlock t ? t.Text : x.Header))}");
                    m.IsOpen = false;
                    w.Close();
                    break;
                }
                case "textos": // textos <pasta>: o que ficou em portugues ou nao coube, na lingua em uso
                {
                    var path = steps[++i];
                    var bad = 0;
                    void Read(DependencyObject root, string where)
                    {
                        for (var k = 0; k < VisualTreeHelper.GetChildrenCount(root); k++) Read(VisualTreeHelper.GetChild(root, k), where);
                        if (root is not System.Windows.Controls.TextBlock { IsVisible: true } t || t.Text.Length < 2 || Path.GetExtension(t.Text) is { Length: > 1 and < 6 } end && !end.Contains(' ') || t.FontFamily.Source.StartsWith("Segoe Fluent")) return;
                        if (Lang.Code != "pt" && Tr(t.Text) != t.Text) { bad++; Say($"FALHA {where}: em portugues: {t.Text}"); }
                        var free = new System.Windows.Controls.TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight };
                        free.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
                        var slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(t);
                        var over = false; // o corte pode ser de quem esta em volta
                        for (var up = VisualTreeHelper.GetParent(t) as FrameworkElement; up is not null and not System.Windows.Controls.ScrollViewer and not Window; up = VisualTreeHelper.GetParent(up) as FrameworkElement)
                        {
                            var at = t.TransformToAncestor(up).TransformBounds(new Rect(t.RenderSize));
                            over |= at.Left < -1 || at.Right > up.ActualWidth + 1;
                        }
                        if (over || slot is not null || t.TextWrapping == TextWrapping.NoWrap && free.DesiredSize.Width > t.ActualWidth + 1) { bad++; Say($"FALHA {where}: nao coube: {t.Text}"); }
                    }
                    var w = Open(path);
                    await Quiet(700);
                    Read(w, "janela");
                    Photo(w, "janela-" + Lang.Code);
                    foreach (var on in new[] { null, w.Current.View.Items.FirstOrDefault(e => !e.IsFolder), w.Current.View.Items.FirstOrDefault(e => e.IsFolder) })
                        foreach (var x in w.MenuFor(on).Items.OfType<System.Windows.Controls.MenuItem>().SelectMany(m => m.Items.OfType<System.Windows.Controls.MenuItem>().Prepend(m)))
                            if (Lang.Code != "pt" && x.Header is string h && Tr(h) != h) { bad++; Say($"FALHA menu: em portugues: {h}"); }
                    w.Close();
                    var s = new SettingsWindow { Left = -9000, Top = -9000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                    s.Show();
                    for (var k = 0; k < s.Count; k++) { s.Show(k); await Quiet(120); Read(s, "ajustes " + k); Photo(s, $"ajustes-{k}-{Lang.Code}"); }
                    var kept = Lang.Choice;
                    Lang.Choose(Lang.Code == "ja" ? "en" : "ja"); // o aviso de reabrir
                    s.Show(0); await Quiet(120); Read(s, "troca"); Photo(s, "troca-" + Lang.Code);
                    Lang.Choose(kept);
                    s.Close();
                    Say($"{(bad == 0 ? "ok    " : "FALHA ")}{Lang.Code}: {bad} textos a rever; data {Folder.DateText(DateTime.Today.AddDays(-9).AddHours(15))}, tamanho {Folder.SizeText(1536000)}, menu do Windows \"{ShellMenu.OpenWith}\"");
                    break;
                }
                case "ajustes":
                {
                    var w = new SettingsWindow { Left = -9000, Top = -9000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                    w.Show();
                    for (var k = 0; k < w.Count; k++) { w.Show(k); await Quiet(150); Photo(w, "ajustes-" + k); }
                    w.Close();
                    break;
                }
                case "visoes": // visoes <pasta> <nome>: cada visualizacao, com foto
                {
                    var (path, name) = (steps[++i], steps[++i]);
                    var w = Open(path);
                    await Quiet(700);
                    foreach (var mode in Enum.GetValues<ViewMode>())
                    {
                        w.LookForTrial(mode);
                        await Quiet(500);
                        var v = w.Current.View;
                        if (v.Items.Length > 1) v.Select(1);
                        await Quiet();
                        Photo(w, $"{name}-{mode}");
                        Say($"{(v.HitsForTrial() == v.Items.Length && v.Mode == mode ? "ok    " : "FALHA ")}{name} {mode}: {v.HitsForTrial()} de {v.Items.Length} achados no lugar; {w.LookNow}; gravado {Settings.Current.Mode}");
                    }
                    w.Close();
                    break;
                }
                case "caminho":
                {
                    var root = Path.Combine(_dir, "caminho");
                    var deep = Directory.CreateDirectory(Path.Combine(root, "Alfa", "Beta")).FullName;
                    string Put(string n) { var f = Path.Combine(deep, n); if (n.Contains('.')) File.WriteAllText(f, "x"); else Directory.CreateDirectory(f); return f; }
                    void Check(string what, bool ok, string more = "") => Say((ok ? "ok    " : "FALHA ") + what + (more == "" ? "" : ": " + more));
                    var (pasta, um, dois) = (Put("Mover"), Put("um.txt"), Put("dois.txt"));
                    var w = Open(deep);
                    await Quiet(900);
                    var parts = w.PathForTrial;
                    var last = parts.Length - 1;
                    Check("o caminho aparece", parts[last] == "Beta" && parts[last - 1] == "Alfa", string.Join(" > ", parts));
                    Check("na propria pasta, nada", w.PathDragForTrial([pasta], last, false) == DragDropEffects.None);
                    Check("copia na propria pasta com Ctrl", w.PathDragForTrial([pasta], last, false, true) == DragDropEffects.Copy);
                    Check("dentro dela mesma, nada", w.PathDragForTrial([Path.GetDirectoryName(deep)!], last, false) == DragDropEffects.None);
                    Check("mesmo disco: move", w.PathDragForTrial([pasta], last - 1, false) == DragDropEffects.Move);
                    await Quiet();
                    Photo(w, "caminho-sobre");
                    w.PathDragForTrial([pasta, um], last - 1, true);
                    await Task.Delay(1500);
                    Check("moveu a pasta e o arquivo", Directory.Exists(Path.Combine(root, "Alfa", "Mover")) && File.Exists(Path.Combine(root, "Alfa", "um.txt")) && !Directory.Exists(pasta) && !File.Exists(um));
                    w.PathDragForTrial([dois], last - 2, true, true);
                    await Task.Delay(1500);
                    Check("com Ctrl, copiou", File.Exists(dois) && File.Exists(Path.Combine(root, "dois.txt")));
                    Check("a lista acompanhou", w.Current.View.Items.Length == 1, w.Current.View.Items.Length + " item");
                    w.Close();
                    break;
                }
                case "peso": // peso: o tamanho do que esta escolhido, na barra de baixo, e os discos
                {
                    void Check(string what, bool ok, string more = "") => Say((ok ? "ok    " : "FALHA ") + what + (more == "" ? "" : ": " + more));
                    var root = Path.Combine(_dir, "peso");
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                    var sub = Directory.CreateDirectory(Path.Combine(root, "Pasta", "Dentro")).FullName;
                    Directory.CreateDirectory(Path.Combine(root, "Vazia"));
                    File.WriteAllBytes(Path.Combine(root, "Pasta", "a.bin"), new byte[300 << 10]);
                    File.WriteAllBytes(Path.Combine(sub, "b.bin"), new byte[200 << 10]);
                    File.SetAttributes(Path.Combine(sub, "b.bin"), FileAttributes.Hidden);
                    File.WriteAllBytes(Path.Combine(root, "c.bin"), new byte[100 << 10]);
                    System.IO.Compression.ZipFile.CreateFromDirectory(Path.Combine(root, "Pasta"), Path.Combine(root, "z.zip"), System.IO.Compression.CompressionLevel.Optimal, true);
                    var w = Open(root);
                    await Quiet(900);
                    async Task<string> With(int wait, params string[] names)
                    {
                        var v = w.Current.View;
                        v.SelectNone();
                        foreach (var e in v.Items) e.Selected = names.Contains(e.Name);
                        v.CountForTrial();
                        await Task.Delay(wait);
                        return w.StatusForTrial;
                    }
                    bool Ends(string s, long kb) => s.EndsWith(" · " + Folder.SizeText(kb << 10));
                    string s;
                    Check("um arquivo", Ends(s = await With(50, "c.bin"), 100), s);
                    Check("uma pasta, com o que ha dentro e o oculto", Ends(s = await With(600, "Pasta"), 500), s);
                    Check("pasta e arquivo", Ends(s = await With(600, "Pasta", "c.bin"), 600), s);
                    Check("pasta vazia", Ends(s = await With(600, "Vazia"), 0), s);
                    Check("nada escolhido", !(s = await With(50)).Contains('·'), s);
                    await With(0, "Pasta");
                    Check("trocar no meio nao mistura", Ends(s = await With(700, "c.bin"), 100), s);
                    await With(600, "Pasta");
                    File.WriteAllBytes(Path.Combine(root, "Pasta", "d.bin"), new byte[100 << 10]);
                    File.WriteAllText(Path.Combine(root, "novo.txt"), "x");
                    await Task.Delay(4000);
                    Check("refaz a conta quando a pasta muda", Ends(s = w.StatusForTrial, 600), s);
                    Photo(w, "peso");
                    w.Go(Path.Combine(root, "z.zip"));
                    await Quiet(900);
                    Check("pasta dentro de um zip", Ends(s = await With(600, "Pasta"), 500), s);
                    // Uma busca em que a pasta e um arquivo dela aparecem juntos.
                    var both = Folder.Weigh([new Entry { Name = "Pasta", Path = Path.Combine(root, "Pasta"), IsFolder = true }, new Entry { Name = "b.bin", Path = Path.Combine(sub, "b.bin"), Size = 200 << 10 }], _ => { }, default);
                    Check("nao conta duas vezes", both == 600 << 10, both.ToString());
                    var clock = Stopwatch.StartNew();
                    var big = await Task.Run(() => Folder.Weigh([new Entry { Name = "Windows", Path = Environment.GetFolderPath(Environment.SpecialFolder.Windows), IsFolder = true }], _ => { }, default));
                    Say($"pasta do Windows: {Folder.SizeText(big)} em {clock.ElapsedMilliseconds} ms");
                    w.Go(Folder.Computer);
                    await Quiet(900);
                    var disks = w.Current.View;
                    foreach (var mode in new[] { ViewMode.Icons, ViewMode.Tiles, ViewMode.Content, ViewMode.Details }) { w.LookForTrial(mode); await Quiet(400); disks.Select(0); await Quiet(100); Photo(w, "discos-" + mode); }
                    Check("um disco escolhido", w.StatusForTrial.EndsWith(" · " + Folder.FreeText(disks.Items[0].Free, disks.Items[0].Size)), w.StatusForTrial);
                    foreach (var (by, value) in new (SortBy, Func<Entry, double>)[] { (SortBy.Date, Folder.Used), (SortBy.Kind, e => e.Free), (SortBy.Size, e => e.Size) })
                    {
                        (Settings.Current.Sort, Settings.Current.Descending) = (by, true);
                        w.Current.Resort();
                        var got = w.Current.View.Items.Select(value).ToArray();
                        Check("discos por " + by, got.SequenceEqual(got.OrderDescending()), string.Join(" ", w.Current.View.Items.Select(e => e.Path)));
                    }
                    (Settings.Current.Sort, Settings.Current.Descending) = (SortBy.Name, false);
                    w.Close();
                    break;
                }
                case "tamanho": // a de reserva fecha por ultimo, como ao encerrar
                {
                    void Check(string what, bool ok, string more = "") => Say((ok ? "ok    " : "FALHA ") + what + (more == "" ? "" : ": " + more));
                    var w = Open(_dir);
                    (w.Width, w.Height) = (900, 600);
                    await Quiet(500);
                    w.Close();
                    Browser.Prepare();
                    Application.Current.Windows.OfType<Browser>().First(Browser.IsSpare).Close();
                    Settings.Load(_dir);
                    Check("fechar a de reserva nao muda o tamanho", (Settings.Current.Width, Settings.Current.Height) == (900, 600), $"{Settings.Current.Width} x {Settings.Current.Height}");
                    (Settings.Current.Width, Settings.Current.Height) = (0, 0);
                    Settings.Current.Save(false);
                    Settings.Load(_dir);
                    Check("o zero ja gravado volta ao normal", (Settings.Current.Width, Settings.Current.Height) == (1080, 680), $"{Settings.Current.Width} x {Settings.Current.Height}");
                    break;
                }
                case "macbar":
                {
                    var found = MacBar.Find();
                    Say($"{(found is null ? "FALHA " : "ok    ")}MacBar em {found?.Exe}, versao {found?.Version}; canal aberto: {MacBar.Here}");
                    var w = new SettingsWindow { Left = -9000, Top = -9000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                    w.Show();
                    w.Show(3);
                    foreach (var (folder, name) in new[] { (_dir, "macbar-errada"), (Path.GetDirectoryName(found?.Exe) ?? _dir, "macbar-certa") })
                    {
                        w.ChooseBar(folder);
                        await Quiet(200);
                        Photo(w, name);
                        Say($"      escolher {name}: gravado '{Settings.Current.MacBarFolder}'");
                    }
                    w.Close();
                    break;
                }
                case "clique": // o ponto de cada item da lateral responde como clique ou como barra de titulo?
                {
                    var w = Open(Folder.Computer);
                    await Quiet(1200);
                    var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                    foreach (var (at, p) in w.PointsForTrial()) Say($"clique {at}: {(Native.Send(h, 0x84, 0, (nint)(((int)p.Y & 0xFFFF) << 16 | ((int)p.X & 0xFFFF))) == 1 ? "ok" : "FALHA")}");
                    w.Close();
                    break;
                }
                case "roda":
                {
                    var w = Open(steps[++i]);
                    await Quiet(500);
                    var v = w.Current.View;
                    void Turn(int d) { v.TurnForTrial(d); }
                    var n = 0;
                    while (v.Mode == ViewMode.Icons && n < 40) { Turn(-1); n++; }
                    Say($"roda para baixo: lista depois de {n}; agora: {v.Mode}; icone {Settings.Current.IconSize}");
                    Turn(1);
                    Say($"roda para cima: de novo: {v.Mode}, tamanho {v.IconSize}");
                    w.Close();
                    break;
                }
                case "agrupar":
                {
                    var (path, by, name) = (steps[++i], Enum.Parse<GroupBy>(steps[++i]), steps[++i]);
                    Settings.Current.SetGroup(path, by);
                    Tab.ForgetAll();
                    var w = Open(path);
                    await Quiet(700);
                    var v = w.Current.View;
                    v.Select(0);
                    Say($"{name}: {string.Join(" | ", v.Items.GroupBy(e => e.Group.Title).Select(g => $"{g.Key} {g.Count()}"))}; acerta {v.HitsForTrial()}");
                    await Quiet();
                    Photo(w, name);
                    w.Close();
                    break;
                }
                case "menu":
                {
                    var (path, file) = (steps[++i], steps[++i]);
                    var w = Open(path);
                    await Quiet(700);
                    var v = w.Current.View;
                    var on = file == "-" ? null : v.Items.First(e => e.Name == file);
                    if (on is not null) v.Select(on.Path);
                    var m = w.MenuFor(on);
                    var c = Stopwatch.StartNew();
                    var shell = await ShellMenu.Ask(on is null ? [] : [on.Path], path, on is null, new System.Windows.Interop.WindowInteropHelper(w).Handle, false);
                    Say($"menu {file}: o Windows respondeu em {c.ElapsedMilliseconds} ms, {shell?.Items.Count ?? -1} itens");
                    if (shell is null) { w.Close(); break; }
                    foreach (var x in shell.Items.Where(x => x.Sub != 0).ToList()) { var sub = await shell.Open(x); Say($"  > {x.Text}: {string.Join(", ", sub.Where(y => !y.IsLine).Select(y => y.Text))}"); }
                    Browser.Merge(m, shell);
                    Say("  = " + string.Join(" · ", m.Items.Cast<object>().Select(x => x is System.Windows.Controls.MenuItem t ? t.Header as string ?? ((System.Windows.Controls.TextBlock)t.Header).Text : "—")));
                    if (shell.Items.FirstOrDefault(x => x.Verb == "link") is { } link) { shell.Run(link, 0, 0); await Task.Delay(900); Say("  criou o atalho: " + string.Join(", ", Directory.GetFiles(path, "*.lnk").Select(Path.GetFileName))); }
                    w.Close();
                    break;
                }
                case "fixar": // fixa pelo menu, desafixa e recolhe muitas vezes, com tres janelas abertas
                {
                    var path = steps[++i];
                    var (w, w2, w3) = (Open(path), Open(path), Open(path));
                    await Quiet(900);
                    var v = w.Current.View;
                    var on = v.Items.First(e => e.IsFolder);
                    bool There() => w.SideForTrial().Any(p => p.Item1 == on.Path) && w2.SideForTrial().Any(p => p.Item1 == on.Path);
                    async Task Menu(string text)
                    {
                        v.Select(on.Path);
                        var m = w.MenuFor(on);
                        Browser.Merge(m, await ShellMenu.Ask([on.Path], path, false, new System.Windows.Interop.WindowInteropHelper(w).Handle, false));
                        var all = m.Items.OfType<System.Windows.Controls.MenuItem>().Select(x => (Item: x, Text: x.Header as string ?? ((System.Windows.Controls.TextBlock)x.Header).Text)).ToList();
                        Say("  no menu: " + string.Join(", ", all.Where(x => x.Text.Contains("ixar")).Select(x => x.Text)));
                        all.First(x => x.Text == text).Item.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                        await Task.Delay(500);
                    }
                    var before = There();
                    await Menu("Fixar na barra lateral");
                    Say($"fixar: antes {before}, depois {There()}");
                    await Menu("Desafixar da barra lateral");
                    Say($"desafixar: continua la: {There()}");
                    for (var k = 0; k < 60; k++) { w.ToggleForTrial(k % 2 == 0 ? "Fixados" : "Galeria"); Browser.FillSides(); await Task.Delay(k % 7 * 5); }
                    await Task.Delay(1500);
                    Say($"60 trocas em tres janelas: de pe, {w.SideForTrial().Count} itens na lateral");
                    w.Close(); w2.Close(); w3.Close();
                    break;
                }
                case "fixados":
                {
                    var root = Path.Combine(_dir, "fixados");
                    var all = new[] { "Um", "Dois", "Tres", "Quatro", "Novo" }.Select(n => Directory.CreateDirectory(Path.Combine(root, n)).FullName).ToArray();
                    var file = Path.Combine(root, "nota.txt");
                    File.WriteAllText(file, "x");
                    Settings.Current.Pins = [.. all.Take(4)];
                    string Order() => string.Join(" ", Settings.Current.Pins.Select(Path.GetFileName));
                    void Check(string what, bool ok, string more = "") => Say((ok ? "ok    " : "FALHA ") + what + (more == "" ? "" : ": " + more));
                    var w = Open(root);
                    await Quiet(1500);
                    var r = w.DragForTrial([all[4]], 2, 0.1, false);
                    await Task.Delay(400);
                    Photo(w, "fixar-vao");
                    Check("entre dois abre vao", r == (DragDropEffects.Link, 2), r.ToString());
                    r = w.DragForTrial([all[4]], 1, 0.5, false);
                    Check("em cima de uma pasta, vai para dentro dela", r.Slot == -1 && r.Effects == DragDropEffects.Copy, r.ToString());
                    r = w.DragForTrial([file], 2, 0.1, false);
                    Check("arquivo nao fixa", r.Slot == -1, r.ToString());
                    w.DragForTrial([all[4]], 2, 0.1, true);
                    Check("soltar entre dois", Order() == "Um Dois Novo Tres Quatro", Order());
                    Check("a pasta continua onde estava", Directory.Exists(all[4]));
                    await Task.Delay(400);
                    w.DragForTrial([all[4]], -1, 0.5, true);
                    Check("no titulo, vira a primeira e nao repete", Order() == "Novo Um Dois Tres Quatro", Order());
                    await Task.Delay(400);
                    w.GrabForTrial(0, 3, "");
                    await Task.Delay(300);
                    Photo(w, "fixar-ordem");
                    w.GrabForTrial(0, 3, "solta");
                    Check("arrastar a primeira para a quarta", Order() == "Um Dois Tres Novo Quatro", Order());
                    await Task.Delay(400);
                    w.GrabForTrial(4, 0, "solta");
                    Check("a ultima para o topo", Order() == "Quatro Um Dois Tres Novo", Order());
                    await Task.Delay(400);
                    w.GrabForTrial(4, 0, "desiste");
                    Check("desistir nao muda", Order() == "Quatro Um Dois Tres Novo", Order());
                    await Task.Delay(500);
                    var side = w.SideForTrial().Select(x => x.Item1).Where(x => x.StartsWith(root)).Select(Path.GetFileName);
                    Check("a barra mostra a mesma ordem", string.Join(" ", side) == Order());
                    Settings.Load(_dir);
                    Check("ficou gravado", Order() == "Quatro Um Dois Tres Novo", Order());
                    w.Close();
                    break;
                }
                case "mover": // arquivos saindo, chegando e mudando de ordem, com a animacao parada no meio
                {
                    var root = Path.Combine(_dir, "mover");
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                    var sub = Directory.CreateDirectory(Path.Combine(root, "Destino")).FullName;
                    for (var k = 1; k <= 14; k++) File.WriteAllText(Path.Combine(root, $"arquivo {k}.txt"), new string('x', k * 100));
                    var w = Open(root);
                    await Quiet(900);
                    var v = w.Current.View;
                    v.HoldForTrial(0.45);
                    await ShellApi.Transfer([Path.Combine(root, "arquivo 2.txt"), Path.Combine(root, "arquivo 3.txt")], sub, true, 0);
                    for (var k = 0; k < 60 && v.Items.Length != 13; k++) await Task.Delay(25);
                    await Task.Delay(100);
                    Say($"{(v.Items.Length == 13 ? "ok    " : "FALHA ")}dois saem: {v.MotionForTrial}");
                    Photo(w, "mover-saem");
                    v.HoldForTrial(-1);
                    await Task.Delay(500);
                    Say($"{(v.MotionForTrial.StartsWith("0 deslizam, 0 surgem, 0 somem, 0") ? "ok    " : "FALHA ")}terminou: {v.MotionForTrial}");
                    v.HoldForTrial(0.45);
                    await ShellApi.Transfer([Path.Combine(sub, "arquivo 2.txt")], root, true, 0);
                    for (var k = 0; k < 60 && v.Items.Length != 14; k++) await Task.Delay(25);
                    await Task.Delay(100);
                    Say($"{(v.Items.Length == 14 ? "ok    " : "FALHA ")}um chega: {v.MotionForTrial}");
                    Photo(w, "mover-chega");
                    v.HoldForTrial(-1);
                    await Task.Delay(500);
                    Settings.Current.Animate = false;
                    (Settings.Current.Sort, Settings.Current.Descending) = (SortBy.Size, true);
                    w.Current.Resort();
                    Say($"{(v.MotionForTrial.StartsWith("0 deslizam") ? "ok    " : "FALHA ")}desligada nos Ajustes: {v.MotionForTrial}");
                    Settings.Current.Animate = true;
                    (Settings.Current.Sort, Settings.Current.Descending) = (SortBy.Name, false);
                    w.Current.Resort();
                    Say($"ordenar: {v.MotionForTrial}");
                    var stack = new DragStack([.. v.Items.Skip(1).Take(5)], new(-8000, -8000), 1) { Left = -9000, Top = -9000 };
                    stack.Show();
                    PhotoOf((FrameworkElement)stack.Content, "pilha");
                    var gone = false;
                    stack.Closed += (_, _) => gone = true;
                    stack.End(true);
                    await Task.Delay(500);
                    Say($"{(gone ? "ok    " : "FALHA ")}a pilha some depois de soltar");
                    w.Close();
                    break;
                }
                case "zips":
                {
                    void Check(string what, bool ok, string more = "") => Say((ok ? "ok    " : "FALHA ") + what + (more == "" ? "" : ": " + more));
                    var root = Directory.CreateDirectory(Path.Combine(_dir, "zips")).FullName;
                    var told = "";
                    Working.Told = s => told = s;
                    void Make(string name, params (string Name, string Text)[] all)
                    {
                        using var z = System.IO.Compression.ZipFile.Open(Path.Combine(root, name), System.IO.Compression.ZipArchiveMode.Create);
                        foreach (var (n, t) in all) { var x = z.CreateEntry(n); if (n.EndsWith('/')) continue; using var o = new StreamWriter(x.Open()); o.Write(t); }
                    }
                    Make("varios.zip", ("leia.txt", "oi"), ("fotos/praia/a.txt", "aaa"), ("fotos/b.txt", "bb"), ("vazia/", ""), ("ação.txt", "ç"));
                    Make("um só.zip", ("projeto/x.txt", "x"), ("projeto/sub/y.txt", "yy"));
                    Make("malvado.zip", ("../../fora.txt", "mal"), ("C:/abs.txt", "mal"), ("ok.txt", "ok"));
                    Make("dentro.zip", ("n.txt", "n"));
                    using (var z = System.IO.Compression.ZipFile.Open(Path.Combine(root, "duplo.zip"), System.IO.Compression.ZipArchiveMode.Create)) { using var o = z.CreateEntry("dentro.zip").Open(); using var f = File.OpenRead(Path.Combine(root, "dentro.zip")); f.CopyTo(o); }
                    File.WriteAllText(Path.Combine(root, "quebrado.zip"), "isto nao e um zip");
                    File.WriteAllText(Path.Combine(root, "varios.zip:Zone.Identifier"), "[ZoneTransfer]\r\nZoneId=3\r\n");
                    foreach (var extra in Directory.GetFiles(steps[++i])) File.Copy(extra, Path.Combine(root, Path.GetFileName(extra)), true);
                    var w = Open(root);
                    await Quiet(900);
                    Tab T() => w.Current;
                    string Names() => string.Join(" ", T().View.Items.Select(x => x.Name));
                    async Task Into(string name) { T().View.Select(Path.Combine(T().Path, name)); w.OpenForTrial(); await Quiet(500); }
                    await Into("varios.zip");
                    Check("dois cliques mostram o conteudo", Names() == "fotos vazia ação.txt leia.txt", Names());
                    Photo(w, "zip-raiz");
                    await Into("fotos");
                    Check("pasta de dentro", Names() == "praia b.txt", Names() + " em " + T().Path[root.Length..]);
                    Check("menu dentro do zip abre", w.MenuFor(T().View.Items[0]).Items.OfType<System.Windows.Controls.MenuItem>().Any(m => (m.Header as string) == Tr("Extrair para…")));
                    T().Up(); await Quiet(300);
                    T().Up(); await Quiet(300);
                    Check("subir volta a pasta com o zip escolhido", T().Path == root && T().View.Focused?.Name == "varios.zip", T().Path[root.Length..] + " " + T().View.Focused?.Name);
                    // buscar dentro
                    await T().Go(Path.Combine(root, "varios.zip"));
                    T().Find("a.txt"); await Task.Delay(900);
                    Check("buscar dentro do zip", Names().Contains("a.txt"), Names());
                    T().Find("");
                    // tirar um item
                    var to = Directory.CreateDirectory(Path.Combine(root, "tirados")).FullName;
                    await w.PullTo([Path.Combine(root, "varios.zip", "fotos"), Path.Combine(root, "varios.zip", "leia.txt")], to);
                    Check("extrair so os escolhidos", File.ReadAllText(Path.Combine(to, "fotos", "praia", "a.txt")) == "aaa" && File.Exists(Path.Combine(to, "leia.txt")) && !File.Exists(Path.Combine(to, "ação.txt")));
                    Check("aviso de internet passa junto", File.Exists(Path.Combine(to, "leia.txt:Zone.Identifier")));
                    var drag = new System.Windows.DataObject(new Zips.Carried([Path.Combine(root, "varios.zip", "leia.txt")], () => [Path.Combine(to, "leia.txt")]));
                    Check("arrastar entrega os arquivos", drag.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: 1 } && drag.GetData(Zips.Format) is string[] && drag.GetDataPresent(Zips.Format));
                    await T().Go(root);
                    await w.Unzip([Path.Combine(root, "varios.zip")]);
                    Check("extrair varios: pasta com o nome do zip", File.ReadAllText(Path.Combine(root, "varios", "ação.txt")) == "ç" && Directory.Exists(Path.Combine(root, "varios", "vazia")));
                    await w.Unzip([Path.Combine(root, "um só.zip")]);
                    Check("extrair um so: sai direto", File.Exists(Path.Combine(root, "projeto", "sub", "y.txt")) && !Directory.Exists(Path.Combine(root, "um só")));
                    await w.Unzip([Path.Combine(root, "um só.zip")]);
                    Check("de novo nao substitui", File.Exists(Path.Combine(root, "projeto 2", "x.txt")));
                    await w.Unzip([Path.Combine(root, "malvado.zip")]);
                    Check("caminho malvado fica dentro", !File.Exists(Path.Combine(root, "fora.txt")) && !File.Exists(Path.Combine(_dir, "fora.txt")) && Directory.GetFiles(Path.Combine(root, "malvado"), "*", SearchOption.AllDirectories).Length == 3, string.Join(" ", Directory.GetFiles(Path.Combine(root, "malvado"), "*", SearchOption.AllDirectories).Select(f => f[root.Length..])));
                    await Into("duplo.zip"); await Into("dentro.zip");
                    Check("zip dentro de zip", Names() == "n.txt", Names());
                    await T().Go(root);
                    await Into("quebrado.zip");
                    Check("quebrado avisa", T().Trouble != "", T().Trouble);
                    await w.Unzip([Path.Combine(root, "quebrado.zip")]);
                    Check("extrair quebrado avisa", told != "", told);
                    if (File.Exists(Path.Combine(root, "senha.zip"))) { told = ""; await w.Unzip([Path.Combine(root, "senha.zip")]); Check("com senha avisa", told.Contains("senha"), told); }
                    if (File.Exists(Path.Combine(root, "dos.zip"))) { await T().Go(Path.Combine(root, "dos.zip")); Check("nomes antigos com acento", Names() == "ação.txt", Names()); }
                    if (File.Exists(Path.Combine(root, "grande.zip")))
                    {
                        var c = Stopwatch.StartNew();
                        await T().Go(Path.Combine(root, "grande.zip"));
                        Say($"abrir zip de {T().View.Items.Length} itens: {c.ElapsedMilliseconds} ms");
                        Photo(w, "zip-grande");
                        c.Restart(); var going = w.Unzip([Path.Combine(root, "grande.zip")]);
                        await Task.Delay(1800);
                        if (Application.Current.Windows.OfType<Working>().FirstOrDefault() is { } bar) Photo(bar, "zip-progresso"); else Say("FALHA sem barra de progresso");
                        await going;
                        Say($"extrair: {c.ElapsedMilliseconds} ms");
                    }
                    using (var stop = new CancellationTokenSource())
                    {
                        stop.Cancel();
                        var gone = false;
                        try { Zips.ExtractAll(Path.Combine(root, "varios.zip"), root, null, stop.Token); } catch (OperationCanceledException) { gone = true; }
                        Check("cancelar nao deixa restos", gone && !Directory.Exists(Path.Combine(root, "varios 2")) && Directory.GetDirectories(root, ".macfiles-*").Length == 0);
                    }
                    Working.Told = null;
                    w.Close();
                    break;
                }
                case "fluidez":
                {
                    var w = Open(steps[++i]);
                    await Quiet(900);
                    var v = w.Current.View;
                    foreach (var mode in Enum.GetValues<ViewMode>())
                    {
                        v.Mode = Settings.Current.Mode = mode;
                        await Quiet();
                        Settings.Current.Descending ^= true;
                        var c = Stopwatch.StartNew();
                        w.Current.Resort();
                        var start = c.Elapsed.TotalMilliseconds;
                        var frames = new List<double>();
                        for (var k = 1; k <= 60; k++) { v.HoldForTrial(k / 61.0); c.Restart(); v.UpdateLayout(); frames.Add(c.Elapsed.TotalMilliseconds); }
                        Say($"{mode}, {v.Items.Length} itens: ordenar e preparar {start:0.0} ms, {v.MotionForTrial}; quadro medio {frames.Average():0.00} ms, pior {frames.Max():0.00} ms");
                        v.HoldForTrial(-1);
                        await Task.Delay(400);
                    }
                    w.Close();
                    break;
                }
                case "dock": // com o MacBar de prova aberto ou nao
                {
                    var w = Open(steps[++i]);
                    await Quiet(600);
                    Say($"MacBar aberto: {MacBar.Here}");
                    foreach (var on in w.Current.View.Items.Append(null))
                        Say($"  {on?.Name ?? "(fundo)"}: {string.Join(", ", w.MenuFor(on).Items.OfType<System.Windows.Controls.MenuItem>().Select(m => (string)m.Header).Where(h => h.Contains("Dock")))}");
                    if (MacBar.Here) MacBar.Pin([.. w.Current.View.Items.Where(MacBar.CanPin).Select(e => e.Path)]);
                    await Task.Delay(1200);
                    w.Close();
                    break;
                }
                case "abas":
                {
                    var (path, name) = (steps[++i], steps[++i]);
                    var w = Open(path);
                    w.AddTab(Folder.Computer);
                    await Quiet(600);
                    Photo(w, name);
                    w.Close();
                    break;
                }
                case "escolher":
                {
                    var (path, name) = (steps[++i], steps[++i]);
                    var w = Open(path, new Picker { Kind = Pick.Open, Filters = [("Arquivos de imagem (*.png;*.jpg)", ["*.png", "*.jpg"])], Original = () => { } });
                    await Quiet(600);
                    if (w.Current.View.Items.Length > 0) w.Current.View.Select(w.Current.View.Items.Length - 1);
                    await Quiet();
                    Photo(w, name);
                    w.Close();
                    break;
                }
                case "operar": await Operate(); break;
                case "memoria": // memoria <muitos> <fotos> <programa|placa>
                {
                    var (many, photos, how) = (steps[++i], steps[++i], steps[++i]);
                    if (how == "programa") System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                    async Task Note(string what, bool settle = true)
                    {
                        if (settle) await Quiet(500);
                        using var me = Process.GetCurrentProcess();
                        var (n, bytes) = Pictures.HeldForTrial();
                        Say($"{what,-34} privada {me.PrivateMemorySize64 >> 20,4}  em uso {me.WorkingSet64 >> 20,4}  .NET {GC.GetGCMemoryInfo().TotalCommittedBytes >> 20,4} (vivo {GC.GetTotalMemory(false) >> 20,4})  imagens {n,4} = {bytes >> 20,4} MB");
                    }
                    await Note("app sem janela");
                    var w = Open(Folder.Computer);
                    await Note("janela em Este computador");
                    var v = w.Current.View;
                    v.IconSize = 69;
                    async Task Roll() { for (double y = 0; y <= v.Reach; y += v.ActualHeight * 0.9) { v.ScrollTo(y); v.UpdateLayout(); await Task.Delay(8); if (Pictures.Pending > 60) await Quiet(20); } }
                    await w.Current.Go(many); await Note("pasta de 10 mil");
                    await Roll(); await Note("  rolada inteira");
                    await w.Current.Go(photos); await Roll(); await Note("600 fotos, icone 69");
                    v.IconSize = 160; await Quiet(); await Roll(); await Note("600 fotos, icone 160");
                    v.IconSize = 256; await Quiet(); await Roll(); await Note("600 fotos, icone 256");
                    await w.Current.Go(Folder.Computer); await Task.Delay(1000); await Note("de volta ao computador");
                    w.Close(); w = null!; v = null!;
                    Pictures.Drop(); Lean.Soon();
                    await Task.Delay(15000);
                    await Note("fechada, 15 s depois", false);
                    break;
                }
                case "sobra": // sobra <pasta> <menu|janelas|usadas|nada>: o que fica depois de fechar
                {
                    var (folder, how) = (steps[++i], steps[++i]);
                    void Note(string what)
                    {
                        using var me = Process.GetCurrentProcess();
                        Say($"{how,-8} {what,-22} privada {me.PrivateMemorySize64 >> 20,4}  em uso {me.WorkingSet64 >> 20,4}  .NET {GC.GetGCMemoryInfo().TotalCommittedBytes >> 20,4} (vivo {GC.GetTotalMemory(false) >> 20,4})  threads {me.Threads.Count}  handles {me.HandleCount}  modulos {me.Modules.Count}  video {OfVideo()}");
                    }
                    var had = Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Select(m => m.ModuleName).ToHashSet();
                    var w = Open(folder); await Quiet(800); Note("janela");
                    if (how == "menu")
                        for (var k = 0; k < 6; k++)
                        {
                            var file = w.Current.View.Items[k].Path;
                            var m = await ShellMenu.Ask([file], folder, false, new System.Windows.Interop.WindowInteropHelper(w).Handle, false);
                            await Task.Delay(150); m?.Drop();
                            if (k is 0 or 5) Note("menu " + (k + 1));
                        }
                    if (how is "rolar" or "zoom")
                    {
                        var v = w.Current.View;
                        v.IconSize = how == "zoom" ? 200 : 69;
                        for (var turn = 0; turn < 2; turn++) { for (double y = 0; y <= v.Reach; y += Math.Max(50, v.ActualHeight * 0.8)) { v.ScrollTo(y); v.UpdateLayout(); await Quiet(20); } Note("rolada " + (turn + 1)); }
                        var (n, bytes) = Pictures.HeldForTrial(); Say($"  imagens {n} = {bytes >> 20} MB");
                        v = null!;
                    }
                    if (how == "janelas")
                        for (var k = 0; k < 12; k++) { var x = Open(folder); await Task.Delay(350); x.Close(); if (k is 0 or 5 or 11) Note("aberta e fechada " + (k + 1)); }
                    if (how == "usadas")
                        for (var k = 0; k < 12; k++) { Browser.Prepare(); await Task.Delay(150); var x = Browser.Take(folder); (x.Left, x.Top, x.ShowActivated) = (-9000, -9000, false); x.Show(); await Task.Delay(300); x.Close(); if (k is 0 or 5 or 11) Note("de reserva " + (k + 1)); }
                    if (how is "fotos" or "video")
                    {
                        foreach (var e in w.Current.View.Items.Where(e => (e.Extension == ".mp4") == (how == "video")).Take(6).ToList())
                        {
                            var peek = new Peek(w) { ShowActivated = false }; peek.Show(e); await Task.Delay(1500); Note("espiando"); peek.Close();
                        }
                    }
                    if (how == "busca") { w.Current.Find("dll"); await Task.Delay(6000); Note("busca, " + w.Current.View.Items.Length); await w.Current.Go(Folder.Computer); }
                    if (how.StartsWith("real"))
                    {
                        Browser.Prepare(); await Task.Delay(300);
                        (w.Width, w.Height) = (2300, 1300); var v = w.Current.View;
                        foreach (var size in new[] { 69.0, 256, 120 }) { v.IconSize = size; for (var k = 0; k < 14; k++) { v.ScrollTo(v.Offset + 900, true); await Task.Delay(120); } Settings.Current.Descending ^= true; w.Current.Resort(); await Task.Delay(400); }
                        v = null!; Note("usada");
                    }
                    if (how is "grande" or "tudo") { (w.Width, w.Height) = (2400, 1340); await Quiet(600); w.Current.View.ScrollTo(400, true); await Task.Delay(600); Note("janela grande"); }
                    if (how is "tudo") { ShellMenu.Warm(0); await Task.Delay(2500); Note("com o menu"); }
                    w.Close(); w = null!;
                    Pictures.Drop(); Lean.Soon();
                    if (how is "reserva" or "tudo") Browser.Prepare();
                    await Task.Delay(15000);
                    Note("fechada, 15 s");
                    if (how.StartsWith("real"))
                        for (var k = 0; k < 3; k++)
                        {
                            Browser.Prepare(); await Task.Delay(700);
                            var c = Stopwatch.StartNew(); var drawn = new TaskCompletionSource();
                            var x = Browser.Take(folder); (x.Left, x.Top, x.ShowActivated) = (-9000, -9000, false); x.ContentRendered += (_, _) => drawn.TrySetResult(); x.Show(); await drawn.Task;
                            Note($"reaberta em {c.ElapsedMilliseconds} ms"); await Task.Delay(500); x.Close(); Browser.Prepare();
                        }
                    if (how is "grande") { var c = Stopwatch.StartNew(); w = Open(folder); await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); Note($"reaberta em {c.ElapsedMilliseconds} ms"); await Task.Delay(800); Note("  depois"); w.Close(); }
                    if (how is "menu" or "rolar") Say("  carregou: " + string.Join(", ", Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Where(m => !had.Contains(m.ModuleName) && !m.FileName.StartsWith(@"C:\WINDOWS\", StringComparison.OrdinalIgnoreCase) && !m.FileName.Contains("dotnet")).Select(m => $"{m.ModuleName} {m.ModuleMemorySize >> 20}MB")));
                    break;
                }
                case "alvo": // obedece ao medidor externo: "ir|pasta", "abrir|pasta", "fechar", "fim"
                {
                    Browser.Prepare();
                    var made = new List<Browser>();
                    var over = new TaskCompletionSource();
                    _ = Task.Run(async () =>
                    {
                        while (!over.Task.IsCompleted)
                        {
                            using var s = new System.IO.Pipes.NamedPipeServerStream("MacFiles.Medida", System.IO.Pipes.PipeDirection.In);
                            s.WaitForConnection();
                            var ask = Stopwatch.StartNew();
                            var text = new StreamReader(s).ReadToEnd();
                            var got = ask.ElapsedMilliseconds;
                            await Application.Current.Dispatcher.InvokeAsync(() =>
                            {
                                var (what, path) = text.Split('|') is { Length: 2 } p ? (p[0], p[1]) : (text, "");
                                if (what == "ir") made[^1].Go(path);
                                else if (what == "abrir")
                                {
                                    var c = Stopwatch.StartNew();
                                    var x = Browser.Take(path);
                                    var taken = c.ElapsedMilliseconds;
                                    (x.WindowStartupLocation, x.Left, x.Top, x.Width, x.Height, x.ShowActivated) = (WindowStartupLocation.Manual, -9000, -9000, 1280, 800, false);
                                    x.ShowInTaskbar = false;
                                    var sized = c.ElapsedMilliseconds;
                                    made.Add(x); x.ContentRendered += (_, _) => Say($"  desenhada {c.ElapsedMilliseconds}"); x.Show();
                                    Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(x).Handle, out var at);
                                    Say($"abrir: leu {got}, atendeu {ask.ElapsedMilliseconds - c.ElapsedMilliseconds}; pega {taken}, tamanho {sized}, mostra {c.ElapsedMilliseconds} ms, em {at.Left},{at.Top}");
                                    x.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Browser.Prepare);
                                }
                                else if (what == "fechar") { made[^1].Close(); made.RemoveAt(made.Count - 1); if (made.Count == 0) { Pictures.Drop(); Lean.Soon(); } }
                                else if (what == "fim") over.TrySetResult();
                            });
                        }
                    });
                    await over.Task;
                    break;
                }
                case "medir": await Measure(steps[++i]); break;
            }
    }

    /// <summary>Copiar, duplicar, mover, renomear, lixeira, busca e aviso de mudanca, em uma pasta so do teste.</summary>
    static async Task Operate()
    {
        var root = Path.Combine(_dir, "operar");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        string a = Path.Combine(root, "a"), b = Path.Combine(root, "b");
        Directory.CreateDirectory(a); Directory.CreateDirectory(b);
        foreach (var n in new[] { "foto 10.txt", "foto 2.txt", "Ação.txt" }) File.WriteAllText(Path.Combine(a, n), n);
        void Check(string what, bool ok) => Say((ok ? "ok    " : "FALHA ") + what);
        Check("ordem natural", Order(a) is "Ação.txt|foto 2.txt|foto 10.txt");
        string Order(string p) { var r = Folder.Read(p, false); Folder.Sort(r, SortBy.Name, false); return string.Join("|", r.Select(e => e.Name)); }
        await ShellApi.Transfer([Path.Combine(a, "foto 2.txt")], b, false, 0);
        Check("copiar", File.Exists(Path.Combine(b, "foto 2.txt")) && File.Exists(Path.Combine(a, "foto 2.txt")));
        await ShellApi.Transfer([Path.Combine(a, "foto 2.txt")], a, false, 0);
        Check("duplicar", Directory.GetFiles(a).Length == 4);
        await ShellApi.Transfer([Path.Combine(a, "foto 10.txt")], b, true, 0);
        Check("mover", File.Exists(Path.Combine(b, "foto 10.txt")) && !File.Exists(Path.Combine(a, "foto 10.txt")));
        await ShellApi.Rename(Path.Combine(b, "foto 10.txt"), "novo nome.txt", 0);
        Check("renomear", File.Exists(Path.Combine(b, "novo nome.txt")));
        await ShellApi.Delete([Path.Combine(b, "novo nome.txt")], false, 0);
        Check("lixeira", !File.Exists(Path.Combine(b, "novo nome.txt")));
        var w = Open(root);
        await Quiet(400);
        Directory.CreateDirectory(Path.Combine(root, "c"));
        await Task.Delay(600);
        Check("aviso de pasta nova", w.Current.View.Items.Length == 3);
        w.Current.Find("foto 2");
        await Task.Delay(900);
        Check("busca nas subpastas: " + string.Join(", ", w.Current.View.Items.Select(e => Path.GetRelativePath(root, e.Path))), w.Current.View.Items.Length == 3);
        w.Current.Find("");
        await Task.Delay(400);
        Check("busca limpa", w.Current.View.Items.Length == 3 && !w.Current.View.ShowWhere);
        await w.Current.Go(a); w.Current.Back(); await Task.Delay(200);
        Check("voltar", w.Current.Path == root);
        w.Close();
    }

    static async Task Measure(string path)
    {
        double Best(Action a) { var best = double.MaxValue; for (var k = 0; k < 5; k++) { var c = Stopwatch.StartNew(); a(); best = Math.Min(best, c.Elapsed.TotalMilliseconds); } return best; }
        Entry[] items = [];
        var read = Best(() => items = Folder.Read(path, false));
        var sort = Best(() => { foreach (var e in items) e.Key = null; Folder.Sort(items, SortBy.Name, false); });
        Say($"medir {path}: {items.Length} itens, ler {read:0.0} ms, ordenar {sort:0.0} ms");
        for (var k = 0; k < 4; k++)
        {
            var c = Stopwatch.StartNew();
            var drawn = new TaskCompletionSource();
            var w = Open(path);
            w.ContentRendered += (_, _) => drawn.TrySetResult();
            await drawn.Task;
            var shown = c.Elapsed.TotalMilliseconds;
            while (w.Current.View.Items.Length == 0 && c.ElapsedMilliseconds < 5000) await Task.Delay(1);
            var filled = c.Elapsed.TotalMilliseconds;
            Say($"  janela {k + 1}: na tela {shown:0} ms, com a lista {filled:0} ms");
            if (k == 3)
            {
                await Quiet();
                var v = w.Current.View;
                var frames = Stopwatch.StartNew();
                for (var j = 0; j < 120; j++) { v.ScrollTo(j * 137 % Math.Max(1, v.Reach)); v.UpdateLayout(); }
                Say($"  desenhar um quadro da rolagem: {frames.Elapsed.TotalMilliseconds / 120:0.00} ms");
            }
            w.Close();
            await Task.Delay(100);
        }
        using var me = Process.GetCurrentProcess();
        Say($"  memoria: {me.PrivateMemorySize64 / 1048576} MB privados");
    }
}
