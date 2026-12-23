using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Glimp;

/// <summary>
/// Naam van het programma dat voorop stond toen de schermafbeelding werd gemaakt (bijv. "Outlook"),
/// voor de plaatshouder {app} in de bestandsnaam. Geeft null voor het bureaublad, de taakbalk en Glimp zelf.
/// </summary>
public static class ForegroundApp
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);

    /// <summary>Pad van de exe; werkt ook voor programma's die als beheerder draaien (beperkte querytoegang).</summary>
    private static string? ImagePath(uint pid)
    {
        var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024); int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    private static readonly string[] ShellClasses =
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow",
    };

    public static string? Detect()
    {
        try
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return null;
            var cls = new StringBuilder(256);
            GetClassName(h, cls, cls.Capacity);
            if (ShellClasses.Contains(cls.ToString())) return null;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0 || pid == (uint)Compat.ProcessId) return null;

            var path = ImagePath(pid);
            if (path == null) return null;
            string exe = Path.GetFileNameWithoutExtension(path);
            string? name = null;
            if (exe.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                // Store-apps: het hostproces zegt niets, de venstertitel wel (bijv. "Rekenmachine").
                var title = new StringBuilder(256);
                GetWindowText(h, title, title.Capacity);
                name = title.ToString();
            }
            else
            {
                try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
                if (string.IsNullOrWhiteSpace(name)) name = exe;
            }
            return Clean(name);
        }
        catch { return null; }
    }

    /// <summary>"Microsoft Outlook" → "Outlook"; ongeldige tekens voor bestandsnamen eruit; maximaal 40 tekens.</summary>
    public static string? Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var s = name!.Trim();
        foreach (var prefix in new[] { "Microsoft® Office ", "Microsoft Office ", "Microsoft® ", "Microsoft " })
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && s.Length > prefix.Length) { s = s.Substring(prefix.Length); break; }
        var invalid = Path.GetInvalidFileNameChars();
        s = new string(s.Where(c => !invalid.Contains(c)).ToArray()).Trim(' ', '.');
        if (s.Length > 40) s = s.Substring(0, 40).Trim();
        return s.Length == 0 ? null : s;
    }
}
