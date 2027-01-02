using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace EzTierList.Core.Storage;

public sealed class StartMenuShortcutService(string? shortcutPath = null) {
    public string ShortcutPath { get; } = !string.IsNullOrWhiteSpace(shortcutPath) ? Path.GetFullPath(shortcutPath) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ez-tierlist.lnk");
    public bool Exists() => File.Exists(ShortcutPath);

    public bool Create(string targetExe, string? workDir, string? iconPath, string? desc, out string? error) {
        error = null;
        if (!OperatingSystem.IsWindows()) { error = "Start Menu shortcuts are only supported on Windows."; return false; }
        if (string.IsNullOrWhiteSpace(targetExe)) { error = "Target executable path is empty."; return false; }
        try {
            if (Path.GetDirectoryName(ShortcutPath) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            WithShellLink((link, file) => { link.SetPath(targetExe); link.SetWorkingDirectory(workDir ?? Path.GetDirectoryName(targetExe) ?? ""); link.SetDescription(desc ?? "ez-tierlist"); if (!string.IsNullOrWhiteSpace(iconPath)) link.SetIconLocation(iconPath, 0); file.Save(ShortcutPath, false); });
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    public bool Remove(out string? error) { error = null; try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); return true; } catch (Exception ex) { error = ex.Message; return false; } }

    public string? TryReadTargetPath() {
        if (!OperatingSystem.IsWindows() || !File.Exists(ShortcutPath)) return null;
        try { string? res = null; WithShellLink((l, f) => { f.Load(ShortcutPath, 0); var sb = new StringBuilder(1024); l.GetPath(sb, sb.Capacity, IntPtr.Zero, 0); res = sb.Length > 0 ? sb.ToString() : null; }); return res; }
        catch { return null; }
    }

    [SupportedOSPlatform("windows")]
    private static void WithShellLink(Action<IShellLinkW, IPersistFile> act) { object? o = null; try { o = new ShellLinkCoClass(); act((IShellLinkW)o, (IPersistFile)o); } finally { if (o is not null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o); } }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLinkCoClass { }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr pfd, uint fl); void GetIDList(out IntPtr p); void SetIDList(IntPtr p);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder n, int cch); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string n);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder d, int cch); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string d);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder a, int cch); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string a);
        void GetHotkey(out short h); void SetHotkey(short h); void GetShowCmd(out int s); void SetShowCmd(int s);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder p, int cch, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string p, int i);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string p, uint r); void Resolve(IntPtr h, uint f); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string f);
    }
}
