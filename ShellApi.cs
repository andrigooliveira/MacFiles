using System.Collections.Specialized;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MacFiles;

/// <summary>O que so o Windows sabe fazer com arquivos: miniaturas, copiar com progresso, lixeira, menu dos outros programas.</summary>
static unsafe class ShellApi
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO { public nint Icon; public int Index; public uint Attributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Kind; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int Type, Width, Height, Stride; public ushort Planes, Bits; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int Size, Width, Height; public ushort Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; public int Extra; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHELLEXECUTEINFO { public int Size; public uint Mask; public nint Owner; public string? Verb, File, Parameters, Directory; public int Show; public nint Instance, IdList; public string? Class; public nint Key; public uint HotKey; public nint Icon, Process; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out nint bitmap); }

    /// <summary>O tipo importa: o motor de copia espera esta interface, e nao um objeto qualquer.</summary>
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(nint b, nint h, nint i, nint o); }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(nint sink, out uint cookie); void Unadvise(uint cookie); void SetOperationFlags(uint flags);
        void SetProgressMessage(nint m); void SetProgressDialog(nint d); void SetProperties(nint p); void SetOwnerWindow(nint h);
        void ApplyPropertiesToItem(nint i); void ApplyPropertiesToItems(nint i);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, nint sink); void RenameItems(nint i, nint n);
        void MoveItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, nint sink); void MoveItems(nint i, nint t);
        void CopyItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, nint sink); void CopyItems(nint i, nint t);
        void DeleteItem(IShellItem item, nint sink); void DeleteItems(nint i);
        void NewItem(nint folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, nint template, nint sink);
        [PreserveSig] int PerformOperations(); void GetAnyOperationsAborted(out int aborted);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfoW(string path, uint attributes, ref SHFILEINFO info, int size, uint flags);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint bind, in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    [DllImport("shell32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteExW(ref SHELLEXECUTEINFO info);
    [DllImport("gdi32")] static extern int GetObjectW(nint h, int size, out BITMAP b);
    [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32")] static extern bool DeleteObject(nint h);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("uxtheme", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);

    static readonly Guid ShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe"), Factory = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>Os menus do Windows seguem o tema dele.</summary>
    public static void DarkMenus() { try { SetPreferredAppMode(1); } catch (EntryPointNotFoundException) { } }

    public static string KindOf(string ext)
    {
        var info = new SHFILEINFO();
        SHGetFileInfoW("x" + ext, 0x80, ref info, Marshal.SizeOf<SHFILEINFO>(), 0x400 | 0x10);
        return info.Kind ?? "";
    }

    /// <summary>"Documentos" em vez de "Documents".</summary>
    public static string? DisplayName(string path)
    {
        var info = new SHFILEINFO();
        return SHGetFileInfoW(path, 0, ref info, Marshal.SizeOf<SHFILEINFO>(), 0x200) != 0 && info.Name is { Length: > 0 } n ? n : null;
    }

    /// <summary>Miniatura ou icone, pronto para o WPF. Chamar fora da tela, em uma linha STA.</summary>
    public static BitmapSource? Image(string path, int size, bool iconOnly, bool cachedOnly = false)
    {
        if (SHCreateItemFromParsingName(path, 0, Factory, out var o) != 0 || o is not IShellItemImageFactory f) return null;
        try
        {
            const int bigger = 1, icon = 4, thumbnail = 8, cache = 0x10;
            if (f.GetImage(new() { W = size, H = size }, iconOnly ? icon : cachedOnly ? thumbnail | cache | bigger : thumbnail | bigger, out var h) != 0 && (!iconOnly || f.GetImage(new() { W = size, H = size }, 0, out h) != 0)) return null;
            try { return Convert(h); }
            finally { DeleteObject(h); }
        }
        finally { Marshal.FinalReleaseComObject(o); }
    }

    public static BitmapSource? Convert(nint h)
    {
        if (GetObjectW(h, sizeof(BITMAP), out var b) == 0) return null;
        var info = new BITMAPINFOHEADER { Size = 40, Width = b.Width, Height = -Math.Abs(b.Height), Planes = 1, Bits = 32 };
        var bits = new byte[b.Width * Math.Abs(b.Height) * 4];
        var dc = GetDC(0);
        GetDIBits(dc, h, 0, (uint)Math.Abs(b.Height), bits, ref info, 0);
        ReleaseDC(0, dc);
        var alpha = false;
        for (var i = 3; i < bits.Length && !alpha; i += 4) alpha = bits[i] != 0;
        var image = BitmapSource.Create(b.Width, Math.Abs(b.Height), 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bits, b.Width * 4);
        image.Freeze();
        return image;
    }

    // ---- Abrir ----

    public static bool Execute(string path, string? verb = null, nint owner = 0)
    {
        const uint invokeIdList = 0xC, noAsync = 0x100;
        var info = new SHELLEXECUTEINFO { Size = Marshal.SizeOf<SHELLEXECUTEINFO>(), Mask = verb is null ? noAsync : invokeIdList, Verb = verb, File = path, Directory = Path.GetDirectoryName(path), Show = 1, Owner = owner };
        return ShellExecuteExW(ref info);
    }

    // ---- Copiar, mover, renomear e apagar: o mesmo motor do Explorer, com progresso e perguntas dele ----

    static IShellItem? Item(string path) => SHCreateItemFromParsingName(path, 0, ShellItem, out var o) == 0 ? (IShellItem?)o : null;

    static Task<bool> Operate(nint owner, uint flags, Action<IFileOperation> fill)
    {
        var done = new TaskCompletionSource<bool>();
        var t = new Thread(() =>
        {
            try
            {
                var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
                op.SetOperationFlags(flags);
                op.SetOwnerWindow(owner);
                fill(op);
                var ok = op.PerformOperations() == 0;
                op.GetAnyOperationsAborted(out var aborted);
                done.SetResult(ok && aborted == 0);
            }
            catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException) { done.SetResult(false); }
        }) { IsBackground = false }; // sair do app nao interrompe uma copia
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    const uint AllowUndo = 0x40, NoConfirmFolder = 0x200, RenameOnCollision = 0x8, AddUndo = 0x20000000, Recycle = 0x80000, WantNuke = 0x4000;

    public static Task<bool> Transfer(IReadOnlyList<string> paths, string folder, bool move, nint owner)
    {
        // Copiar para a mesma pasta duplica com outro nome.
        var same = !move && paths.All(p => string.Equals(Path.GetDirectoryName(p), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        return Operate(owner, AllowUndo | NoConfirmFolder | AddUndo | (same ? RenameOnCollision : 0), op =>
        {
            var to = Item(folder) ?? throw new IOException();
            foreach (var p in paths)
                if (Item(p) is { } i) { if (move) op.MoveItem(i, to, null, 0); else op.CopyItem(i, to, null, 0); }
        });
    }

    public static Task<bool> Rename(string path, string name, nint owner) => Operate(owner, AllowUndo | AddUndo, op => op.RenameItem(Item(path) ?? throw new IOException(), name, 0));

    /// <summary>Para a lixeira ou, com forever, de vez: nesse caso o Windows sempre pergunta.</summary>
    public static Task<bool> Delete(IReadOnlyList<string> paths, bool forever, nint owner) => Operate(owner, forever ? 0 : AllowUndo | Recycle | AddUndo | WantNuke, op =>
    {
        foreach (var p in paths) if (Item(p) is { } i) op.DeleteItem(i, 0);
    });

    // ---- Area de transferencia ----

    public static DataObject Pack(IEnumerable<string> paths, bool cut)
    {
        var list = new StringCollection();
        list.AddRange([.. paths]);
        var data = new DataObject();
        data.SetFileDropList(list);
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
        return data;
    }

    public static bool WasCut(IDataObject data) => data.GetData("Preferred DropEffect") is MemoryStream m && m.Length >= 4 && (m.ToArray()[0] & 2) != 0;

    // ---- Atalhos ----

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW { [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int size, nint data, uint flags); }

    /// <summary>Para onde o atalho leva; vazio se nao for um arquivo ou pasta.</summary>
    public static string TargetOf(string link)
    {
        var shell = new CShellLink();
        try
        {
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Load(link, 0);
            var path = new System.Text.StringBuilder(1024);
            return ((IShellLinkW)shell).GetPath(path, path.Capacity, 0, 0) == 0 ? Environment.ExpandEnvironmentVariables(path.ToString()) : "";
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { return ""; } // atalho estragado
        finally { Marshal.ReleaseComObject(shell); }
    }
}
