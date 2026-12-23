using System;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Glimp;

/// <summary>Icoon in het systeemvak. Klik = gebied vastleggen, rechtsklik = menu.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _region, _full, _repeat, _delayed, _ocr, _settings, _folder, _quit;

    public TrayIcon(App app)
    {
        _app = app;
        var menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            Renderer = new Forms.ToolStripProfessionalRenderer(new CleanColors()) { RoundedEdges = false },
            Font = new System.Drawing.Font("Segoe UI", 9.5f),
            Padding = new Forms.Padding(2, 4, 2, 4),
        };
        _region = new Forms.ToolStripMenuItem("", null, (_, _) => Later(CaptureKind.Region)) { Font = new System.Drawing.Font("Segoe UI Semibold", 9.5f) };
        _full = new Forms.ToolStripMenuItem("", null, (_, _) => Later(CaptureKind.Fullscreen));
        _repeat = new Forms.ToolStripMenuItem("", null, (_, _) => Later(CaptureKind.RepeatLast));
        _delayed = new Forms.ToolStripMenuItem("", null, (_, _) => CaptureSession.StartDelayed(App.Settings));
        _ocr = new Forms.ToolStripMenuItem("", null, (_, _) => Later(CaptureKind.Ocr));
        _settings = new Forms.ToolStripMenuItem("", null, (_, _) => _app.ShowSettings());
        _folder = new Forms.ToolStripMenuItem("", null, (_, _) => OpenFolder());
        _quit = new Forms.ToolStripMenuItem("", null, (_, _) => _app.Quit());
        menu.ItemAdded += (_, e) => { if (e.Item is Forms.ToolStripMenuItem mi) mi.Padding = new Forms.Padding(4, 4, 4, 4); };
        menu.Items.AddRange(new Forms.ToolStripItem[]
        {
            _region, _full, _repeat, _delayed, _ocr,
            new Forms.ToolStripSeparator(),
            _settings, _folder,
            new Forms.ToolStripSeparator(),
            _quit,
        });

        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/glimp.ico"))!.Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Later(CaptureKind.Region); };
        RefreshTexts();
    }

    public void RefreshTexts()
    {
        var s = App.Settings;
        _region.Text = L.T("tray.region");
        _full.Text = L.T("tray.full");
        _repeat.Text = L.T("tray.repeat");
        _delayed.Text = L.F("tray.delayed", s.DelaySeconds);
        _ocr.Text = L.T("tray.ocr");
        _settings.Text = L.T("tray.settings");
        _folder.Text = L.T("tray.folder");
        _quit.Text = L.T("tray.quit");
        _delayed.ShortcutKeyDisplayString = Show(s.HotkeyDelayed);
        _region.ShortcutKeyDisplayString = Show(s.HotkeyRegion);
        _full.ShortcutKeyDisplayString = Show(s.HotkeyFullscreen);
        _repeat.ShortcutKeyDisplayString = Show(s.HotkeyRepeatLast);
        _ocr.ShortcutKeyDisplayString = Show(s.HotkeyOcr);
        var tip = $"{AppInfo.DisplayName} – {s.HotkeyRegion}";
        _icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        static string Show(Hotkey h) => h.IsEmpty ? "" : h.ToString();
    }

    // Even wachten zodat het menu / de taakbalk niet mee op de schermafbeelding komt.
    private static void Later(CaptureKind kind)
    {
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { t.Stop(); CaptureSession.Start(kind, App.Settings); };
        t.Start();
    }

    private static void OpenFolder()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(App.Settings.EffectiveSaveFolder) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Wit, strak menu in plaats van de standaard blauwgrijze verlopen.</summary>
    private sealed class CleanColors : Forms.ProfessionalColorTable
    {
        private static readonly System.Drawing.Color White = System.Drawing.Color.White;
        private static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(0xEA, 0xF2, 0xFD);
        private static readonly System.Drawing.Color Border = System.Drawing.Color.FromArgb(0xD4, 0xD7, 0xDC);
        private static readonly System.Drawing.Color Sep = System.Drawing.Color.FromArgb(0xE4, 0xE6, 0xEA);
        public override System.Drawing.Color ToolStripDropDownBackground => White;
        public override System.Drawing.Color ImageMarginGradientBegin => White;
        public override System.Drawing.Color ImageMarginGradientMiddle => White;
        public override System.Drawing.Color ImageMarginGradientEnd => White;
        public override System.Drawing.Color MenuBorder => Border;
        public override System.Drawing.Color MenuItemBorder => Hover;
        public override System.Drawing.Color MenuItemSelected => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override System.Drawing.Color SeparatorDark => Sep;
        public override System.Drawing.Color SeparatorLight => White;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
