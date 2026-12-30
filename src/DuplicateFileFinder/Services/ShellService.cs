using System.Diagnostics;
using System.IO;

namespace DuplicateFileFinder.Services;

/// <summary>Opens files and folders with the Windows shell.</summary>
public static class ShellService
{
    public static void OpenFile(string path)
    {
        _ = TryOpenFile(path);
    }

    public static bool TryOpenFile(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            return Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }) is not null;
        }
        catch
        {
            // No associated application or the file vanished.
            return false;
        }
    }

    public static void OpenFileLocation(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{path}\"", UseShellExecute = true });
                return;
            }

            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"\"{folder}\"", UseShellExecute = true });
            }
        }
        catch
        {
            // Explorer could not be started.
        }
    }

    public static void OpenFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"\"{folder}\"", UseShellExecute = true });
        }
        catch
        {
            // ignored
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // ignored
        }
    }
}
