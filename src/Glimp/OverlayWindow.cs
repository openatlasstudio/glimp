using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Glimp;

public enum Tool { None, Pen, Line, Arrow, Rect, Ellipse, Marker, Text, Number, Blur, Redact, Eraser }

public enum OverlayMode { Edit, Ocr }

/// <summary>
/// Volledig scherm-overlay per monitor. Toont de bevroren schermafbeelding, laat de gebruiker een gebied
/// selecteren en daarna direct bewerken met werkbalken aan de zij- en onderkant.
/// </summary>
public sealed class OverlayWindow : Window
{
    private enum Drag { None, NewSelection, Move, Resize, Draw, Erase, MoveObject }

    private static readonly double[] Widths = { 1, 2, 3, 4, 6, 8, 10, 12, 16, 20 };
    private static readonly string[] Palette =
    {
        "#E53935", "#FB8C00", "#FDD835", "#43A047", "#00ACC1", "#1E88E5", "#8E24AA", "#D81B60",
        "#000000", "#424242", "#9E9E9E", "#FFFFFF",
    };

    private readonly CaptureSession _session;
    private readonly MonitorShot _shot;
    private readonly OverlayMode _mode;
    private readonly Settings _settings;
    private readonly List<Int32Rect> _windows;

    // Lagen
    private readonly Grid _root = new();
    private readonly Grid _content = new();             // wordt geëxporteerd: screenshot + annotaties
    private readonly Canvas _annotations = new();
    private readonly RectangleGeometry _clip = new();
    private readonly RectangleGeometry _dimHole = new();
    private readonly RectangleGeometry _dimFull = new();
    private readonly Path _dim;
    private readonly Rectangle _hover = new() { Stroke = Theme.Accent, StrokeThickness = 2, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Rectangle _selBorder = new() { Stroke = Theme.Accent, StrokeThickness = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed, SnapsToDevicePixels = true };
    private readonly Canvas _chrome = new() { IsHitTestVisible = false };   // handles + label
    private readonly Canvas _ui = new();                                      // werkbalken + popups
    private readonly Rectangle[] _handles = new Rectangle[8];
    private readonly Border _sizeLabel;
    private readonly TextBlock _sizeText = new() { Foreground = Brushes.White, FontSize = 11, FontFamily = new FontFamily("Segoe UI") };
    private readonly Border _hint;
    private readonly TextBlock _hintText = new() { Foreground = Brushes.White, FontSize = 12, FontFamily = new FontFamily("Segoe UI") };
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };

    // Werkbalken
    private Border _vbar = null!, _hbar = null!, _colorPopup = null!;
    private readonly Dictionary<Tool, ToolButton> _toolButtons = new();
    private ToolButton _undoBtn = null!, _redoBtn = null!, _colorBtn = null!;
    private Border _colorSwatch = null!;

    // Status
    private bool _hasSelection;
    private Rect _sel;
    private Tool _tool = Tool.None;
    private Color _color;
    private int _level;
    private Drag _drag = Drag.None;
    private Point _anchor;
    private Rect _selAtDragStart;
    private int _resizeHandle;
    private Int32Rect? _hoverWindow;
    private FrameworkElement? _drawing;
    private PathFigure? _penFigure;
    private PolyLineSegment? _penSegment;
    private TextBox? _editingText;
    private readonly List<Change> _eraseBatch = new();

    private readonly Stack<List<Change>> _undo = new();
    private readonly Stack<List<Change>> _redo = new();

    public MonitorShot Shot => _shot;

