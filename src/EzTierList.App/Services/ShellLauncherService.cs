using System.Diagnostics;

namespace EzTierList.App.Services;

public sealed class ShellLauncherService
{
    public bool OpenFile(string? filePath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            error = "The attached file could not be found on disk.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(filePath)
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            error = $"Could not open file: {ex.Message}";
            return false;
        }
    }

    public bool OpenFolder(string? folderPath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            error = "Folder path is empty.";
            return false;
        }

        try
        {
            Directory.CreateDirectory(folderPath);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"")
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            error = $"Could not open folder: {ex.Message}";
            return false;
        }
    }

    public bool RevealInExplorer(string? filePath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            error = "The file could not be found on disk.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            error = $"Could not reveal file in Explorer: {ex.Message}";
            return false;
        }
    }
}
