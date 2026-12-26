using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacFiles;

/// <summary>
/// O menu do Windows para um arquivo ou pasta, com o que os outros programas puseram nele, lido para aparecer dentro do nosso.
/// Vive em uma linha so dele: um programa lento atrasa as opcoes dele, e nao a janela.
/// </summary>
sealed class ShellMenu
{
    public sealed record Item(string Text, uint Id, string Verb, ImageSource? Icon, bool Enabled, bool Checked, nint Sub, int Index) { public bool IsLine => Text == ""; }

    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    unsafe interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(nint id, uint type, nint reserved, char* name, uint max);
    }
    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2
    {
        void Q(nint a, uint b, uint c, uint d, uint e); void I(nint a); void G(nint a, uint b, nint c, nint d, uint e);
        [PreserveSig] int HandleMenuMsg(int msg, nint w, nint l);
    }
    [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray { [PreserveSig] int BindToHandler(nint bind, in Guid handler, in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object? found); }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { [PreserveSig] int BindToHandler(nint bind, in Guid handler, in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object? found); }
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(nint h, nint b, nint n, nint e, nint p, nint a); void EnumObjects(nint h, int f, nint e); void BindToObject(nint p, nint b, nint i, nint o); void BindToStorage(nint p, nint b, nint i, nint o);
        void CompareIDs(nint l, nint a, nint b); [PreserveSig] int CreateViewObject(nint owner, in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object? view);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CMINVOKECOMMANDINFOEX { public int Size; public uint Mask; public nint Owner, Verb, Parameters, Directory; public int Show; public uint HotKey; public nint Icon, Title, VerbW, ParametersW, DirectoryW, TitleW; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct MENUITEMINFO { public int Size; public uint Mask, Type, State, Id; public nint Sub, On, Off, Data; public char* Text; public int Length; public nint Bitmap; }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, nint bind, out nint pidl, uint ask, out uint got);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint bind, in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    [DllImport("shell32")] static extern unsafe int SHCreateShellItemArrayFromIDLists(uint count, nint* ids, out IShellItemArray? array);
    [DllImport("ole32")] static extern void CoTaskMemFree(nint p);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32")] static extern bool DestroyMenu(nint m);
    [DllImport("user32")] static extern int GetMenuItemCount(nint m);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern unsafe bool GetMenuItemInfoW(nint m, uint i, bool byPosition, ref MENUITEMINFO info);

    static readonly Guid MenuId = new("000214e4-0000-0000-c000-000000000046"), FolderId = new("000214E6-0000-0000-C000-000000000046"), ItemId = new("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
        AsMenu = new("3981e225-f559-11d3-8e3a-00c04f6837d5"), AsFolder = new("3981e224-f559-11d3-8e3a-00c04f6837d5");
    static Dispatcher? _thread;

    readonly IContextMenu _menu;
    readonly nint _popup, _owner;
    readonly string _folder;
    public List<Item> Items { get; private set; } = [];

    ShellMenu(IContextMenu menu, nint popup, nint owner, string folder) => (_menu, _popup, _owner, _folder) = (menu, popup, owner, folder);

    static Dispatcher Own()
    {
        if (_thread is { } d) return d;
        using var ready = new ManualResetEventSlim();
        var t = new Thread(() => { _thread = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "Menu do Windows" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        ready.Wait();
        return _thread!;
    }

    static bool _warm;
    /// <summary>A primeira vez carrega os programas que puseram algo no menu, e demora: feita logo que uma janela abre.</summary>
    public static async void Warm(nint owner)
    {
        if (_warm) return;
        _warm = true;
        await Task.Delay(500);
        (await Ask([Environment.ProcessPath!], AppContext.BaseDirectory, false, owner, false))?.Drop();
    }

    /// <summary>O menu dos itens ou, com background, o do fundo da pasta. null se o Windows nao respondeu.</summary>
    public static async Task<ShellMenu?> Ask(IReadOnlyList<string> paths, string folder, bool background, nint owner, bool extended)
    {
        var thread = Own();
        var ask = thread.InvokeAsync(() =>
        {
            try { return Build(paths, folder, background, owner, extended); }
            catch (Exception e) when (e is COMException or InvalidCastException or IOException or UnauthorizedAccessException) { return null; }
        }).Task;
        if (await Task.WhenAny(ask, Task.Delay(6000)) == ask) return await ask;
        if (_thread == thread) _thread = null; // algum programa travou: os proximos menus comecam em outra linha
        return null;
    }

    static unsafe ShellMenu? Build(IReadOnlyList<string> paths, string folder, bool background, nint owner, bool extended)
    {
        object? found = null;
        if (background)
        {
            if (SHCreateItemFromParsingName(folder, 0, ItemId, out var o) != 0 || ((IShellItem)o!).BindToHandler(0, AsFolder, FolderId, out var f) != 0) return null;
            if (((IShellFolder)f!).CreateViewObject(owner, MenuId, out found) != 0) return null;
        }
        else
        {
            var ids = new List<nint>();
            try
            {
                foreach (var p in paths) if (SHParseDisplayName(p, 0, out var id, 0, out _) == 0) ids.Add(id);
                if (ids.Count == 0) return null;
                fixed (nint* all = ids.ToArray())
                    if (SHCreateShellItemArrayFromIDLists((uint)ids.Count, all, out var array) != 0 || array!.BindToHandler(0, AsMenu, MenuId, out found) != 0) return null;
            }
            finally { foreach (var id in ids) CoTaskMemFree(id); }
        }
        if (found is not IContextMenu menu) return null;
        var popup = CreatePopupMenu();
        const uint canRename = 0x10, noDefault = 0x20, ofItem = 0x80, more = 0x100;
        if (menu.QueryContextMenu(popup, 0, 1, 0x7FFF, (background ? noDefault : canRename | ofItem) | (extended ? more : 0)) < 0) { DestroyMenu(popup); return null; }
        var m = new ShellMenu(menu, popup, owner, folder);
        m.Items = m.Read(popup, true);
        return m;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint LoadLibraryExW(string file, nint zero, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern unsafe int LoadStringW(nint module, uint id, char* text, int most);
    static string? _openWith;
    /// <summary>Como o Windows escreve "Abrir com", na lingua dele, que pode nao ser a do app.</summary>
    public static unsafe string OpenWith
    {
        get
        {
            if (_openWith is not null) return _openWith;
            var text = stackalloc char[200];
            var length = LoadStringW(LoadLibraryExW("shell32.dll", 0, 0x800 | 0x2), 5377, text, 200);
            return _openWith = length > 0 ? Clean(new(text, 0, length)).TrimEnd('.', '…', ' ') : Tr("Abrir com");
        }
    }

    /// <summary>Tira a letra de atalho. Em chines, japones e coreano ela vem entre parenteses: "開く(&O)".</summary>
    static string Clean(string text) => Regex.Replace(text, @"\s?\(&\w\)", "").Replace("&&", "\u0001").Replace("&", "").Replace('\u0001', '&').Trim();

    unsafe List<Item> Read(nint menu, bool verbs)
    {
        const int most = 512;
        var list = new List<Item>();
        var text = stackalloc char[most];
        for (var i = 0; i < GetMenuItemCount(menu); i++)
        {
            text[0] = '\0';
            var info = new MENUITEMINFO { Size = sizeof(MENUITEMINFO), Mask = 0x1 | 0x2 | 0x4 | 0x40 | 0x80 | 0x100, Text = text, Length = most };
            if (!GetMenuItemInfoW(menu, (uint)i, true, ref info)) continue;
            if ((info.Type & 0x800) != 0) { if (list.Count > 0 && !list[^1].IsLine) list.Add(new("", 0, "", null, false, false, 0, i)); continue; }
            var name = Clean(new string(text).Split('\t')[0]);
            if (name == "") continue; // desenhado pelo proprio programa, sem texto
            ImageSource? icon = null;
            if (info.Bitmap is > 11 or < -1) icon = ShellApi.Convert(info.Bitmap);
            list.Add(new(name, info.Id, verbs ? VerbOf(info) : "", icon, (info.State & 3) == 0, (info.State & 8) != 0, info.Sub, i));
        }
        while (list.Count > 0 && list[^1].IsLine) list.RemoveAt(list.Count - 1);
        return list;
    }

    unsafe string VerbOf(in MENUITEMINFO info)
    {
        if (info.Id is 0 or > 0x7FFF) return "";
        var name = stackalloc char[128];
        name[0] = '\0';
        try { return _menu.GetCommandString((nint)(info.Id - 1), 4, 0, name, 127) == 0 ? new string(name).ToLowerInvariant() : ""; }
        catch (Exception e) when (e is COMException or NotImplementedException or ArgumentException or InvalidCastException or IOException) { return ""; }
    }

    /// <summary>Os itens de um submenu, que so sao montados quando ele abre.</summary>
    public Task<List<Item>> Open(Item item) => Own().InvokeAsync(() =>
    {
        try { if (_menu is IContextMenu2 two) two.HandleMenuMsg(0x117, item.Sub, item.Index); }
        catch (Exception e) when (e is COMException or InvalidCastException or NotImplementedException) { }
        return Read(item.Sub, false);
    }).Task;

    public void Run(Item item, int x, int y) => Own().BeginInvoke(() =>
    {
        var where = Marshal.StringToCoTaskMemUni(_folder);
        try
        {
            var id = (nint)(item.Id - 1);
            var info = new CMINVOKECOMMANDINFOEX { Size = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(), Mask = 0x4000 | 0x20000000, Owner = _owner, Verb = id, VerbW = id, DirectoryW = where, Show = 1, X = x, Y = y };
            _menu.InvokeCommand(ref info);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or NotImplementedException or IOException or UnauthorizedAccessException or ArgumentException) { }
        finally { Marshal.FreeCoTaskMem(where); }
    });

    /// <summary>Depois que o menu fecha e a escolha, se houve, ja rodou.</summary>
    public void Drop() => Own().BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
    {
        DestroyMenu(_popup);
        Marshal.FinalReleaseComObject(_menu); // cada programa do menu so solta o que e dele aqui
    });
}
