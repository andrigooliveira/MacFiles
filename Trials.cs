using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacFiles;

/// <summary>Fotos e medidas para os testes, com as janelas fora da tela.</summary>
static class Trials
{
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
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, r);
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
                case "grade": Settings.Current.Grid = true; break;
                case "lista": Settings.Current.Grid = false; break;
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
                case "ajustes":
                {
                    var w = new SettingsWindow { Left = -9000, Top = -9000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                    w.Show();
                    for (var k = 0; k < w.Count; k++) { w.Show(k); await Quiet(150); Photo(w, "ajustes-" + k); }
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
                    while (v.Grid && n < 40) { Turn(-1); n++; }
                    Say($"roda para baixo: lista depois de {n}; lista: {!v.Grid}; icone {Settings.Current.IconSize}");
                    Turn(1);
                    Say($"roda para cima: icones de novo: {v.Grid}, tamanho {v.IconSize}");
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
