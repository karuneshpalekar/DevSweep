using System.Diagnostics;
using DevSweep.Core.Health.Security;
using Windows.ApplicationModel.DataTransfer;

namespace DevSweep.App.Toolkit;

/// <summary>Explorer and the clipboard. Nothing here changes files.</summary>
internal static class Shell
{
    /// <summary>Opens File Explorer with the item selected (or its folder when it is gone).</summary>
    public static void Reveal(string path)
    {
        try
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var start = new ProcessStartInfo(Path.Join(windows, "explorer.exe")) { UseShellExecute = false };
            if (File.Exists(path) || Directory.Exists(path))
            {
                start.ArgumentList.Add("/select," + path);
            }
            else if (Path.GetDirectoryName(path) is { } parent && Directory.Exists(parent))
            {
                start.ArgumentList.Add(parent);
            }
            else
            {
                return;
            }

            using Process? process = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Explorer could not be started; nothing else to do.
        }
    }

    /// <summary>Opens a folder in File Explorer.</summary>
    public static void OpenFolder(string path)
    {
        try
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var start = new ProcessStartInfo(Path.Join(windows, "explorer.exe")) { UseShellExecute = false };
            start.ArgumentList.Add(path);
            using Process? process = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Explorer could not be started; nothing else to do.
        }
    }

    /// <summary>Opens a web address (http or https only) in the default browser.</summary>
    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
        {
            return;
        }

        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No browser could be started; nothing else to do.
        }
    }

    /// <summary>
    /// Opens a Settings or Windows Security page (<c>ms-settings:</c>, <c>windowsdefender:</c>) or Windows' User Account Control
    /// settings, for the person to change something there. Only links on DevSweep's own list are opened.
    /// </summary>
    public static void OpenSettings(string link)
    {
        if (!PcProtections.IsSettingsLink(link))
        {
            return;
        }

        try
        {
            ProcessStartInfo start = string.Equals(link, PcProtections.UacSettings, StringComparison.OrdinalIgnoreCase)
                ? new ProcessStartInfo(Path.Join(Environment.SystemDirectory, link)) { UseShellExecute = true }
                : new ProcessStartInfo(link) { UseShellExecute = true };
            using Process? process = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The page could not be opened; nothing else to do.
        }
    }

    public static void Copy(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }
}
