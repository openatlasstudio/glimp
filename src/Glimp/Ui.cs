using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Glimp;

/// <summary>
/// Uiterlijk van de editor: losse, afgeronde knoppen naast en onder de selectie.
/// Actieve tool = blauw gevuld met wit icoon.
/// </summary>
internal static class Theme
{
    public static readonly Color AccentColor = Color.FromRgb(0x1F, 0x6F, 0xD6);
    public static readonly Brush Accent = Freeze(new SolidColorBrush(AccentColor));
    public static readonly Brush AccentHover = Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x7D, 0xE6)));
    public static readonly Brush Tile = Freeze(new SolidColorBrush(Color.FromArgb(0xF2, 0xF4, 0xF4, 0xF4)));
    public static readonly Brush TileHover = Freeze(new SolidColorBrush(Colors.White));
    public static readonly Brush TileBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0, 0, 0)));
    public static readonly Brush HoverBorder = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x1F, 0x6F, 0xD6)));
    public static readonly Brush Danger = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0x3E, 0x3A)));
    public static readonly Brush Icon = Freeze(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A)));
    public static readonly Brush IconOnAccent = Brushes.White;
    public static readonly Brush SeparatorBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)));
    public static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)));
    public static readonly Brush Card = Freeze(new SolidColorBrush(Color.FromRgb(0xFB, 0xFB, 0xFB)));
    public const double ButtonSize = 34;
    public const double Gap = 4;

    public static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public static DropShadowEffect TileShadow() => new() { BlurRadius = 6, ShadowDepth = 1, Direction = 270, Opacity = 0.35, Color = Colors.Black };

    /// <summary>Werkbalk zonder eigen achtergrond: de knoppen zweven los. Transparant (niet null) zodat klikken tussen knoppen niet doorvallen.</summary>
    public static Border Bar(Panel content) => new()
    {
        Background = Brushes.Transparent,
        Child = content,
        Cursor = Cursors.Arrow,
    };

    /// <summary>Kaart voor pop-ups (kleurkiezer).</summary>
    public static Border CardPanel(UIElement content) => new()
    {
        Background = Card,
        BorderBrush = TileBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(6),
        Child = content,
        Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Direction = 270, Opacity = 0.35 },
        Cursor = Cursors.Arrow,
    };

    /// <summary>Extra ruimte tussen groepen knoppen, met een subtiel streepje.</summary>
    public static FrameworkElement Separator(bool vertical) => new Rectangle
    {
        Fill = SeparatorBrush,
        Width = vertical ? 14 : 1,
        Height = vertical ? 1 : 14,
        Margin = vertical ? new Thickness(8, 4, 8, 4) : new Thickness(4, 8, 4, 8),
        IsHitTestVisible = false,
    };

    public static Viewbox IconPath(string data, double size = 19, Brush? brush = null) => new()
    {
        Width = size,
        Height = size,
        Child = new Path
        {
            Data = Geometry.Parse(data),
            Stroke = brush ?? Icon,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 24,
            Height = 24,
            Stretch = Stretch.None,
        },
    };
}

/// <summary>Losse, afgeronde knop met schaduw. Hover: wit met blauwe rand. Actief: blauw met wit icoon.</summary>
internal sealed class ToolButton : Border
{
    private bool _active, _hover, _enabled = true;
    private readonly Path? _icon;
    private readonly Polygon _corner;
    public event Action? Click;

    /// <summary>Rood bij hover (sluiten).</summary>
    public bool IsDanger { get; set; }

    /// <summary>Klein driehoekje rechtsonder: deze knop opent extra opties.</summary>
    public bool HasOptions { get => _corner.Visibility == Visibility.Visible; set => _corner.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    public ToolButton(UIElement content, string tooltip)
    {
        Width = Height = Theme.ButtonSize;
        Margin = new Thickness(Theme.Gap / 2);
        CornerRadius = new CornerRadius(5);
        BorderThickness = new Thickness(1);
        Effect = Theme.TileShadow();
        _icon = (content as Viewbox)?.Child as Path;
        _corner = new Polygon
        {
            Points = new PointCollection { new(6, 0), new(6, 6), new(0, 6) },
            Fill = Theme.Accent,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 2, 2),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        var grid = new Grid();
        grid.Children.Add(new ContentPresenter { Content = content, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        grid.Children.Add(_corner);
        Child = grid;
        ToolTip = tooltip;
        ToolTipService.SetInitialShowDelay(this, 400);
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => { _hover = true; Refresh(); };
        MouseLeave += (_, _) => { _hover = false; Refresh(); };
        MouseLeftButtonDown += (_, e) => { e.Handled = true; };
        MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_enabled) Click?.Invoke(); };
        Refresh();
    }

    public static ToolButton FromIcon(string geometry, string tooltip) => new(Theme.IconPath(geometry), tooltip);

    public bool IsActive { get => _active; set { _active = value; Refresh(); } }
    public bool Enabled { get => _enabled; set { _enabled = value; Refresh(); } }

    private void Refresh()
    {
        bool hover = _hover && _enabled;
        Opacity = _enabled ? 1 : 0.5;
        if (_active)
        {
            Background = hover ? Theme.AccentHover : Theme.Accent;
            BorderBrush = Theme.Accent;
        }
        else if (hover && IsDanger)
        {
            Background = Theme.Danger;
            BorderBrush = Theme.Danger;
        }
        else
        {
            Background = hover ? Theme.TileHover : Theme.Tile;
            BorderBrush = hover ? Theme.HoverBorder : Theme.TileBorder;
        }
        if (_icon != null) _icon.Stroke = _active || (hover && IsDanger) ? Theme.IconOnAccent : Theme.Icon;
        _corner.Fill = _active ? Brushes.White : Theme.Accent;
    }
}
