using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;

namespace Glimp;

public sealed class MonitorShot
{
    public required string Device { get; init; }
    public required Int32Rect Bounds { get; init; }   // fysieke pixels in het virtuele scherm
    public required double Scale { get; init; }        // 1.0 = 96 dpi
    public required BitmapSource Image { get; init; }  // Bgr32, 96 dpi-metadata, fysieke grootte
}

public static class ScreenCapture
{
    public static List<(IntPtr handle, string device, Int32Rect bounds, double scale)> Monitors()
    {
        var list = new List<(IntPtr, string, Int32Rect, double)>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, ref Native.RECT r, IntPtr d) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            Native.GetMonitorInfo(h, ref info);
            double scale = 1.0;
            try { if (Native.GetDpiForMonitor(h, 0, out var dx, out _) == 0) scale = dx / 96.0; } catch { }
            var b = info.rcMonitor;
            list.Add((h, info.szDevice ?? "", new Int32Rect(b.Left, b.Top, b.Width, b.Height), scale));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static List<MonitorShot> CaptureAll()
    {
        var shots = new List<MonitorShot>();
        foreach (var (_, device, bounds, scale) in Monitors())
            shots.Add(new MonitorShot { Device = device, Bounds = bounds, Scale = scale, Image = Capture(bounds) });
        return shots;
    }

    public static BitmapSource Capture(Int32Rect r)
    {
        using var bmp = new Drawing.Bitmap(r.Width, r.Height, DrawingImaging.PixelFormat.Format32bppRgb);
        using (var g = Drawing.Graphics.FromImage(bmp))
            g.CopyFromScreen(r.X, r.Y, 0, 0, new Drawing.Size(r.Width, r.Height), Drawing.CopyPixelOperation.SourceCopy);
        return ToBitmapSource(bmp);
    }

    public static BitmapSource ToBitmapSource(Drawing.Bitmap bmp)
    {
        var data = bmp.LockBits(new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), DrawingImaging.ImageLockMode.ReadOnly, DrawingImaging.PixelFormat.Format32bppRgb);
        try
        {
            var src = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * bmp.Height, data.Stride);
            src.Freeze();
            return src;
        }
        finally { bmp.UnlockBits(data); }
    }
}

/// <summary>Zoekt zichtbare vensters onder de cursor zodat je met één klik een venster kunt vastleggen.</summary>
public static class WindowFinder
{
    public static List<Int32Rect> VisibleWindows()
    {
        var result = new List<Int32Rect>();
        uint ownPid = (uint)Compat.ProcessId;
        var cls = new StringBuilder(256);
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == ownPid) return true;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;
            long ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
            if ((ex & Native.WS_EX_TRANSPARENT) != 0) return true;
            cls.Clear(); Native.GetClassName(h, cls, 256);
            var c = cls.ToString();
            if (c is "Progman" or "WorkerW") return true;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.RECT r, Marshal.SizeOf<Native.RECT>()) != 0)
                Native.GetWindowRect(h, out r);
            if (r.Width < 8 || r.Height < 8) return true;
            result.Add(new Int32Rect(r.Left, r.Top, r.Width, r.Height));
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
