using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glimp;

/// <summary>
/// Windows OCR slaat een hele regel over zodra er "1111" in staat (het ziet de streepjes vermoedelijk niet als tekst).
/// Voor de privacy-scan is dat gevaarlijk. Deze klasse zoekt tekst die OCR niet heeft teruggegeven, tekent die opnieuw
/// met een 8 op de plek van elke 1 in zo'n reeks (dat leest OCR wel) en zet na het lezen de enen terug.
/// </summary>
public static class MissedText
{
    private const int MaxLines = 120, MaxGlyphs = 4000, Pad = 24;
    private const double GlyphHeight = 28; // hoogte van een cijfer in de nieuwe afbeelding

    /// <summary>Eén regel losse tekens: per teken de kolommen in de bron, en na Render ook in de nieuwe afbeelding.</summary>
    public sealed class Line
    {
        public int Top, Bottom;
        public double Height;                               // gewone tekenhoogte
        public List<(int x0, int x1)> Glyphs = new();
        public List<bool> Ones = new();                     // hoort dit teken bij een reeks enen?
        public List<(double x0, double x1)> Drawn = new();
        public double DrawnTop, DrawnBottom;
    }

    /// <summary>Contrast met de plaatselijke achtergrond (0-255) per pixel; werkt voor lichte en donkere vlakken.</summary>
    public static byte[] Contrast(byte[] bgra, int w, int h)
    {
        const int tile = 48;
        var gray = new byte[w * h];
        for (int i = 0; i < gray.Length; i++)
            gray[i] = (byte)((bgra[i * 4] * 29 + bgra[i * 4 + 1] * 150 + bgra[i * 4 + 2] * 77) >> 8);
        var result = new byte[w * h];
        var hist = new int[32];
        for (int ty = 0; ty < h; ty += tile)
            for (int tx = 0; tx < w; tx += tile)
            {
                int x2 = Math.Min(w, tx + tile), y2 = Math.Min(h, ty + tile);
                Array.Clear(hist, 0, hist.Length);
                for (int y = ty; y < y2; y++) for (int x = tx; x < x2; x++) hist[gray[y * w + x] >> 3]++;
                int best = 0;
                for (int i = 1; i < hist.Length; i++) if (hist[i] > hist[best]) best = i;
                int bg = best * 8 + 4;
                for (int y = ty; y < y2; y++)
                    for (int x = tx; x < x2; x++) result[y * w + x] = (byte)Math.Max(0, Math.Abs(gray[y * w + x] - bg) - 4);
            }
        return result;
    }

