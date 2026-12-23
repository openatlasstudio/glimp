using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Glimp;

/// <summary>Korte melding rechtsonder op de monitor met de muis. Klikken op een "opgeslagen"-melding opent de map.</summary>
public sealed class Toast : Window
{
    private static Toast? _current;

    public static void Show(string message, bool success, string? filePath = null)
    {
        // Foutmeldingen altijd tonen, ook als meldingen uit staan (anders denkt men dat kopiëren gelukt is).
        if (!App.Settings.ShowNotifications && success) return;
        _current?.Close();
        _current = new Toast(message, success, filePath);
        _current.Show();
    }

    private Toast(string message, bool success, string? filePath)
    {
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

        var icon = new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 10, 0),
            Background = success ? new SolidColorBrush(Color.FromRgb(0x43, 0xA0, 0x47)) : new SolidColorBrush(Color.FromRgb(0xE5, 0x8E, 0x26)),
            Child = new TextBlock { Text = success ? "✓" : "!", Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = message, Foreground = Brushes.White, FontSize = 13, FontFamily = new FontFamily("Segoe UI"), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis });
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x2B, 0x2B, 0x2B)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(14, 10, 16, 10),
            Margin = new Thickness(8),
            Child = row,
            Cursor = filePath != null ? Cursors.Hand : Cursors.Arrow,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.35 },
        };
        if (filePath != null)
        {
            ToolTip = L.T("toast.openFolder");
            MouseLeftButtonUp += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"") { UseShellExecute = true }); } catch { }
                Close();
            };
        }

        Loaded += (_, _) => Position();
        // Naar een monitor met een andere schaal verplaatst: WPF past de grootte aan, dus opnieuw plaatsen.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Position, DispatcherPriority.Loaded);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(filePath != null ? 3500 : 1800) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
            fade.Completed += (_, _) => Close();
            BeginAnimation(OpacityProperty, fade);
        };
        timer.Start();
        Closed += (_, _) => { if (_current == this) _current = null; };
    }

    private void Position()
    {
        // Werkgebied van de monitor waar de muis staat, in fysieke pixels.
        Native.GetCursorPos(out var pt);
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
        var wa = screen.WorkingArea;
        var hwnd = new WindowInteropHelper(this).Handle;
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, wa.Right - w - 8, wa.Bottom - h - 8, 0, 0, 0x0001 | Native.SWP_NOACTIVATE);
    }
}
