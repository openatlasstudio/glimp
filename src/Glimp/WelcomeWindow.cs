using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Glimp;

/// <summary>
/// Welkomstscherm bij de eerste start, in drie stappen:
/// 1. sneltoets kiezen (of PrtScn houden), 2. korte test met een echte opname, 3. de belangrijkste functies.
/// De test laat vanzelf zien of de toets aankomt (bijv. in Extern bureaublad of met een speciaal toetsenbord);
/// zo niet, dan wijst het scherm op een andere toets. Beheerders slaan het over met "WelcomeDone": true in defaults.json.
/// </summary>
public sealed class WelcomeWindow : Window
{
    private static WelcomeWindow? _open;

    private readonly App _app;
    private readonly Settings _s;
    private readonly ContentControl _body = new();
    private readonly TextBlock _stepText;
    private readonly Button _primary, _secondary;
    private int _step;
    private Button? _recordBtn;
    private bool _recording, _arrived;
    private DispatcherTimer? _waitTimer;
    private FrameworkElement? _notArrived;

    public static void ShowOnce(App app)
    {
        if (_open != null) { _open.Activate(); return; }
        _open = new WelcomeWindow(app);
        _open.Show();
        _open.Activate();
    }

    private WelcomeWindow(App app)
    {
        _app = app;
        _s = App.Settings;
        Title = L.F("wel.windowTitle", AppInfo.DisplayName);
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Res<Brush>("Page");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/glimp.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Icon = decoder.Frames.FirstOrDefault(f => f.PixelWidth == 32) ?? decoder.Frames[0];

        // Kop: icoon, titel, stap x van 3
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var icon = new Image { Width = 40, Height = 40, Source = decoder.Frames.OrderBy(f => f.PixelWidth).Last() };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        head.Children.Add(icon);
        var titles = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = L.F("wel.title", AppInfo.DisplayName), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Res<Brush>("Ink") });
        _stepText = new TextBlock { Style = Res<Style>("Hint"), FontSize = 12.5 };
        titles.Children.Add(_stepText);
        head.Children.Add(titles);

        var card = new Border { Style = Res<Style>("Card"), Padding = new Thickness(20, 18, 20, 18), Child = _body };

        _primary = new Button { Style = Res<Style>("PrimaryButton"), IsDefault = true };
        _primary.Click += (_, _) => Next();
        _secondary = new Button { Style = Res<Style>("GhostButton") };
        _secondary.Click += (_, _) => Back();
        var foot = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(_primary, Dock.Right);
        foot.Children.Add(_primary);
        foot.Children.Add(_secondary);
        var footer = new Border
        {
            Background = Brushes.White, BorderBrush = Res<Brush>("Line"), BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 12, 24, 12), Child = foot,
        };

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var main = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        main.Children.Add(head);
        main.Children.Add(card);
        root.Children.Add(main);
        Content = root;

        CaptureSession.Started += OnCaptureStarted;
        CaptureSession.Ended += OnCaptureEnded;
        Deactivated += (_, _) => StopRecording();
        Closed += (_, _) =>
        {
            StopRecording();
            _waitTimer?.Stop();
            CaptureSession.Started -= OnCaptureStarted;
            CaptureSession.Ended -= OnCaptureEnded;
            _s.WelcomeDone = true;
            _s.Save();
            _open = null;
        };

        ShowStep(1);
    }

    private T Res<T>(string key) => (T)Application.Current.FindResource(key);

    // ---------------------------------------------------------------- stappen

    private void ShowStep(int step)
    {
        StopRecording();
        _waitTimer?.Stop();
        _step = step;
        _stepText.Text = L.F("wel.step", step, 3);
        var panel = new StackPanel();
        switch (step)
        {
            case 1:
                panel.Children.Add(Heading(L.T("wel.s1.title")));
                panel.Children.Add(Para(L.T("wel.s1.text")));
                _recordBtn = new Button { Style = Res<Style>("HotkeyButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 12), MinHeight = 40, ToolTip = L.T("set.hkTip") };
                _recordBtn.Click += (_, _) => StartRecording();
                SetKeycaps(_recordBtn, _s.HotkeyRegion);
                panel.Children.Add(_recordBtn);
                panel.Children.Add(Para(L.T("wel.s1.special"), muted: true));
                _primary.Content = L.T("wel.next");
                _secondary.Content = L.T("wel.skip");
                _secondary.Visibility = Visibility.Visible;
                break;

            case 2:
                _arrived = false;
                panel.Children.Add(Heading(L.T("wel.s2.title")));
                var press = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res<Brush>("Ink"), Margin = new Thickness(0, 0, 0, 10) };
                press.Inlines.Add(new Run(L.T("wel.s2.press") + " "));
                press.Inlines.Add(new InlineUIContainer(Keycaps(_s.HotkeyRegion)) { BaselineAlignment = BaselineAlignment.Center });
                panel.Children.Add(press);
                panel.Children.Add(Para(L.T("wel.s2.then")));
                var waiting = new TextBlock { Text = L.T("wel.s2.waiting"), Foreground = Res<Brush>("Accent"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) };
                panel.Children.Add(waiting);
                _notArrived = Para(L.T("wel.s2.nothing"), muted: true);
                _notArrived.Margin = new Thickness(0, 10, 0, 0);
                _notArrived.Visibility = Visibility.Collapsed;
                panel.Children.Add(_notArrived);
                _primary.Content = L.T("wel.skipTest");
                _secondary.Content = L.T("wel.back");
                _secondary.Visibility = Visibility.Visible;
                // Na 10 seconden zonder opname: uitleggen dat de toets misschien niet aankomt.
                _waitTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                _waitTimer.Tick += (_, _) => { _waitTimer!.Stop(); if (!_arrived && _notArrived != null) _notArrived.Visibility = Visibility.Visible; };
                _waitTimer.Start();
                break;

            case 3:
                panel.Children.Add(Heading(L.T(_arrived ? "wel.s3.titleOk" : "wel.s3.title")));
                var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                string hk = _s.HotkeyRegion.IsEmpty ? L.T("wel.s3.trayKey") : _s.HotkeyRegion.ToString();
                var rows = new[]
                {
                    (hk, L.T("wel.s3.select")),
                    (L.T("wel.s3.toolsKey"), L.T("wel.s3.tools")),
                    ($"{L.T("key.shift")}+X", L.T("wel.s3.privacy")),
                    ($"Enter · {L.T("key.ctrl")}+C", L.T("wel.s3.copy")),
                    (L.T("wel.s3.dragKey"), L.T("wel.s3.drag")),
                    (L.T("wel.s3.trayKey"), L.T("wel.s3.tray")),
                };
                for (int i = 0; i < rows.Length; i++)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var k = new TextBlock { Text = rows[i].Item1, FontWeight = FontWeights.SemiBold, Foreground = Res<Brush>("Ink"), Margin = new Thickness(0, 4, 16, 4) };
                    var v = new TextBlock { Text = rows[i].Item2, Foreground = Res<Brush>("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
                    Grid.SetRow(k, i); Grid.SetRow(v, i); Grid.SetColumn(v, 1);
                    grid.Children.Add(k); grid.Children.Add(v);
                }
                panel.Children.Add(grid);
                panel.Children.Add(Para(L.T("wel.s3.later"), muted: true, top: 12));
                _primary.Content = L.T("wel.start");
                _secondary.Visibility = Visibility.Collapsed;
                break;
        }
        _body.Content = panel;
    }

    private void Next()
    {
        if (_step == 1) ShowStep(_s.HotkeyRegion.IsEmpty ? 3 : 2);
        else if (_step == 2) ShowStep(3);
        else Close();
    }

    private void Back()
    {
        if (_step == 1) Close();          // overslaan
        else ShowStep(_step - 1);
    }

    // ---------------------------------------------------------------- test

    private void OnCaptureStarted()
    {
        if (_step != 2) return;
        _arrived = true;
        _waitTimer?.Stop();
    }

    private void OnCaptureEnded()
    {
        if (_step != 2 || !_arrived) return;
        // Na de opname terug naar het welkomstscherm, nu met "Gelukt".
        Dispatcher.BeginInvoke(() => { ShowStep(3); Activate(); }, DispatcherPriority.Background);
    }

    // ---------------------------------------------------------------- sneltoets opnemen

    private void StartRecording()
    {
        if (_recording || _recordBtn == null) return;
        _recording = true;
        var btn = _recordBtn;
        btn.Content = new TextBlock { Text = L.T("set.press"), Foreground = Res<Brush>("Accent"), Margin = new Thickness(4, 1, 0, 1) };
        btn.BorderBrush = Res<Brush>("Accent");
        App.Hook.Suspended = true;
        App.Hook.Record(hk =>
        {
            if (!_recording) return;
            _recording = false;
            App.Hook.Suspended = false;
            btn.ClearValue(Button.BorderBrushProperty);
            if (hk != null)
            {
                _s.HotkeyRegion = hk;
                _app.ApplyHotkeys();
                _s.Save();
            }
            SetKeycaps(btn, _s.HotkeyRegion);
        });
    }

    private void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        App.Hook.CancelRecord();
        App.Hook.Suspended = false;
        if (_recordBtn != null)
        {
            _recordBtn.ClearValue(Button.BorderBrushProperty);
            SetKeycaps(_recordBtn, _s.HotkeyRegion);
        }
    }

    // ---------------------------------------------------------------- opmaak

    private TextBlock Heading(string text) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Res<Brush>("Ink"),
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
    };

    private TextBlock Para(string text, bool muted = false, double top = 0) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 19,
        Foreground = Res<Brush>(muted ? "Muted" : "Ink"), Margin = new Thickness(0, top, 0, 8),
    };

    private void SetKeycaps(Button btn, Hotkey hk)
    {
        btn.Content = hk.IsEmpty
            ? new TextBlock { Text = L.T("set.notSet"), Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xA8)), Margin = new Thickness(4, 1, 0, 1) }
            : Keycaps(hk);
    }

    /// <summary>Sneltoets als losse toetsjes: [Ctrl] [Shift] [S].</summary>
    private static StackPanel Keycaps(Hotkey hk)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var part in hk.ToString().Split(new[] { " + " }, StringSplitOptions.None))
        {
            panel.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xCD, 0xD1, 0xD6)),
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Child = new TextBlock { Text = part, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x23, 0x28)) },
            });
        }
        return panel;
    }
}