    /// <summary>Regels van losse, ongeveer even hoge tekens die niet onder al herkende woorden vallen.</summary>
    public static List<Line> FindLines(byte[] contrast, int w, int h, IEnumerable<Rect> covered)
    {
        var ink = new bool[w * h];
        for (int i = 0; i < ink.Length; i++) ink[i] = contrast[i] > 60;
        foreach (var c in covered)
        {
            int x1 = Math.Max(0, (int)c.X - 2), x2 = Math.Min(w, (int)Math.Ceiling(c.Right) + 2);
            int y1 = Math.Max(0, (int)c.Y - 2), y2 = Math.Min(h, (int)Math.Ceiling(c.Bottom) + 2);
            for (int y = y1; y < y2; y++) for (int x = x1; x < x2; x++) ink[y * w + x] = false;
        }

        var glyphs = Components(ink, w, h).OrderBy(r => r.X).ToList();
        var chains = new List<List<Int32Rect>>();
        foreach (var g in glyphs)
        {
            List<Int32Rect>? home = null;
            int nearest = int.MaxValue;
            foreach (var chain in chains)
            {
                var last = chain[chain.Count - 1];
                // Vergelijken met de laatste tekens samen: een @ of p is veel hoger dan de a ernaast.
                int top = int.MaxValue, bottom = 0;
                for (int i = Math.Max(0, chain.Count - 5); i < chain.Count; i++) { top = Math.Min(top, chain[i].Y); bottom = Math.Max(bottom, chain[i].Y + chain[i].Height); }
                int gap = g.X - (last.X + last.Width), size = Math.Max(bottom - top, g.Height);
                int overlap = Math.Min(bottom, g.Y + g.Height) - Math.Max(top, g.Y);
                if (gap > size * 1.3 || overlap < 0.6 * Math.Min(bottom - top, g.Height) || size > 3.3 * Math.Min(bottom - top, g.Height)) continue;
                if (gap < nearest) { nearest = gap; home = chain; }
            }
            if (home == null) chains.Add(new List<Int32Rect> { g }); else home.Add(g);
        }

        var lines = new List<Line>();
        int total = 0;
        foreach (var chain in chains.Where(c => c.Count >= 4).OrderByDescending(c => c.Count))
        {
            int x1 = chain.Min(r => r.X), x2 = chain.Max(r => r.X + r.Width);
            var line = new Line
            {
                Top = chain.Min(r => r.Y), Bottom = chain.Max(r => r.Y + r.Height),
                Height = chain.Select(r => r.Height).OrderBy(v => v).ElementAt(chain.Count * 3 / 4),
            };
            // Tekens scheiden op lege kolommen; zo blijven punten op de i en accenten bij hun letter.
            int start = -1;
            for (int x = x1; x <= x2; x++)
            {
                bool any = false;
                if (x < x2) for (int y = line.Top; y < line.Bottom && !any; y++) any = ink[y * w + x];
                if (any && start < 0) start = x;
                if (!any && start >= 0) { line.Glyphs.Add((start, x)); start = -1; }
            }
            if (line.Glyphs.Count < 4 || line.Height < 6) continue;
            MarkOnes(line, contrast, w);
            total += line.Glyphs.Count;
            if (lines.Count >= MaxLines || total > MaxGlyphs) break;
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>Aaneengesloten vlekjes met het formaat van een schermteken (of een paar tekens die elkaar raken).</summary>
    private static List<Int32Rect> Components(bool[] ink, int w, int h)
    {
        var seen = new bool[ink.Length];
        var stack = new Stack<int>();
        var list = new List<Int32Rect>();
        for (int i = 0; i < ink.Length; i++)
        {
            if (!ink[i] || seen[i]) continue;
            int x1 = w, x2 = 0, y1 = h, y2 = 0;
            seen[i] = true; stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), x = p % w, y = p / w;
                x1 = Math.Min(x1, x); x2 = Math.Max(x2, x); y1 = Math.Min(y1, y); y2 = Math.Max(y2, y);
                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                    for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                    {
                        int q = ny * w + nx;
                        if (ink[q] && !seen[q]) { seen[q] = true; stack.Push(q); }
                    }
            }
            int gw = x2 - x1 + 1, gh = y2 - y1 + 1;
            if (gh is >= 4 and <= 90 && gw <= gh * 6) list.Add(new Int32Rect(x1, y1, gw, gh));
        }
        return list;
    }

    /// <summary>Drie of meer gelijke, smalle, hoge tekens achter elkaar: dat zijn enen (of l'en, wat voor een nummer hetzelfde is).</summary>
    private static void MarkOnes(Line line, byte[] contrast, int w)
    {
        int n = line.Glyphs.Count;
        for (int i = 0; i < n; i++) line.Ones.Add(false);
        for (int i = 0; i < n;)
        {
            int j = i + 1;
            if (IsStroke(line, i, contrast, w)) while (j < n && Same(line, i, j, contrast, w)) j++;
            if (j - i >= 3) for (int k = i; k < j; k++) line.Ones[k] = true;
            i = j;
        }
    }

