using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Glimp;

public enum CaptureKind { Region, Fullscreen, RepeatLast, Ocr }

/// <summary>Eén vastlegmoment: een overlay per monitor, gecoördineerd.</summary>
public sealed class CaptureSession
{
    public static CaptureSession? Current { get; private set; }

    /// <summary>Een opname is geopend / gesloten (o.a. voor de test in het welkomstscherm).</summary>
    public static event Action? Started, Ended;

    private readonly Settings _settings;
    private readonly List<OverlayWindow> _overlays = new();
    private bool _closed;
    public bool IsClosed => _closed;

    private CaptureSession(Settings settings) { _settings = settings; }

    public static void Start(CaptureKind kind, Settings settings)
    {
        Countdown.Cancel(); // gewoon vastleggen tijdens een aftelling: aftelling vervalt
        if (Current != null) { Current.Focus(); return; }
        var s = new CaptureSession(settings);
        Current = s;
        try { s.Open(kind); Started?.Invoke(); }
        catch (Exception ex)
        {
            s.Close();
            MessageBox.Show(L.F("err.capture", ex.Message), AppInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Gebied vastleggen na een paar seconden (voor menu's, tooltips en hover-effecten). Klik op de teller annuleert.</summary>
    public static void StartDelayed(Settings settings)
    {
        if (Current != null) { Current.Focus(); return; }
        Countdown.Run(Compat.Clamp(settings.DelaySeconds, 1, 30), () => Start(CaptureKind.Region, settings));
    }

    /// <summary>Programma dat voorop stond bij het vastleggen, voor {app} in de bestandsnaam.</summary>
    public string? AppName { get; private set; }

    private void Open(CaptureKind kind)
    {
        var windows = _settings.DetectWindows && kind != CaptureKind.Fullscreen ? WindowFinder.VisibleWindows() : new List<Int32Rect>();
        var shots = ScreenCapture.CaptureAll();
        AppName = ForegroundApp.Detect(); // na de opname: geen vertraging vóór het vastleggen
        var mode = kind == CaptureKind.Ocr ? OverlayMode.Ocr : OverlayMode.Edit;
        foreach (var shot in shots)
        {
            var o = new OverlayWindow(this, shot, mode, _settings, windows);
            _overlays.Add(o);
            o.Show();
        }

        var target = OverlayUnderCursor();
        Focus(target);

        // Na de layout-pas weten we de echte DIP-afmetingen.
        target.Dispatcher.BeginInvoke(() =>
        {
            if (_closed) return;
            switch (kind)
            {
                case CaptureKind.Fullscreen:
                    target.SelectAll();
                    break;
                case CaptureKind.RepeatLast when _settings.LastRegion is { Length: 4 } r:
                    var o = _overlays.FirstOrDefault(x => x.Shot.Device == _settings.LastRegionDevice) ?? target;
                    int w = Math.Min(r[2], o.Shot.Bounds.Width), h = Math.Min(r[3], o.Shot.Bounds.Height);
                    int x = Compat.Clamp(r[0] - o.Shot.Bounds.X, 0, o.Shot.Bounds.Width - w);
                    int y = Compat.Clamp(r[1] - o.Shot.Bounds.Y, 0, o.Shot.Bounds.Height - h);
                    o.SelectPhysical(new Int32Rect(x, y, w, h));
                    if (o != target) Focus(o);
                    break;
                default:
                    foreach (var ov in _overlays) ov.UpdateHoverFromCursor();
                    break;
            }
        }, DispatcherPriority.Loaded);
    }

    private OverlayWindow OverlayUnderCursor()
    {
        Native.GetCursorPos(out var pt);
        return _overlays.FirstOrDefault(o =>
            pt.X >= o.Shot.Bounds.X && pt.X < o.Shot.Bounds.X + o.Shot.Bounds.Width &&
            pt.Y >= o.Shot.Bounds.Y && pt.Y < o.Shot.Bounds.Y + o.Shot.Bounds.Height) ?? _overlays[0];
    }

    private void Focus(OverlayWindow? o = null)
    {
        o ??= OverlayUnderCursor();
        // Windows staat alleen het voorgrondproces toe een venster te activeren;
        // een (onschuldige) gesimuleerde toets maakt ons dat proces.
        Native.SendMaskKey();
        var hwnd = new WindowInteropHelper(o).Handle;
        Native.SetForegroundWindow(hwnd);
        o.Activate();
        o.Focus();
    }

    public void SelectionStarting(OverlayWindow owner)
    {
        foreach (var o in _overlays) if (o != owner) o.Reset();
    }

    public void RememberRegion(OverlayWindow o, Int32Rect local)
    {
        _settings.LastRegionDevice = o.Shot.Device;
        _settings.LastRegion = new[] { o.Shot.Bounds.X + local.X, o.Shot.Bounds.Y + local.Y, local.Width, local.Height };
    }

    public void SetTopmost(bool topmost)
    {
        foreach (var o in _overlays) o.Topmost = topmost;
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        foreach (var o in _overlays) o.Close();
        _overlays.Clear();
        _settings.Save();
        if (Current == this) Current = null;
        Ended?.Invoke();
        // Schermafbeeldingen van alle monitoren direct vrijgeven (belangrijk op RDS met veel gebruikers).
        Application.Current.Dispatcher.BeginInvoke(() => { GC.Collect(); GC.WaitForPendingFinalizers(); }, DispatcherPriority.ApplicationIdle);
    }
}
