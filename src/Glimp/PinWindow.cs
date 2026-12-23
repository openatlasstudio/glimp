using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glimp;

/// <summary>Knipsel dat altijd bovenop blijft liggen. Slepen = verplaatsen, scrollen = zoomen,
/// Ctrl+scrollen = doorzichtigheid, dubbelklik of Esc = sluiten.</summary>
public sealed class PinWindow : Window
{
    private readonly BitmapSource _img;
    private readonly Point _physicalPos;
    private readonly Image _image;
    private double _zoom = 1.0;

    private readonly string? _app;

    public PinWindow(BitmapSource img, Point physicalPos, string? app = null)
    {
        _app = app;
        _img = img; _physicalPos = physicalPos;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000;
        Title = AppInfo.DisplayName + " – " + L.T("pin.title");
        Background = Theme.Accent;

        _image = new Image { Source = img, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Content = new Border { BorderBrush = Theme.Accent, BorderThickness = new Thickness(1), Child = _image };
        ApplySize();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, (int)_physicalPos.X - 1, (int)_physicalPos.Y - 1, 0, 0, 0x0001 /*NOSIZE*/ | Native.SWP_NOACTIVATE);
        };
        DpiChanged += (_, _) => ApplySize();

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { Close(); return; }
            try { DragMove(); } catch { }
        };
        MouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                Opacity = Compat.Clamp(Opacity + (e.Delta > 0 ? 0.1 : -0.1), 0.2, 1.0);
            else
            {
                _zoom = Compat.Clamp(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), 0.1, 8);
                ApplySize();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) CopyImage();
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) SaveImage();
            else if (e.Key == Key.D0 && Keyboard.Modifiers == ModifierKeys.Control) { _zoom = 1; ApplySize(); }
        };

        var menu = new ContextMenu();
        void Item(string header, Action a) { var mi = new MenuItem { Header = header }; mi.Click += (_, _) => a(); menu.Items.Add(mi); }
        string ctrl = L.T("key.ctrl");
        Item($"{L.T("pin.copy")}\t{ctrl}+C", CopyImage);
        Item($"{L.T("pin.save")}\t{ctrl}+S", SaveImage);
        Item(L.T("pin.print"), () =>
        {
            try { ImageActions.Print(_img); }
            catch (Exception ex) { MessageBox.Show(L.F("err.print", ex.Message), AppInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning); }
        });
        menu.Items.Add(new Separator());
        Item($"{L.T("pin.actual")}\t{ctrl}+0", () => { _zoom = 1; ApplySize(); Opacity = 1; });
        menu.Items.Add(new Separator());
        Item($"{L.T("pin.close")}\tEsc", Close);
        ContextMenu = menu;
        ToolTip = L.T("pin.tip");
        ToolTipService.SetInitialShowDelay(this, 1500);
    }

    private void ApplySize()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        _image.Width = _img.PixelWidth / dpi.DpiScaleX * _zoom;
        _image.Height = _img.PixelHeight / dpi.DpiScaleY * _zoom;
    }

    private void CopyImage()
    {
        bool ok = ImageActions.Copy(_img);
        Toast.Show(L.T(ok ? "toast.copied" : "toast.busy"), ok);
    }

    private void SaveImage()
    {
        try
        {
            var path = ImageActions.Save(_img, App.Settings, this, _app);
            if (path != null) Toast.Show(L.F("toast.saved", System.IO.Path.GetFileName(path)), true, path);
        }
        catch (Exception ex) { MessageBox.Show(this, L.F("err.save", ex.Message), AppInfo.DisplayName); }
    }
}
