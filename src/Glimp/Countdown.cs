using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Glimp;

/// <summary>
/// Teller rechtsonder ("Vastleggen over 3…") voor vertraagde opname. Neemt geen focus, zodat een
/// geopend menu of tooltip blijft staan. Klikken annuleert. Verdwijnt ruim vóór de opname.
/// </summary>
public sealed class Countdown : Window
{
    private static Countdown? _current;
    private readonly TextBlock _text = new() { Foreground = Brushes.White, FontSize = 13, FontFamily = new FontFamily("Segoe UI"), VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _left;
    private bool _cancelled;

    public static void Run(int seconds, Action then)
    {
        if (_current != null) return; // al bezig
        _current = new Countdown(seconds, then);
        _current.Show();
    }

    private Countdown(int seconds, Action then)
    {
        _left = seconds;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000;
        Focusable = false;
        Cursor = Cursors.Hand;
        ToolTip = L.T("countdown.cancel");

        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x2B, 0x2B, 0x2B)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(14, 10, 16, 10),
            Margin = new Thickness(8),
            Child = _text,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.35 },
        };
        UpdateText();

        MouseLeftButtonUp += (_, _) => { _cancelled = true; Finish(); };
        Loaded += (_, _) => Position();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Position, DispatcherPriority.Loaded);

        _timer.Tick += (_, _) =>
        {
            _left--;
            if (_left > 0) { UpdateText(); return; }
            Finish();
            if (_cancelled) return;
            // Eerst laten verdwijnen (DWM tekent het venster nog even), daarna pas de opname.
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            wait.Tick += (_, _) => { wait.Stop(); if (!_cancelled) then(); };
            wait.Start();
        };
        _timer.Start();
    }

    /// <summary>Lopende teller stoppen zonder opname (bijv. omdat er al gewoon wordt vastgelegd).</summary>
    public static void Cancel()
    {
        var c = _current;
        if (c == null) return;
        c._cancelled = true;
        c.Finish();
    }

    private void UpdateText() => _text.Text = L.F("countdown", _left);

    private void Finish()
    {
        _timer.Stop();
        if (_current == this) _current = null;
        Close();
    }

    private void Position()
    {
        Native.GetCursorPos(out var pt);
        var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y)).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, wa.Right - w - 8, wa.Bottom - h - 8, 0, 0, 0x0001 | Native.SWP_NOACTIVATE);
    }
}