    public OverlayWindow(CaptureSession session, MonitorShot shot, OverlayMode mode, Settings settings, List<Int32Rect> windows)
    {
        _session = session; _shot = shot; _mode = mode; _settings = settings; _windows = windows;
        _color = ParseColor(settings.Color);
        _level = Compat.Clamp(settings.Thickness, 1, Widths.Length);

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000;   // wordt in SourceInitialized exact op de monitor gezet
        Title = AppInfo.DisplayName;
        Cursor = Cursors.Cross;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        // De TextBox-stijl uit App.xaml (wit, afgerond kader voor het instellingenscherm) niet op tekstannotaties toepassen.
        // Eigen kaal sjabloon: alleen de rand/achtergrond die de code zet, geen hover- of focusrand
        // (die anders in de export kan belanden).
        var tbBorder = new FrameworkElementFactory(typeof(Border));
        tbBorder.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        tbBorder.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        tbBorder.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        var tbHost = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        tbBorder.AppendChild(tbHost);
        var tbStyle = new Style(typeof(TextBox));
        tbStyle.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(TextBox)) { VisualTree = tbBorder }));
        tbStyle.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
        Resources[typeof(TextBox)] = tbStyle;

        // Inhoud (wordt geëxporteerd)
        var image = new Image { Source = shot.Image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        _content.Children.Add(image);
        _annotations.Clip = _clip;
        _annotations.ClipToBounds = false;
        _content.Children.Add(_annotations);
        _root.Children.Add(_content);

        // Verduistering buiten de selectie
        _dim = new Path { Fill = Theme.Dim, IsHitTestVisible = false, Data = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { _dimFull, _dimHole } } };
        _root.Children.Add(_dim);

        var overlay = new Canvas { IsHitTestVisible = false };
        overlay.Children.Add(_hover);
        overlay.Children.Add(_selBorder);
        _root.Children.Add(overlay);

        for (int i = 0; i < 8; i++)
        {
            _handles[i] = new Rectangle { Width = 7, Height = 7, Fill = Theme.Accent, Stroke = Brushes.White, StrokeThickness = 1, Visibility = Visibility.Collapsed };
            _chrome.Children.Add(_handles[i]);
        }
        _sizeLabel = new Border { Background = new SolidColorBrush(Color.FromArgb(0xB4, 0x18, 0x18, 0x18)), CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 2), Child = _sizeText, Visibility = Visibility.Collapsed };
        _chrome.Children.Add(_sizeLabel);
        _hint = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x18, 0x18, 0x18)), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 4), Child = _hintText, Visibility = Visibility.Collapsed };
        _chrome.Children.Add(_hint);
        _root.Children.Add(_chrome);

        BuildToolbars();
        _root.Children.Add(_ui);
        Content = _root;

        _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); _hint.Visibility = Visibility.Collapsed; };

        SourceInitialized += (_, _) => PlaceOnMonitor();
        Loaded += (_, _) => { PlaceOnMonitor(); UpdateDim(); };
        SizeChanged += (_, _) => UpdateDim();

        PreviewMouseLeftButtonDown += OnDown;
        PreviewMouseMove += OnMove;
        PreviewMouseLeftButtonUp += OnUp;
        PreviewMouseRightButtonUp += OnRightUp;
        PreviewMouseWheel += OnWheel;
        PreviewKeyDown += OnKey;
        PreviewKeyUp += (_, e) => { if (e.Key is Key.LeftCtrl or Key.RightCtrl && _editingText == null) UpdateHoverCursor(Mouse.GetPosition(_root)); };
        // Alt+F4 (of sluiten door Windows) sluit de hele sessie, niet alleen deze monitor.
        Closing += (_, e) => { if (!_session.IsClosed) { e.Cancel = true; Dispatcher.BeginInvoke(_session.Close); } };
        Deactivated += (_, _) => { if (_drag != Drag.None) EndDrag(); };
    }

    // ---------------------------------------------------------------- plaatsing / DPI

    private void PlaceOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var b = _shot.Bounds;
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, Native.SWP_NOACTIVATE);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(PlaceOnMonitor, DispatcherPriority.Send);
    }

    /// <summary>Fysieke pixels per DIP.</summary>
    private double Sx => _root.ActualWidth > 0 ? _shot.Bounds.Width / _root.ActualWidth : _shot.Scale;
    private double Sy => _root.ActualHeight > 0 ? _shot.Bounds.Height / _root.ActualHeight : _shot.Scale;
    private double W => _root.ActualWidth;
    private double H => _root.ActualHeight;

    private Int32Rect ToPhysical(Rect r)
    {
        int x = (int)Math.Round(r.X * Sx), y = (int)Math.Round(r.Y * Sy);
        int w = (int)Math.Round(r.Right * Sx) - x, h = (int)Math.Round(r.Bottom * Sy) - y;
        x = Compat.Clamp(x, 0, _shot.Bounds.Width - 1); y = Compat.Clamp(y, 0, _shot.Bounds.Height - 1);
        w = Compat.Clamp(w, 1, _shot.Bounds.Width - x); h = Compat.Clamp(h, 1, _shot.Bounds.Height - y);
        return new Int32Rect(x, y, w, h);
    }

    private Rect FromPhysical(Int32Rect r) => new(r.X / Sx, r.Y / Sy, r.Width / Sx, r.Height / Sy);

    // ---------------------------------------------------------------- publieke acties van de sessie

    public void Reset()
    {
        CommitText();
        _hasSelection = false;
        _drag = Drag.None;
        SetTool(Tool.None);
        HideColorPopup();
        UpdateSelectionVisuals();
    }

    public void SelectPhysical(Int32Rect localPhysical)
    {
        _sel = FromPhysical(localPhysical);
        _hasSelection = true;
        UpdateSelectionVisuals();
        ShowToolbars();
    }

    public void SelectAll()
    {
        _sel = new Rect(0, 0, W, H);
        _hasSelection = true;
        UpdateSelectionVisuals();
        ShowToolbars();
    }

    public void UpdateHoverFromCursor()
    {
        if (!_settings.DetectWindows || _hasSelection) return;
        Native.GetCursorPos(out var pt);
        SetHoverWindow(new Point((pt.X - _shot.Bounds.X) / Sx, (pt.Y - _shot.Bounds.Y) / Sy));
    }

    // ---------------------------------------------------------------- werkbalken

    private void BuildToolbars()
    {
        var v = new WrapPanel { Orientation = Orientation.Vertical };
        void AddTool(Tool t, string icon, string tip)
        {
            var b = ToolButton.FromIcon(icon, tip);
            b.Click += () => SetTool(_tool == t ? Tool.None : t);
            _toolButtons[t] = b;
            v.Children.Add(b);
        }
        AddTool(Tool.Pen, Icons.Pen, L.T("tool.pen"));
        AddTool(Tool.Line, Icons.Line, L.T("tool.line"));
        AddTool(Tool.Arrow, Icons.Arrow, L.T("tool.arrow"));
        AddTool(Tool.Rect, Icons.Rect, L.T("tool.rect"));
        AddTool(Tool.Ellipse, Icons.Ellipse, L.T("tool.ellipse"));
        AddTool(Tool.Marker, Icons.Marker, L.T("tool.marker"));
        AddTool(Tool.Text, Icons.Text, L.T("tool.text"));
        AddTool(Tool.Number, Icons.Number, L.T("tool.number"));
        AddTool(Tool.Blur, Icons.Blur, L.T("tool.blur"));
        AddTool(Tool.Redact, Icons.Redact, L.T("tool.redact"));
        var privacy = ToolButton.FromIcon(Icons.Privacy, L.T("tool.privacy"));
        privacy.Click += RedactSensitive;
        v.Children.Add(privacy);
        AddTool(Tool.Eraser, Icons.Eraser, L.T("tool.eraser"));
        v.Children.Add(Theme.Separator(true));

        _colorSwatch = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), BorderThickness = new Thickness(1) };
        _colorBtn = new ToolButton(_colorSwatch, L.T("tool.color")) { HasOptions = true };
        _colorBtn.Click += ToggleColorPopup;
        v.Children.Add(_colorBtn);
        v.Children.Add(Theme.Separator(true));

        _undoBtn = ToolButton.FromIcon(Icons.Undo, L.T("tool.undo"));
        _undoBtn.Click += Undo;
        _redoBtn = ToolButton.FromIcon(Icons.Redo, L.T("tool.redo"));
        _redoBtn.Click += Redo;
        v.Children.Add(_undoBtn);
        v.Children.Add(_redoBtn);
        _vbar = Theme.Bar(v);

        var h = new WrapPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.RightToLeft };
        ToolButton Act(string icon, string tip, Action a) { var b = ToolButton.FromIcon(icon, tip); b.Click += a; h.Children.Add(b); return b; }
        Act(Icons.Pin, L.T("act.pin"), PinAction);
        Act(Icons.Ocr, L.T("act.ocr"), OcrAction);
        Act(Icons.Print, L.T("act.print"), PrintAction);
        h.Children.Add(Theme.Separator(false));
        Act(Icons.Copy, L.T("act.copy"), CopyAction);
        Act(Icons.Save, L.T("act.save"), SaveAction);
        h.Children.Add(Theme.Separator(false));
        Act(Icons.Close, L.T("act.close"), () => _session.Close()).IsDanger = true;
        // Rechts-naar-links ingedeeld zodat de balk rechts uitgelijnd blijft als hij moet doorlopen;
        // daarom in omgekeerde volgorde, en de knoppen zelf weer links-naar-rechts (anders spiegelen de iconen).
        var items = h.Children.Cast<UIElement>().Reverse().ToList();
        h.Children.Clear();
        foreach (var it in items) { if (it is FrameworkElement fe) fe.FlowDirection = FlowDirection.LeftToRight; h.Children.Add(it); }
        _hbar = Theme.Bar(h);

        _colorPopup = BuildColorPopup();

        _vbar.Visibility = _hbar.Visibility = _colorPopup.Visibility = Visibility.Collapsed;
        _ui.Children.Add(_vbar);
        _ui.Children.Add(_hbar);
        _ui.Children.Add(_colorPopup);
        RefreshColorButton();
        RefreshUndoButtons();
    }

    private Border BuildColorPopup()
    {
        var stack = new StackPanel();
        var grid = new UniformGrid { Columns = 4 };
        foreach (var hex in Palette)
        {
            var c = ParseColor(hex);
            var sw = new Border
            {
                Width = 22, Height = 22, Margin = new Thickness(3), CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(c), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), Cursor = Cursors.Hand, ToolTip = hex,
            };
            sw.MouseLeftButtonUp += (_, e) => { e.Handled = true; SetColor(c); HideColorPopup(); };
            sw.MouseLeftButtonDown += (_, e) => e.Handled = true;
            grid.Children.Add(sw);
        }
        stack.Children.Add(grid);

        var more = new TextBlock { Text = L.T("color.more"), Margin = new Thickness(4, 4, 4, 2), Foreground = Theme.Accent, Cursor = Cursors.Hand, FontSize = 12 };
        more.MouseLeftButtonDown += (_, e) => e.Handled = true;
        more.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(_color.R, _color.G, _color.B) };
            var owner = new System.Windows.Forms.NativeWindow();
            owner.AssignHandle(new WindowInteropHelper(this).Handle);
            try { if (dlg.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK) SetColor(Color.FromRgb(dlg.Color.R, dlg.Color.G, dlg.Color.B)); }
            finally { owner.ReleaseHandle(); }
            HideColorPopup();
        };
        stack.Children.Add(more);

        stack.Children.Add(new Rectangle { Height = 1, Fill = Theme.SeparatorBrush, Margin = new Thickness(2, 4, 2, 4) });
        stack.Children.Add(new TextBlock { Text = L.T("color.thickness"), Margin = new Thickness(4, 0, 4, 2), FontSize = 11, Foreground = Brushes.Gray });
        var sizes = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (int lvl in new[] { 2, 3, 5, 7, 9 })
        {
            int level = lvl;
            double d = Math.Min(18, Widths[level - 1] + 1);
            var btn = new ToolButton(new Ellipse { Width = d, Height = d, Fill = Theme.Icon }, $"{Widths[level - 1]} px");
            btn.Width = btn.Height = 26;
            btn.Effect = null;
            btn.Click += () => { SetLevel(level); HideColorPopup(); };
            btn.Tag = level;
            sizes.Children.Add(btn);
        }
        stack.Children.Add(sizes);
        return Theme.CardPanel(stack);
    }

    private void ToggleColorPopup()
    {
        if (_colorPopup.Visibility == Visibility.Visible) { HideColorPopup(); return; }
        foreach (var child in ((StackPanel)((StackPanel)_colorPopup.Child).Children[4]).Children.OfType<ToolButton>())
            child.IsActive = (int)child.Tag == _level;
        _colorPopup.Visibility = Visibility.Visible;
        _colorPopup.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _colorPopup.DesiredSize;
        var btnPos = _colorBtn.TranslatePoint(new Point(0, 0), _ui);
        double vx = Canvas.GetLeft(_vbar);
        double x = vx + _vbar.ActualWidth + 6;
        if (x + size.Width > W) x = vx - size.Width - 6;
        double y = Compat.Clamp(btnPos.Y - 8, 0, Math.Max(0, H - size.Height));
        Canvas.SetLeft(_colorPopup, Math.Max(0, x));
        Canvas.SetTop(_colorPopup, y);
        _colorBtn.IsActive = true;
    }

    private void HideColorPopup()
    {
        if (_colorPopup == null) return;
        _colorPopup.Visibility = Visibility.Collapsed;
        _colorBtn.IsActive = false;
    }

    private void SetColor(Color c)
    {
        _color = c;
        _settings.Color = c.ToString();
        RefreshColorButton();
        if (_editingText != null) { _editingText.Foreground = new SolidColorBrush(c); _editingText.CaretBrush = _editingText.Foreground; }
    }

    private void SetLevel(int level)
    {
        _level = Compat.Clamp(level, 1, Widths.Length);
        _settings.Thickness = _level;
        RefreshColorButton();
        if (_editingText != null) _editingText.FontSize = FontSizeForLevel();
    }

    private void RefreshColorButton()
    {
        _colorSwatch.Background = new SolidColorBrush(_color);
    }

    private void SetTool(Tool t)
    {
        CommitText();
        _tool = t;
        foreach (var (tool, btn) in _toolButtons) btn.IsActive = tool == t;
        Cursor = ToolCursor();
    }

    private Cursor ToolCursor() => _tool switch
    {
        Tool.Text => Cursors.IBeam,
        Tool.Eraser => Cursors.Hand,
        Tool.Pen or Tool.Marker => Cursors.Pen,
        _ => Cursors.Cross,
    };

    private void ShowToolbars()
    {
        if (!_hasSelection || _mode == OverlayMode.Ocr) return;
        _vbar.Visibility = _hbar.Visibility = Visibility.Visible;
        // Werkbalken nooit langer dan de selectie: past het niet, dan lopen de knoppen door in een extra kolom/rij.
        double minLen = Theme.ButtonSize + Theme.Gap;
        FitBar((WrapPanel)_vbar.Child, Math.Max(_sel.Height + 1, minLen), vertical: true);
        FitBar((WrapPanel)_hbar.Child, Math.Max(_sel.Width + 1, minLen), vertical: false);
        _vbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _hbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var vs = _vbar.DesiredSize; var hs = _hbar.DesiredSize;
        const double gap = 6;

        // Verticale balk: rechts van de selectie, onder uitgelijnd. Anders links, anders binnenin.
        double vx = _sel.Right + gap;
        if (vx + vs.Width > W) vx = _sel.Left - gap - vs.Width;
        if (vx < 0) vx = _sel.Right - gap - vs.Width;
        double vy = Compat.Clamp(_sel.Bottom - vs.Height, 0, Math.Max(0, H - vs.Height));

        // Horizontale balk: onder de selectie, rechts uitgelijnd. Anders erboven, anders binnenin.
        double hy = _sel.Bottom + gap;
        if (hy + hs.Height > H) hy = _sel.Top - gap - hs.Height;
        if (hy < 0) hy = _sel.Bottom - gap - hs.Height;
        double hx = _sel.Right - hs.Width;
        bool vInside = vx > _sel.Left && vx < _sel.Right;
        if (vInside && hy > _sel.Top && hy < _sel.Bottom) hx = vx - gap - hs.Width; // niet overlappen
        hx = Compat.Clamp(hx, 0, Math.Max(0, W - hs.Width));

        Canvas.SetLeft(_vbar, Math.Max(0, vx)); Canvas.SetTop(_vbar, vy);
        Canvas.SetLeft(_hbar, hx); Canvas.SetTop(_hbar, Math.Max(0, hy));
    }

    /// <summary>Begrenst de balk tot de selectie. Moet hij doorlopen, dan vervallen de scheidingsstreepjes
    /// (anders kan er een streepje bovenaan een nieuwe kolom komen te staan).</summary>
    private static void FitBar(WrapPanel panel, double max, bool vertical)
    {
        var seps = panel.Children.OfType<Rectangle>().ToList();
        foreach (var r in seps) r.Visibility = Visibility.Visible;
        panel.MaxHeight = panel.MaxWidth = double.PositiveInfinity;
        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double natural = vertical ? panel.DesiredSize.Height : panel.DesiredSize.Width;
        if (natural > max) foreach (var r in seps) r.Visibility = Visibility.Collapsed;
        if (vertical) panel.MaxHeight = max; else panel.MaxWidth = max;
    }

    private void HideToolbars()
    {
        _vbar.Visibility = _hbar.Visibility = Visibility.Collapsed;
        HideColorPopup();
    }

    // ---------------------------------------------------------------- selectie-visuals

    private void UpdateDim()
    {
        _dimFull.Rect = new Rect(0, 0, Math.Max(W, 1), Math.Max(H, 1));
        UpdateSelectionVisuals();
    }

    private void UpdateSelectionVisuals()
    {
        if (!_hasSelection)
        {
            _dimHole.Rect = Rect.Empty;
            _clip.Rect = Rect.Empty;
            _selBorder.Visibility = _sizeLabel.Visibility = Visibility.Collapsed;
            foreach (var h in _handles) h.Visibility = Visibility.Collapsed;
            HideToolbars();
            return;
        }
        _hover.Visibility = Visibility.Collapsed;
        _dimHole.Rect = _sel;
        _clip.Rect = _sel;
        _selBorder.Visibility = Visibility.Visible;
        Canvas.SetLeft(_selBorder, _sel.X - 1); Canvas.SetTop(_selBorder, _sel.Y - 1);
        _selBorder.Width = _sel.Width + 2; _selBorder.Height = _sel.Height + 2;
        var pts = HandlePoints();
        bool showHandles = _mode == OverlayMode.Edit && _drag != Drag.NewSelection;
        for (int i = 0; i < 8; i++)
        {
            _handles[i].Visibility = showHandles ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(_handles[i], pts[i].X - 3.5); Canvas.SetTop(_handles[i], pts[i].Y - 3.5);
        }
        var p = ToPhysical(_sel);
        _sizeText.Text = $"{p.Width} × {p.Height}";
        _sizeLabel.Visibility = Visibility.Visible;
        _sizeLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double ly = _sel.Top - _sizeLabel.DesiredSize.Height - 4;
        if (ly < 0) ly = _sel.Top + 4;
        Canvas.SetLeft(_sizeLabel, Compat.Clamp(_sel.Left, 0, Math.Max(0, W - _sizeLabel.DesiredSize.Width)));
        Canvas.SetTop(_sizeLabel, ly);
    }

    private Point[] HandlePoints()
    {
        double l = _sel.Left, t = _sel.Top, r = _sel.Right, b = _sel.Bottom, cx = (l + r) / 2, cy = (t + b) / 2;
        // 0 lb 1 b... volgorde: linksboven, boven, rechtsboven, rechts, rechtsonder, onder, linksonder, links
        return new[] { new Point(l, t), new Point(cx, t), new Point(r, t), new Point(r, cy), new Point(r, b), new Point(cx, b), new Point(l, b), new Point(l, cy) };
    }

    private int HandleAt(Point p)
    {
        if (!_hasSelection || _mode != OverlayMode.Edit) return -1;
        var pts = HandlePoints();
        for (int i = 0; i < 8; i++)
            if (Math.Abs(p.X - pts[i].X) <= 6 && Math.Abs(p.Y - pts[i].Y) <= 6) return i;
        return -1;
    }

    private static Cursor HandleCursor(int i) => i switch
    {
        0 or 4 => Cursors.SizeNWSE,
        2 or 6 => Cursors.SizeNESW,
        1 or 5 => Cursors.SizeNS,
        _ => Cursors.SizeWE,
    };

    private void SetHoverWindow(Point p)
    {
        _hoverWindow = null;
        if (_settings.DetectWindows && !_hasSelection && _drag == Drag.None)
        {
            int px = (int)(p.X * Sx) + _shot.Bounds.X, py = (int)(p.Y * Sy) + _shot.Bounds.Y;
            foreach (var w in _windows)
            {
                if (px >= w.X && px < w.X + w.Width && py >= w.Y && py < w.Y + w.Height)
                {
                    // Bijsnijden tot deze monitor, in lokale fysieke coördinaten
                    int x1 = Math.Max(w.X, _shot.Bounds.X) - _shot.Bounds.X, y1 = Math.Max(w.Y, _shot.Bounds.Y) - _shot.Bounds.Y;
                    int x2 = Math.Min(w.X + w.Width, _shot.Bounds.X + _shot.Bounds.Width) - _shot.Bounds.X;
                    int y2 = Math.Min(w.Y + w.Height, _shot.Bounds.Y + _shot.Bounds.Height) - _shot.Bounds.Y;
                    if (x2 - x1 > 4 && y2 - y1 > 4) _hoverWindow = new Int32Rect(x1, y1, x2 - x1, y2 - y1);
                    break;
                }
            }
        }
        if (_hoverWindow is { } hw)
        {
            var r = FromPhysical(hw);
            _hover.Visibility = Visibility.Visible;
            Canvas.SetLeft(_hover, r.X); Canvas.SetTop(_hover, r.Y);
            _hover.Width = r.Width; _hover.Height = r.Height;
        }
        else _hover.Visibility = Visibility.Collapsed;
    }

    private void ShowHint(string text, Point near, double seconds = 0.9)
    {
        _hintTimer.Interval = TimeSpan.FromSeconds(seconds);
        _hintText.Text = text;
        _hint.Visibility = Visibility.Visible;
        _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_hint, Compat.Clamp(near.X + 16, 0, Math.Max(0, W - _hint.DesiredSize.Width)));
        Canvas.SetTop(_hint, Compat.Clamp(near.Y + 16, 0, Math.Max(0, H - _hint.DesiredSize.Height)));
        _hintTimer.Stop(); _hintTimer.Start();
    }

    // ---------------------------------------------------------------- muis

    private bool IsInUi(object source)
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (ReferenceEquals(d, _vbar) || ReferenceEquals(d, _hbar) || ReferenceEquals(d, _colorPopup)) return true;
            if (_editingText != null && ReferenceEquals(d, _editingText)) return true;
        }
        return false;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInUi(e.OriginalSource)) return;
        e.Handled = true;
        if (_scanning) return; // tijdens de privacy-scan ligt de selectie vast
        var p = e.GetPosition(_root);
        Activate();

        if (_colorPopup.Visibility == Visibility.Visible) { HideColorPopup(); return; }
        if (_editingText != null) { CommitText(); if (_tool == Tool.Text) return; }

        if (!_hasSelection)
        {
            _session.SelectionStarting(this);
            BeginDrag(Drag.NewSelection, p);
            return;
        }

        int h = HandleAt(p);
        if (h >= 0) { _resizeHandle = h; BeginDrag(Drag.Resize, p); HideToolbars(); return; }

        // Getekend object verplaatsen: slepen zonder actieve tool, of Ctrl+slepen met een tool.
        if (ObjectToMoveAt(p) is { } obj)
        {
            _moving = obj;
            _moveStart = Translation(obj);
            BeginDrag(Drag.MoveObject, p);
            Cursor = Cursors.SizeAll;
            return;
        }

        if (_tool == Tool.None)
        {
            if (_sel.Contains(p) && _mode == OverlayMode.Edit) { BeginDrag(Drag.Move, p); HideToolbars(); }
            else { _session.SelectionStarting(this); _hasSelection = false; BeginDrag(Drag.NewSelection, p); }
            return;
        }

        if (!_sel.Contains(p))
        {
            // Buiten de selectie klikken met een tool actief: nieuwe selectie (zoals zonder tool).
            if (_mode == OverlayMode.Edit) { CommitText(); _session.SelectionStarting(this); _hasSelection = false; BeginDrag(Drag.NewSelection, p); }
            return;
        }
        StartTool(p);
    }

    private void BeginDrag(Drag d, Point p)
    {
        _drag = d;
        _anchor = p;
        _selAtDragStart = _sel;
        CaptureMouse();
        if (d == Drag.NewSelection) { _sel = new Rect(p, p); HideToolbars(); _hover.Visibility = Visibility.Collapsed; }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(_root);
        switch (_drag)
        {
            case Drag.None:
                if (!_hasSelection) { SetHoverWindow(p); return; }
                if (IsInUi(e.OriginalSource)) return;
                UpdateHoverCursor(p);
                return;
            case Drag.NewSelection:
                _sel = new Rect(Clamp(_anchor), Clamp(p));
                _hasSelection = _sel.Width >= 1 || _sel.Height >= 1;
                UpdateSelectionVisuals();
                return;
            case Drag.Move:
            {
                var r = _selAtDragStart;
                double x = Compat.Clamp(r.X + p.X - _anchor.X, 0, W - r.Width), y = Compat.Clamp(r.Y + p.Y - _anchor.Y, 0, H - r.Height);
                _sel = new Rect(x, y, r.Width, r.Height);
                UpdateSelectionVisuals();
                return;
            }
            case Drag.Resize:
            {
                var r = _selAtDragStart; var q = Clamp(p);
                double l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
                if (_resizeHandle is 0 or 6 or 7) l = q.X;
                if (_resizeHandle is 2 or 3 or 4) rr = q.X;
                if (_resizeHandle is 0 or 1 or 2) t = q.Y;
                if (_resizeHandle is 4 or 5 or 6) b = q.Y;
                _sel = new Rect(new Point(l, t), new Point(rr, b));
                UpdateSelectionVisuals();
                return;
            }
            case Drag.Draw:
                UpdateTool(p, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                return;
            case Drag.Erase:
                EraseAt(p);
                return;
            case Drag.MoveObject:
                if (_moving != null) SetTranslation(_moving, _moveStart + SnapToPixels(p - _anchor));
                return;
        }
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag == Drag.None) return;
        e.Handled = true;
        EndDrag(e.GetPosition(_root));
    }

    private void EndDrag(Point? at = null)
    {
        var d = _drag;
        _drag = Drag.None;
        ReleaseMouseCapture();
        switch (d)
        {
            case Drag.NewSelection:
                if (_sel.Width < 3 && _sel.Height < 3)
                {
                    if (_hoverWindow is { } hw && at.HasValue) { _sel = FromPhysical(hw); _hasSelection = true; }
                    else { _hasSelection = false; UpdateSelectionVisuals(); if (at.HasValue) SetHoverWindow(at.Value); return; }
                }
                else _hasSelection = true;
                if (_sel.Width < 1) _sel.Width = 1;
                if (_sel.Height < 1) _sel.Height = 1;
                UpdateSelectionVisuals();
                SelectionDone();
                return;
            case Drag.Move:
            case Drag.Resize:
                if (_sel.Width < 1 || _sel.Height < 1) _sel = new Rect(_sel.X, _sel.Y, Math.Max(1, _sel.Width), Math.Max(1, _sel.Height));
                UpdateSelectionVisuals();
                ShowToolbars();
                return;
            case Drag.Draw:
                FinishTool();
                return;
            case Drag.Erase:
                if (_eraseBatch.Count > 0) PushHistory(new List<Change>(_eraseBatch));
                _eraseBatch.Clear();
                return;
            case Drag.MoveObject:
                FinishMove();
                Cursor = ToolCursor();
                if (at.HasValue) UpdateHoverCursor(at.Value);
                return;
        }
    }

    // ---------------------------------------------------------------- objecten verplaatsen

    private void UpdateHoverCursor(Point p)
    {
        if (!_hasSelection || _drag != Drag.None) return;
        int h = HandleAt(p);
        Cursor = h >= 0 ? HandleCursor(h)
            : _tool == Tool.None && _sel.Contains(p) && _mode == OverlayMode.Edit ? Cursors.SizeAll
            : Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && ObjectToMoveAt(p) != null ? Cursors.SizeAll
            : ToolCursor();
    }

    private void CancelMove()
    {
        if (_moving != null) SetTranslation(_moving, _moveStart);
        _moving = null;
        EndDrag();
    }

    private UIElement? _moving;
    private Vector _moveStart;

    private UIElement? ObjectToMoveAt(Point p)
    {
        if (_mode != OverlayMode.Edit || !_hasSelection || !_sel.Contains(p)) return null;
        if (_tool != Tool.None && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return null;
        return HitAnnotation(p, 3);
    }

    private static Vector Translation(UIElement e) => e.RenderTransform is TranslateTransform t ? new Vector(t.X, t.Y) : default;

    private static void SetTranslation(UIElement e, Vector v) =>
        e.RenderTransform = v == default ? Transform.Identity : new TranslateTransform(v.X, v.Y);

    private static void Offset(UIElement e, Vector v) => SetTranslation(e, Translation(e) + v);

    /// <summary>Verschuiving afronden op hele schermpixels, zodat randen (bijv. van afschermen) scherp blijven.</summary>
    private Vector SnapToPixels(Vector v) => new(Math.Round(v.X * Sx) / Sx, Math.Round(v.Y * Sy) / Sy);

    private void FinishMove()
    {
        var el = _moving;
        _moving = null;
        if (el == null) return;
        var delta = Translation(el) - _moveStart;
        if (delta == default) return;

        if (el is FrameworkElement { Tag: "blur" } old)
        {
            // Vervaging opnieuw berekenen op de nieuwe plek; anders verschuift de vage inhoud van de oude plek mee.
            SetTranslation(old, _moveStart);
            var r = new Rect(Canvas.GetLeft(old) + Translation(old).X + delta.X, Canvas.GetTop(old) + Translation(old).Y + delta.Y, old.Width, old.Height);
            r.Intersect(new Rect(0, 0, W, H));
            if (r.IsEmpty || r.Width < 1 || r.Height < 1) return;
            var fresh = CreateBlur(r);
            int i = _annotations.Children.IndexOf(old);
            _annotations.Children.Remove(old);
            _annotations.Children.Insert(Math.Max(0, i), fresh);
            PushHistory(new() { Change.Remove(old, Math.Max(0, i)), Change.Add(fresh, Math.Max(0, i)) });
            return;
        }
        if (el is FrameworkElement fe && _contrastable.Contains(fe)) ApplyContrast(fe);
        PushHistory(new() { Change.Move(el, delta) });
    }

    private bool _toolRestored;

    private void SelectionDone()
    {
        if (_mode == OverlayMode.Ocr) { OcrAction(); return; }
        ShowToolbars();
        // Laatst gebruikte tool staat meteen klaar (kleur en dikte worden al onthouden).
        if (!_toolRestored)
        {
            _toolRestored = true;
            if (Enum.TryParse<Tool>(_settings.LastTool, out var t) && t != Tool.None && t != Tool.Eraser && _tool == Tool.None) SetTool(t);
        }
    }

    private void OnRightUp(object sender, MouseButtonEventArgs e)
    {
        if (IsInUi(e.OriginalSource)) return;
        e.Handled = true;
        if (_drag != Drag.None) { EndDrag(); return; }
        if (_editingText != null) { CommitText(); return; }
        if (_tool != Tool.None) { SetTool(Tool.None); return; }
        _session.Close();
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (!_hasSelection || _mode != OverlayMode.Edit) return;
        e.Handled = true;
        SetLevel(_level + (e.Delta > 0 ? 1 : -1));
        ShowHint(L.F("hint.thickness", Widths[_level - 1]), e.GetPosition(_root));
    }

    private Point Clamp(Point p) => new(Compat.Clamp(p.X, 0, W), Compat.Clamp(p.Y, 0, H));

    // ---------------------------------------------------------------- toetsenbord

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift);

        if (_editingText != null)
        {
            if (key == Key.Escape) { CommitText(); e.Handled = true; }
            else if (key == Key.Enter && ctrl) { CommitText(); e.Handled = true; }
            return;
        }

        if (key == Key.Escape)
        {
            e.Handled = true;
            if (_colorPopup.Visibility == Visibility.Visible) HideColorPopup();
            else if (_drag == Drag.MoveObject) CancelMove();
            else if (_drag != Drag.None) EndDrag();
            else _session.Close();
            return;
        }
        if (!_hasSelection || _mode != OverlayMode.Edit) return;

        // Tijdens slepen geen sneltoetsen: ongedaan maken midden in een sleepactie zou de geschiedenis breken.
        if (_drag != Drag.None) { e.Handled = true; return; }
        // Tijdens de privacy-scan alleen de acties (die wachten tot de scan klaar is); de rest even niet.
        if (_scanning && !(key == Key.Enter || (ctrl && key is Key.C or Key.S or Key.P))) { e.Handled = true; return; }
        if (key is Key.LeftCtrl or Key.RightCtrl) { UpdateHoverCursor(Mouse.GetPosition(_root)); return; }

        e.Handled = true;
        if (ctrl)
        {
            switch (key)
            {
                case Key.C: CopyAction(); return;
                case Key.S: SaveAction(); return;
                case Key.P when shift: PinAction(); return;
                case Key.P: PrintAction(); return;
                case Key.T: OcrAction(); return;
                case Key.Z when shift: Redo(); return;
                case Key.Z: Undo(); return;
                case Key.Y: Redo(); return;
                case Key.A: _sel = new Rect(0, 0, W, H); UpdateSelectionVisuals(); ShowToolbars(); return;
            }
        }
        if (mods == ModifierKeys.None || mods == ModifierKeys.Shift)
        {
            switch (key)
            {
                case Key.Enter: CopyAction(); return;
                case Key.P: SetTool(Tool.Pen); return;
                case Key.L: SetTool(Tool.Line); return;
                case Key.A: SetTool(Tool.Arrow); return;
                case Key.R: SetTool(Tool.Rect); return;
                case Key.E: SetTool(Tool.Ellipse); return;
                case Key.M: SetTool(Tool.Marker); return;
                case Key.T: SetTool(Tool.Text); return;
                case Key.N: SetTool(Tool.Number); return;
                case Key.B: SetTool(Tool.Blur); return;
                case Key.X when shift: RedactSensitive(); return;
                case Key.X: SetTool(Tool.Redact); return;
                case Key.G: SetTool(Tool.Eraser); return;
                case Key.Left: case Key.Right: case Key.Up: case Key.Down:
                    Nudge(key, shift); return;
            }
        }
        e.Handled = false;
    }

    /// <summary>Pijltjestoetsen: selectie 1 pixel verplaatsen. Shift + pijl: 1 pixel groter/kleiner.</summary>
    private void Nudge(Key key, bool resize)
    {
        double dx = 1 / Sx, dy = 1 / Sy;
        var r = _sel;
        if (!resize)
        {
            if (key == Key.Left) r.X = Math.Max(0, r.X - dx);
            if (key == Key.Right) r.X = Math.Min(W - r.Width, r.X + dx);
            if (key == Key.Up) r.Y = Math.Max(0, r.Y - dy);
            if (key == Key.Down) r.Y = Math.Min(H - r.Height, r.Y + dy);
        }
        else
        {
            if (key == Key.Left) r.Width = Math.Max(dx, r.Width - dx);
            if (key == Key.Right) r.Width = Math.Min(W - r.X, r.Width + dx);
            if (key == Key.Up) r.Height = Math.Max(dy, r.Height - dy);
            if (key == Key.Down) r.Height = Math.Min(H - r.Y, r.Height + dy);
        }
        _sel = r;
        UpdateSelectionVisuals();
        ShowToolbars();
    }

    // ---------------------------------------------------------------- tekentools

    private double StrokeWidth => Widths[_level - 1];
    private double FontSizeForLevel() => Math.Round(10 + StrokeWidth * 2.5);
    private Brush ColorBrush => Theme.Freeze(new SolidColorBrush(_color));

    private void StartTool(Point p)
    {
        HideColorPopup();
        if (_tool != Tool.Eraser) _settings.LastTool = _tool.ToString();
        switch (_tool)
        {
            case Tool.Pen:
            case Tool.Marker:
            {
                bool marker = _tool == Tool.Marker;
                _penFigure = new PathFigure { StartPoint = p, IsClosed = false, IsFilled = false };
                _penSegment = new PolyLineSegment { Points = { p } };
                _penFigure.Segments.Add(_penSegment);
                var path = new Path
                {
                    Data = new PathGeometry { Figures = { _penFigure } },
                    Stroke = marker ? new SolidColorBrush(Color.FromArgb(0x70, _color.R, _color.G, _color.B)) : ColorBrush,
                    StrokeThickness = marker ? StrokeWidth * 4 + 8 : StrokeWidth,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = marker ? PenLineCap.Square : PenLineCap.Round,
                    StrokeEndLineCap = marker ? PenLineCap.Square : PenLineCap.Round,
                };
                Add(path);
                break;
            }
            case Tool.Line:
            case Tool.Arrow:
                Add(new Path { Fill = ColorBrush, Stroke = ColorBrush, StrokeThickness = StrokeWidth, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
                break;
            case Tool.Rect:
                Add(new Rectangle { Stroke = ColorBrush, StrokeThickness = StrokeWidth, StrokeLineJoin = PenLineJoin.Miter });
                break;
            case Tool.Ellipse:
                Add(new Ellipse { Stroke = ColorBrush, StrokeThickness = StrokeWidth });
                break;
            case Tool.Blur:
                Add(new Rectangle { Stroke = Brushes.White, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 }, Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)) });
                break;
            case Tool.Redact:
                Add(new Rectangle { Fill = Brushes.Black, Tag = "redact" });
                break;
            case Tool.Text:
                StartText(p);
                return;
            case Tool.Number:
                PlaceNumber(p);
                return;
            case Tool.Eraser:
                _eraseBatch.Clear();
                BeginDrag(Drag.Erase, p);
                EraseAt(p);
                return;
        }
        BeginDrag(Drag.Draw, p);
        UpdateTool(p, false);

        void Add(FrameworkElement el) { _drawing = el; _annotations.Children.Add(el); }
    }

    private void UpdateTool(Point p, bool shift)
    {
        if (_drawing == null) return;
        var a = _anchor;
        switch (_tool)
        {
            case Tool.Pen:
            case Tool.Marker:
                if (shift && _tool == Tool.Marker)
                {   // Shift: rechte markeerstreep
                    _penSegment!.Points.Clear();
                    _penSegment.Points.Add(Math.Abs(p.X - a.X) >= Math.Abs(p.Y - a.Y) ? new Point(p.X, a.Y) : new Point(a.X, p.Y));
                }
                else _penSegment!.Points.Add(p);
                break;
            case Tool.Line:
            case Tool.Arrow:
            {
                if (shift) p = Snap45(a, p);
                var path = (Path)_drawing;
                path.Data = _tool == Tool.Line ? new LineGeometry(a, p) : ArrowGeometry(a, p, StrokeWidth);
                break;
            }
            case Tool.Rect:
            case Tool.Ellipse:
            case Tool.Blur:
            case Tool.Redact:
            {
                var r = new Rect(a, p);
                if (shift && _tool is not (Tool.Blur or Tool.Redact))
                {
                    double s = Math.Max(r.Width, r.Height);
                    r = new Rect(p.X < a.X ? a.X - s : a.X, p.Y < a.Y ? a.Y - s : a.Y, s, s);
                }
                Canvas.SetLeft(_drawing, r.X); Canvas.SetTop(_drawing, r.Y);
                _drawing.Width = r.Width; _drawing.Height = r.Height;
                break;
            }
        }
    }

    private void FinishTool()
    {
        var el = _drawing;
        _drawing = null;
        if (el == null) return;
        bool tiny = _tool switch
        {
            Tool.Rect or Tool.Ellipse or Tool.Blur or Tool.Redact => el.Width < 2 && el.Height < 2,
            Tool.Line or Tool.Arrow => (Mouse.GetPosition(_root) - _anchor).Length < 3,
            _ => false,
        };
        if (tiny) { _annotations.Children.Remove(el); return; }

        if (_tool == Tool.Pen || _tool == Tool.Marker)
        {
            // Eén klik = stip
            if (_penSegment!.Points.Count == 1) _penSegment.Points.Add(new Point(_anchor.X + 0.01, _anchor.Y));
            ((Path)el).Data.Freeze();
            _penFigure = null; _penSegment = null;
        }
        if (_tool == Tool.Blur)
        {
            _annotations.Children.Remove(el);
            var r = new Rect(Canvas.GetLeft(el), Canvas.GetTop(el), el.Width, el.Height);
            r.Intersect(_sel);
            if (r.IsEmpty || r.Width < 2 || r.Height < 2) return;
            el = CreateBlur(r);
            _annotations.Children.Add(el);
        }
        if (_tool == Tool.Redact)
        {
            // Naar buiten afronden op hele fysieke pixels: geen half-dekkende randpixels in de export.
            double x1 = Math.Floor(Canvas.GetLeft(el) * Sx) / Sx, y1 = Math.Floor(Canvas.GetTop(el) * Sy) / Sy;
            double x2 = Math.Ceiling((Canvas.GetLeft(el) + el.Width) * Sx) / Sx, y2 = Math.Ceiling((Canvas.GetTop(el) + el.Height) * Sy) / Sy;
            Canvas.SetLeft(el, x1); Canvas.SetTop(el, y1);
            el.Width = x2 - x1; el.Height = y2 - y1;
        }
        if (_tool is Tool.Pen or Tool.Line or Tool.Arrow or Tool.Rect or Tool.Ellipse) ApplyContrast(el);
        PushHistory(new() { Change.Add(el) });
    }

    private static Point Snap45(Point a, Point p)
    {
        var v = p - a;
        double ang = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4);
        double len = v.Length;
        return new Point(a.X + Math.Cos(ang) * len, a.Y + Math.Sin(ang) * len);
    }

    private static Geometry ArrowGeometry(Point a, Point b, double w)
    {
        var v = b - a;
        double len = v.Length;
        var g = new PathGeometry();
        if (len < 0.5) return g;
        v /= len;
        double headLen = Math.Min(len * 0.8, Math.Max(10, w * 3.5 + 6));
        double headW = headLen * 0.62;
        var n = new Vector(-v.Y, v.X);
        var baseP = b - v * headLen;
        var shaftEnd = b - v * (headLen * 0.8);
        g.Figures.Add(new PathFigure(a, new[] { new LineSegment(shaftEnd, true) }, false) { IsFilled = false });
        g.Figures.Add(new PathFigure(b, new PathSegment[] { new LineSegment(baseP + n * headW / 2, true), new LineSegment(baseP - n * headW / 2, true) }, true) { IsFilled = true });
        return g;
    }

    private FrameworkElement CreateBlur(Rect r)
    {
        var pr = ToPhysical(r);
        const int pad = 24;
        int x = Math.Max(0, pr.X - pad), y = Math.Max(0, pr.Y - pad);
        int x2 = Math.Min(_shot.Image.PixelWidth, pr.X + pr.Width + pad), y2 = Math.Min(_shot.Image.PixelHeight, pr.Y + pr.Height + pad);
        var padded = new Int32Rect(x, y, x2 - x, y2 - y);

        // Sterk verkleinen = informatie echt weg (niet terug te rekenen), daarna zacht vergroten + vervagen.
        int block = Math.Max(4, (int)Math.Round(Math.Min(14, Math.Min(pr.Width, pr.Height) / 3.0)));
        double f = 1.0 / block;
        BitmapSource small = new TransformedBitmap(new CroppedBitmap(_shot.Image, padded), new ScaleTransform(Math.Max(f, 1.0 / padded.Width), Math.Max(f, 1.0 / padded.Height)));
        small = new WriteableBitmap(small); small.Freeze();

        var img = new Image { Source = small, Stretch = Stretch.Fill, Width = padded.Width / Sx, Height = padded.Height / Sy, Effect = new BlurEffect { Radius = Math.Max(4, block / Sx), KernelType = KernelType.Gaussian } };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.Linear);
        var c = new Canvas { Width = r.Width, Height = r.Height, ClipToBounds = true, Background = Brushes.Gray, Tag = "blur" };
        Canvas.SetLeft(img, (padded.X - pr.X) / Sx); Canvas.SetTop(img, (padded.Y - pr.Y) / Sy);
        c.Children.Add(img);
        Canvas.SetLeft(c, r.X); Canvas.SetTop(c, r.Y);
        return c;
    }

    private void PlaceNumber(Point p)
    {
        int next = _annotations.Children.OfType<FrameworkElement>().Count(e => e.Tag is int) + 1;
        double d = Math.Round(18 + StrokeWidth * 2);
        bool light = _color.R * 0.299 + _color.G * 0.587 + _color.B * 0.114 > 170;
        var g = new Grid { Width = d, Height = d, Tag = next };
        _numberSeq[g] = ++_seqCounter;
        g.Children.Add(new Ellipse { Fill = ColorBrush, Stroke = new SolidColorBrush(light ? Color.FromArgb(0x80, 0, 0, 0) : Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)), StrokeThickness = Math.Max(1, d / 16) });
        g.Children.Add(new TextBlock
        {
            Text = next.ToString(), Foreground = light ? Brushes.Black : Brushes.White, FontWeight = FontWeights.Bold,
            FontFamily = new FontFamily("Segoe UI"), FontSize = d * (next >= 10 ? 0.46 : 0.56),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, d * 0.04),
        });
        Canvas.SetLeft(g, p.X - d / 2); Canvas.SetTop(g, p.Y - d / 2);
        _annotations.Children.Add(g);
        PushHistory(new() { Change.Add(g) });
    }

    private void StartText(Point p)
    {
        // Bestaande tekst aanklikken = opnieuw bewerken
        var hit = HitAnnotation(p, 1);
        if (hit is TextBox existing)
        {
            BeginEditText(existing, isNew: false);
            return;
        }
        var tb = new TextBox
        {
            FontSize = FontSizeForLevel(),
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            Foreground = ColorBrush,
            Background = Brushes.Transparent,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            Padding = new Thickness(0),
            MinWidth = 12,
        };
        Canvas.SetLeft(tb, p.X - 3);
        Canvas.SetTop(tb, p.Y - tb.FontSize * 0.7);
        _annotations.Children.Add(tb);
        BeginEditText(tb, isNew: true);
    }

    private string _textBefore = "";
    private bool _textIsNew;

    private void BeginEditText(TextBox tb, bool isNew)
    {
        _editingText = tb;
        _textIsNew = isNew;
        _textBefore = tb.Text;
        tb.IsReadOnly = false;
        tb.Focusable = true;
        tb.IsHitTestVisible = true;
        tb.ForceCursor = false;
        tb.Cursor = Cursors.IBeam;
        tb.BorderThickness = new Thickness(1);
        tb.BorderBrush = new SolidColorBrush(Color.FromArgb(0xA0, 0x80, 0x80, 0x80));
        tb.CaretBrush = tb.Foreground;
        Dispatcher.BeginInvoke(() => { tb.Focus(); Keyboard.Focus(tb); tb.CaretIndex = tb.Text.Length; }, DispatcherPriority.Input);
    }

    private void CommitText()
    {
        var tb = _editingText;
        if (tb == null) return;
        _editingText = null;
        tb.BorderBrush = Brushes.Transparent;
        tb.IsReadOnly = true;
        tb.Focusable = false;
        // Bevestigde tekst volgt de cursor van het venster (verplaatsen/tool), niet de I-balk van het tekstvak.
        tb.SetBinding(CursorProperty, new System.Windows.Data.Binding(nameof(Cursor)) { Source = this });
        tb.ForceCursor = true;
        tb.CaretBrush = Brushes.Transparent;
        tb.Select(0, 0);
        Keyboard.Focus(this);
        if (string.IsNullOrWhiteSpace(tb.Text))
        {
            int ti = _annotations.Children.IndexOf(tb);
            _annotations.Children.Remove(tb);
            if (!_textIsNew) PushHistory(new() { Change.Remove(tb, ti) });
            return;
        }
        ApplyContrast(tb);
        if (_textIsNew) PushHistory(new() { Change.Add(tb) });
        // Tekstwijzigingen aan bestaande tekst worden niet apart in de geschiedenis gezet.
    }

    private UIElement? HitAnnotation(Point p, double radius)
    {
        UIElement? found = null;
        var parms = new GeometryHitTestParameters(new EllipseGeometry(p, radius, radius));
        VisualTreeHelper.HitTest(_annotations, null, r =>
        {
            var d = r.VisualHit as DependencyObject;
            while (d != null && !ReferenceEquals(VisualTreeHelper.GetParent(d), _annotations)) d = VisualTreeHelper.GetParent(d);
            if (d is UIElement el && !ReferenceEquals(el, _editingText)) { found = el; return HitTestResultBehavior.Stop; }
            return HitTestResultBehavior.Continue;
        }, parms);
        return found;
    }

    private void EraseAt(Point p)
    {
        // Bovenste object eerst (laatst getekend)
        UIElement? hit;
        while ((hit = HitAnnotation(p, Math.Max(4, StrokeWidth))) != null)
        {
            int hi = _annotations.Children.IndexOf(hit);
            _annotations.Children.Remove(hit);
            _eraseBatch.Add(Change.Remove(hit, hi));
        }
    }

    // ---------------------------------------------------------------- geschiedenis

    /// <summary>Eén wijziging in de geschiedenis: object toegevoegd, verwijderd of verplaatst (Moved ≠ 0).</summary>
    /// <remarks>Index = plek in de stapel, zodat ongedaan maken de volgorde (wat ligt bovenop) herstelt.</remarks>
    private readonly record struct Change(UIElement El, bool Added, Vector Moved, int Index)
    {
        public static Change Add(UIElement e, int index = -1) => new(e, true, default, index);
        public static Change Remove(UIElement e, int index) => new(e, false, default, index);
        public static Change Move(UIElement e, Vector v) => new(e, false, v, -1);
        public bool IsMove => Moved != default;
    }

    private void InsertAt(UIElement el, int index)
    {
        if (index < 0 || index > _annotations.Children.Count) _annotations.Children.Add(el);
        else _annotations.Children.Insert(index, el);
    }

    private void PushHistory(List<Change> step)
    {
        _undo.Push(step);
        _redo.Clear();
        RefreshUndoButtons();
    }

    private void Undo()
    {
        CommitText();
        if (_undo.Count == 0) return;
        var step = _undo.Pop();
        for (int i = step.Count - 1; i >= 0; i--)
        {
            var c = step[i];
            if (c.IsMove) Offset(c.El, -c.Moved);
            else if (c.Added) _annotations.Children.Remove(c.El); else InsertAt(c.El, c.Index);
        }
        _redo.Push(step);
        RefreshUndoButtons();
    }

    private void Redo()
    {
        CommitText();
        if (_redo.Count == 0) return;
        var step = _redo.Pop();
        foreach (var c in step)
        {
            if (c.IsMove) Offset(c.El, c.Moved);
            else if (c.Added) InsertAt(c.El, c.Index); else _annotations.Children.Remove(c.El);
        }
        _undo.Push(step);
        RefreshUndoButtons();
    }

    // ---------------------------------------------------------------- nummering

    private readonly Dictionary<FrameworkElement, int> _numberSeq = new();
    private int _seqCounter;

    /// <summary>Nummers altijd doorlopend 1, 2, 3… in volgorde van plaatsen, ook na wissen of ongedaan maken.</summary>
    private void Renumber()
    {
        var nums = _annotations.Children.OfType<Grid>().Where(g => g.Tag is int)
            .OrderBy(g => _numberSeq.TryGetValue(g, out var s) ? s : int.MaxValue).ToList();
        for (int i = 0; i < nums.Count; i++)
        {
            var g = nums[i]; int n = i + 1;
            if (g.Tag is int cur && cur == n) continue;
            g.Tag = n;
            if (g.Children.OfType<TextBlock>().FirstOrDefault() is { } tb)
            {
                tb.Text = n.ToString();
                tb.FontSize = g.Width * (n >= 10 ? 0.46 : 0.56);
            }
        }
    }

    // ---------------------------------------------------------------- contrast

    /// <summary>
    /// Geeft tekst en lijnen een dunne lichte of donkere rand als de kleur slecht afsteekt tegen wat eronder zit
    /// (bijv. zwarte tekst op een donkere titelbalk). Bij genoeg contrast blijft het object zoals het is.
    /// </summary>
    private readonly HashSet<FrameworkElement> _contrastable = new();

    private void ApplyContrast(FrameworkElement el)
    {
        _contrastable.Add(el);
        try
        {
            _annotations.UpdateLayout();
            var b = el.TransformToAncestor(_annotations).TransformBounds(VisualTreeHelper.GetDescendantBounds(el));
            b.Intersect(new Rect(0, 0, W, H));
            if (b.IsEmpty || b.Width < 1 || b.Height < 1) return;
            var pr = ToPhysical(b);
            if (pr.Width < 1 || pr.Height < 1) return;
            BitmapSource area = new CroppedBitmap(_shot.Image, pr);
            double f = Math.Min(1.0, 48.0 / Math.Max(pr.Width, pr.Height));
            if (f < 1) area = new TransformedBitmap(area, new ScaleTransform(f, f));
            var bgra = new FormatConvertedBitmap(area, PixelFormats.Bgra32, null, 0);
            int stride = bgra.PixelWidth * 4;
            var px = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(px, stride, 0);
            double sum = 0; int count = 0;
            for (int i = 0; i + 3 < px.Length; i += 4) { sum += Luminance(px[i + 2], px[i + 1], px[i]); count++; }
            if (count == 0) return;
            double bg = sum / count;
            var c = el switch
            {
                TextBox { Foreground: SolidColorBrush sb } => sb.Color,
                Shape { Stroke: SolidColorBrush sb } => sb.Color,
                Shape { Fill: SolidColorBrush sb } => sb.Color,
                _ => _color,
            };
            double fg = Luminance(c.R, c.G, c.B);
            double ratio = (Math.Max(fg, bg) + 0.05) / (Math.Min(fg, bg) + 0.05);
            if (ratio >= 2.5) { el.Effect = null; return; }
            el.Effect = new DropShadowEffect
            {
                Color = fg > 0.35 ? Colors.Black : Colors.White,
                ShadowDepth = 0,
                BlurRadius = el is TextBox ? 4 : 3,
                Opacity = 0.95,
            };
        }
        catch (Exception ex) { App.Log(ex); }
    }

    /// <summary>Relatieve luminantie (WCAG), 0 = zwart, 1 = wit.</summary>
    private static double Luminance(byte r, byte g, byte b)
    {
        static double L(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(r) + 0.7152 * L(g) + 0.0722 * L(b);
    }

    // ---------------------------------------------------------------- privacy

    private bool _scanning;

    /// <summary>Zoekt met OCR naar e-mailadressen, telefoonnummers, IBAN's, BSN's, enz. en schermt ze zwart af (één stap ongedaan maken).</summary>
    private async void RedactSensitive()
    {
        if (!_hasSelection || _scanning || _mode != OverlayMode.Edit) return;
        CommitText();
        _scanning = true;
        var at = new Point(_sel.X, _sel.Y);
        ShowHint(L.T("privacy.busy"), at, 30);
        Cursor = Cursors.Wait;
        _afterScan = null;
        var sel = _sel;
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Background); // eerst de melding tekenen
            var pr = ToPhysical(_sel);
            // Twee keer lezen op verschillende vergroting: OCR laat soms een cijfer weg, maar zelden twee keer hetzelfde.
            // Grote selecties minder ver vergroten (geheugen, vooral op RDS).
            var found = new List<Rect>(); // in pixels van de selectie
            var read = new List<Rect>();  // alle herkende woorden
            foreach (double up in (double)pr.Width * pr.Height <= 2_500_000 ? new[] { 2.0, 3.0 } : new[] { 1.0, 1.5 })
            {
                var ocr = await ImageActions.RunOcr(new CroppedBitmap(_shot.Image, pr), up);
                if (_session.IsClosed) return;
                if (!_hasSelection || _sel != sel) { _hint.Visibility = Visibility.Collapsed; return; }
                if (ocr == null) { ShowHint(L.T("ocr.noLang"), at, 3); return; }
                var (res, scale) = ocr.Value;
                var lines = res.Lines.Select(l => (IReadOnlyList<Sensitive.Word>)l.Words
                    .Select(w => new Sensitive.Word(w.Text, new Rect(w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height))).ToList());
                Rect Unscale(Rect r) => new(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale);
                read.AddRange(res.Lines.SelectMany(l => l.Words)
                    .Select(w => Unscale(new Rect(w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height))));
                foreach (var r in Sensitive.Find(lines)) Sensitive.Merge(found, Unscale(r));
            }

            // Tekst die OCR heeft overgeslagen (regels met "1111") alsnog lezen.
            var bgra = new FormatConvertedBitmap(new CroppedBitmap(_shot.Image, pr), PixelFormats.Bgra32, null, 0);
            int pw = bgra.PixelWidth, ph = bgra.PixelHeight;
            var pixels = new byte[pw * 4 * ph];
            bgra.CopyPixels(pixels, pw * 4, 0);
            var (contrast, missed) = await System.Threading.Tasks.Task.Run(() =>
            {
                var c = MissedText.Contrast(pixels, pw, ph);
                return (c, MissedText.FindLines(c, pw, ph, read));
            });
            if (_session.IsClosed) return;
            if (missed.Count > 0 && await ImageActions.RunOcr(MissedText.Render(contrast, pw, ph, missed)) is var (again, k))
            {
                var words = again.Lines.SelectMany(l => l.Words)
                    .Select(w => new Sensitive.Word(w.Text, new Rect(w.BoundingRect.X / k, w.BoundingRect.Y / k, w.BoundingRect.Width / k, w.BoundingRect.Height / k)));
                foreach (var r in Sensitive.Find(MissedText.MapBack(words, missed))) Sensitive.Merge(found, r);
            }
            if (_session.IsClosed) return;
            if (!_hasSelection || _sel != sel) { _hint.Visibility = Visibility.Collapsed; return; }
            var step = new List<Change>();
            foreach (var r in found)
            {
                // Pixels van de selectie → fysieke pixels van het scherm, 3 px marge, afgerond naar buiten → DIP's
                double x1 = Math.Floor(pr.X + r.X - 3), y1 = Math.Floor(pr.Y + r.Y - 3);
                double x2 = Math.Ceiling(pr.X + r.Right + 3), y2 = Math.Ceiling(pr.Y + r.Bottom + 3);
                var box = new Rect(new Point(x1 / Sx, y1 / Sy), new Point(x2 / Sx, y2 / Sy));
                box.Intersect(_sel);
                if (box.IsEmpty || box.Width < 1 || box.Height < 1 || IsRedacted(box)) continue;
                var rect = new Rectangle { Fill = Brushes.Black, Tag = "redact", Width = box.Width, Height = box.Height };
                Canvas.SetLeft(rect, box.X); Canvas.SetTop(rect, box.Y);
                _annotations.Children.Add(rect);
                step.Add(Change.Add(rect));
            }
            if (step.Count > 0) PushHistory(step);
            ShowHint(step.Count switch
            {
                0 => L.T("privacy.none"),
                1 => L.T("privacy.one"),
                _ => L.F("privacy.many", step.Count),
            }, at, 4);
        }
        catch (Exception ex) { App.Log(ex); ShowHint(L.F("ocr.failed", ex.Message), at, 4); }
        finally
        {
            _scanning = false;
            if (!_session.IsClosed) Cursor = ToolCursor();
            var then = _afterScan;
            _afterScan = null;
            if (then != null && !_session.IsClosed) then();
        }
    }

    /// <summary>Ligt dit gebied al helemaal onder een zwart vlak?</summary>
    private bool IsRedacted(Rect box)
    {
        foreach (var fe in _annotations.Children.OfType<Rectangle>())
        {
            if (fe.Tag as string != "redact") continue;
            var t = Translation(fe);
            var r = new Rect(Canvas.GetLeft(fe) + t.X, Canvas.GetTop(fe) + t.Y, fe.Width, fe.Height);
            r.Inflate(1, 1);
            if (r.Contains(box)) return true;
        }
        return false;
    }

    private void RefreshUndoButtons()
    {
        Renumber();
        _undoBtn.Enabled = _undo.Count > 0;
        _redoBtn.Enabled = _redo.Count > 0;
    }

    // ---------------------------------------------------------------- export en acties

    /// <summary>De selectie inclusief bewerkingen als bitmap in fysieke pixels.</summary>
    public BitmapSource Export(bool withAnnotations = true)
    {
        CommitText();
        var pr = ToPhysical(_sel);
        BitmapSource result;
        if (!withAnnotations || _annotations.Children.Count == 0)
        {
            result = new CroppedBitmap(_shot.Image, pr);
        }
        else
        {
            var rtb = new RenderTargetBitmap(_shot.Bounds.Width, _shot.Bounds.Height, 96 * Sx, 96 * Sy, PixelFormats.Pbgra32);
            rtb.Render(_content);
            result = new FormatConvertedBitmap(new CroppedBitmap(rtb, pr), PixelFormats.Bgr32, null, 0);
        }
        var wb = new WriteableBitmap(result);
        wb.Freeze();
        _session.RememberRegion(this, pr);
        return wb;
    }

    public Int32Rect SelectionPhysical => ToPhysical(_sel);

    private Action? _afterScan;

    /// <summary>Exporteren tijdens de privacy-scan zou de afschermingen missen: dan pas na de scan uitvoeren.</summary>
    private bool DeferWhileScanning(Action action)
    {
        if (!_scanning) return false;
        _afterScan = action;
        return true;
    }

    private void CopyAction()
    {
        if (!_hasSelection || DeferWhileScanning(CopyAction)) return;
        var img = Export();
        _session.Close();
        bool ok = ImageActions.Copy(img);
        Toast.Show(L.T(ok ? "toast.copied" : "toast.busy"), ok);
    }

    private void SaveAction()
    {
        if (!_hasSelection || DeferWhileScanning(SaveAction)) return;
        var img = Export();
        string? path;
        try
        {
            _session.SetTopmost(false);
            path = ImageActions.Save(img, _settings, this, _session.AppName);
        }
        catch (Exception ex)
        {
            _session.SetTopmost(true);
            MessageBox.Show(this, L.F("err.save", ex.Message), AppInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (path == null) { _session.SetTopmost(true); Activate(); return; }
        _session.Close();
        Toast.Show(L.F("toast.saved", System.IO.Path.GetFileName(path)), true, path);
    }

    private void PrintAction()
    {
        if (!_hasSelection || DeferWhileScanning(PrintAction)) return;
        var img = Export();
        _session.Close();
        try { ImageActions.Print(img); }
        catch (Exception ex) { MessageBox.Show(L.F("err.print", ex.Message), AppInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void PinAction()
    {
        if (!_hasSelection || DeferWhileScanning(PinAction)) return;
        var img = Export();
        var pr = ToPhysical(_sel);
        _session.Close();
        new PinWindow(img, new Point(_shot.Bounds.X + pr.X, _shot.Bounds.Y + pr.Y), _session.AppName).Show();
    }

    private async void OcrAction()
    {
        if (!_hasSelection) return;
        var img = Export(withAnnotations: false);
        _session.Close();
        try
        {
            var text = await ImageActions.RecognizeText(img);
            if (text == null) Toast.Show(L.T("ocr.noLang"), false);
            else if (text.Length == 0) Toast.Show(L.T("ocr.none"), false);
            else
            {
                bool ok = ImageActions.CopyText(text);
                int lines = text.Split('\n').Length;
                Toast.Show(ok ? (lines == 1 ? L.T("ocr.one") : L.F("ocr.many", lines)) : L.T("toast.busy"), ok);
            }
        }
        catch (Exception ex) { Toast.Show(L.F("ocr.failed", ex.Message), false); }
    }

    private static Color ParseColor(string s)
    {
        try { return (Color)ColorConverter.ConvertFromString(s); } catch { return Color.FromRgb(0xE5, 0x39, 0x35); }
    }
}