    private static bool IsStroke(Line line, int i, byte[] contrast, int w)
    {
        var (x0, x1) = line.Glyphs[i];
        if (x1 - x0 > line.Height * 0.75) return false;
        int top = line.Bottom, bottom = line.Top;
        for (int y = line.Top; y < line.Bottom; y++)
            for (int x = x0; x < x1; x++)
                if (contrast[y * w + x] > 60) { top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1); }
        int height = bottom - top;
        if (height < line.Height * 0.85) return false;
        // Een 1 heeft één smalle stam: op elke hoogte onder het vlaggetje precies één kort stukje inkt (een 0 heeft er twee).
        for (int y = top + (int)(height * 0.42); y < top + height * 0.8; y++)
        {
            int runs = 0, wide = 0;
            for (int x = x0; x < x1; x++)
            {
                if (contrast[y * w + x] <= 60) continue;
                if (x == x0 || contrast[y * w + x - 1] <= 60) runs++;
                wide++;
            }
            if (runs != 1 || wide > Math.Max(3, height * 0.32)) return false;
        }
        return true;
    }

    private static bool Same(Line line, int a, int b, byte[] contrast, int w)
    {
        var (a0, a1) = line.Glyphs[a];
        var (b0, b1) = line.Glyphs[b];
        if (Math.Abs((a1 - a0) - (b1 - b0)) > 1) return false;
        // Door subpixels kan hetzelfde teken één kolom verschoven zijn: de beste van drie standen telt.
        double best = double.MaxValue;
        for (int shift = -1; shift <= 1; shift++)
        {
            double diff = 0, sum = 1;
            for (int y = line.Top; y < line.Bottom; y++)
                for (int x = -1; x <= a1 - a0; x++)
                {
                    int xa = a0 + x, xb = b0 + x + shift;
                    int va = xa >= a0 && xa < a1 ? contrast[y * w + xa] : 0, vb = xb >= b0 && xb < b1 ? contrast[y * w + xb] : 0;
                    diff += Math.Abs(va - vb); sum += va + vb;
                }
            best = Math.Min(best, diff / sum);
        }
        return best < 0.35;
    }

    /// <summary>Tekent de regels onder elkaar, zwart op wit, met een 8 in plaats van elke gemarkeerde 1. Alleen op de UI-thread.</summary>
    public static BitmapSource Render(byte[] contrast, int w, int h, List<Line> lines)
    {
        var inverted = new byte[contrast.Length];
        for (int i = 0; i < inverted.Length; i++) inverted[i] = (byte)(255 - Math.Min(255, contrast[i] * 3 / 2));
        var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, inverted, w);
        // Cijfers in Arial zijn 0,716 em hoog.
        var eight = new FormattedText("8", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Arial"), GlyphHeight / 0.716, Brushes.Black, 1);

        double width = 0, top = Pad;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 9000, lines.Sum(l => (l.Bottom - l.Top) * GlyphHeight / l.Height + 2 * Pad) + Pad));
            foreach (var line in lines)
            {
                double k = GlyphHeight / line.Height, lineHeight = (line.Bottom - line.Top) * k, x = Pad;
                line.Drawn.Clear();
                line.DrawnTop = top; line.DrawnBottom = top + lineHeight;
                for (int i = 0; i < line.Glyphs.Count && x < 8900; i++)
                {
                    var (g0, g1) = line.Glyphs[i];
                    double gw = (g1 - g0) * k;
                    if (line.Ones[i])
                    {
                        gw = eight.Width;
                        dc.DrawText(eight, new Point(x, top + StrokeBottom(line, i, contrast, w) * k - eight.Baseline));
                    }
                    else dc.DrawImage(new CroppedBitmap(source, new Int32Rect(g0, line.Top, g1 - g0, line.Bottom - line.Top)), new Rect(x, top, gw, lineHeight));
                    line.Drawn.Add((x, x + gw));
                    x += gw;
                    if (i + 1 == line.Glyphs.Count) break;
                    double gap = (line.Glyphs[i + 1].x0 - g1) * k;
                    // Rond een 1 zit van zichzelf al veel wit; dat zou anders een spatie lijken.
                    if (line.Ones[i] || line.Ones[i + 1]) gap = IsSpace(line, i) ? 16 : 2;
                    else if (IsSpace(line, i)) gap = Math.Max(gap, 16);
                    x += gap;
                }
                width = Math.Max(width, x);
                top += lineHeight + 2 * Pad;
            }
        }
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(Math.Min(9000, width + Pad)), (int)Math.Ceiling(top), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Onderkant van een teken, gerekend vanaf de bovenkant van de regel (een regel kan ook staartletters hebben).</summary>
    private static int StrokeBottom(Line line, int i, byte[] contrast, int w)
    {
        for (int y = line.Bottom - 1; y > line.Top; y--)
            for (int x = line.Glyphs[i].x0; x < line.Glyphs[i].x1; x++)
                if (contrast[y * w + x] > 60) return y + 1 - line.Top;
        return line.Bottom - line.Top;
    }

    /// <summary>Staat er in de bron een spatie na dit teken? De maat is de gewone afstand tussen enen, of tussen de tekens van de regel.</summary>
    private static bool IsSpace(Line line, int i)
    {
        int gap = line.Glyphs[i + 1].x0 - line.Glyphs[i].x1;
        bool ones = line.Ones[i] || line.Ones[i + 1];
        var usual = new List<int>();
        for (int j = 0; j + 1 < line.Glyphs.Count; j++)
            if (!ones || (line.Ones[j] && line.Ones[j + 1])) usual.Add(line.Glyphs[j + 1].x0 - line.Glyphs[j].x1);
        usual.Sort();
        int normal = usual.Count == 0 ? 0 : ones ? usual[0] : usual[usual.Count / 2];
        return gap > normal + Math.Max(2, line.Height * 0.22);
    }

    /// <summary>Zet woorden uit de nieuwe afbeelding om naar woorden op hun plek in de bron, met de enen teruggezet.</summary>
    public static List<IReadOnlyList<Sensitive.Word>> MapBack(IEnumerable<Sensitive.Word> words, List<Line> lines)
    {
        var perLine = lines.ToDictionary(l => l, _ => new List<(int first, int last, string text)>());
        foreach (var word in words)
        {
            double cy = word.Box.Y + word.Box.Height / 2;
            var line = lines.FirstOrDefault(l => cy >= l.DrawnTop - Pad / 2 && cy <= l.DrawnBottom + Pad / 2);
            if (line == null) continue;
            // Een teken hoort bij het woord als zijn midden erin valt.
            int first = line.Drawn.FindIndex(g => (g.x0 + g.x1) / 2 >= word.Box.X), last = line.Drawn.FindLastIndex(g => (g.x0 + g.x1) / 2 <= word.Box.Right);
            if (first < 0 || last < first) continue;
            // Elke reeks geplaatste achten opzoeken en weer enen maken. Niet op volgnummer van het teken:
            // tekens die elkaar raken tellen in de bron als één.
            var text = word.Text.ToCharArray();
            for (int i = first, from = 0; i <= last; i++)
            {
                if (!line.Ones[i]) continue;
                int length = 1;
                while (i + length <= last && line.Ones[i + length]) length++;
                int at = new string(text).IndexOf(new string('8', length), from, StringComparison.Ordinal);
                if (at >= 0) { for (int j = 0; j < length; j++) text[at + j] = '1'; from = at + length; }
                i += length;
            }
            perLine[line].Add((first, last, new string(text)));
        }

        var result = new List<IReadOnlyList<Sensitive.Word>>();
        foreach (var line in lines)
        {
            var merged = new List<(int first, int last, string text)>();
            foreach (var p in perLine[line].OrderBy(p => p.first))
            {
                // OCR knipt nummers soms door; zonder spatie in de bron horen de stukken bij elkaar.
                if (merged.Count > 0 && merged[merged.Count - 1] is var m && p.first == m.last + 1 && !IsSpace(line, m.last))
                    merged[merged.Count - 1] = (m.first, p.last, m.text + p.text);
                else merged.Add(p);
            }
            if (merged.Count > 0)
                result.Add(merged.Select(p => new Sensitive.Word(p.text,
                    new Rect(line.Glyphs[p.first].x0, line.Top, line.Glyphs[p.last].x1 - line.Glyphs[p.first].x0, line.Bottom - line.Top))).ToList());
        }
        return result;
    }
}
