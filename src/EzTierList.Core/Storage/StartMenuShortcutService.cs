using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace EzTierList.Core.Storage;

public sealed class StartMenuShortcutService
{
    public string ShortcutPath { get; }

    public StartMenuShortcutService(string? shortcutPath = null) =>
        ShortcutPath = !string.IsNullOrWhiteSpace(shortcutPath)
            ? Path.GetFullPath(shortcutPath)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ez-tierlist.lnk");

    public bool Exists() => File.Exists(ShortcutPath);

    public bool Create(string targetExePath, string? workingDirectory, string? iconPath, string? description, out string? error)
    {
        error = null;
        if (!OperatingSystem.IsWindows()) { error = "Start Menu shortcuts are only supported on Windows."; return false; }
        if (string.IsNullOrWhiteSpace(targetExePath)) { error = "Target executable path is empty."; return false; }

        object? linkObj = null;
        try
        {
            if (Path.GetDirectoryName(ShortcutPath) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            linkObj = new ShellLinkCoClass();
            var link = (IShellLinkW)linkObj;
            link.SetPath(targetExePath);
            link.SetWorkingDirectory(workingDirectory ?? Path.GetDirectoryName(targetExePath) ?? "");
            link.SetDescription(description ?? "ez-tierlist");
            if (!string.IsNullOrWhiteSpace(iconPath)) link.SetIconLocation(iconPath, 0);
            ((IPersistFile)linkObj).Save(ShortcutPath, false);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
        finally { if (linkObj is not null && Marshal.IsComObject(linkObj)) Marshal.FinalReleaseComObject(linkObj); }
    }

    public bool Remove(out string? error)
    {
        error = null;
        try
        {
            if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    public string? TryReadTargetPath()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(ShortcutPath)) return null;
        object? linkObj = null;
        try
        {
            linkObj = new ShellLinkCoClass();
            ((IPersistFile)linkObj).Load(ShortcutPath, 0);
            var sb = new StringBuilder(1024);
            ((IShellLinkW)linkObj).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
            return sb.Length > 0 ? sb.ToString() : null;
        }
        catch { return null; }
        finally { if (linkObj is not null && Marshal.IsComObject(linkObj)) Marshal.FinalReleaseComObject(linkObj); }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkCoClass { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
