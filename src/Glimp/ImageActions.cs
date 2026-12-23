using System;
using System.IO;
using System.Linq;
using System.Printing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glimp;

public static class ImageActions
{
    public static bool Copy(BitmapSource img)
    {
        var png = new MemoryStream();
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        enc.Save(png);
        var data = new DataObject();
        data.SetImage(img);
        data.SetData("PNG", png, false);
        return RetryClipboard(() => Clipboard.SetDataObject(data, true));
    }

    public static bool CopyText(string text) => RetryClipboard(() => Clipboard.SetText(text));

    // Op RDS houdt rdpclip het klembord soms even vast: een paar keer opnieuw proberen.
    private static bool RetryClipboard(Action a)
    {
        for (int i = 0; i < 10; i++)
        {
            try { a(); return true; }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(60); }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(60); }
        }
        return false;
    }

    public static void SaveToFile(BitmapSource img, string path)
    {
        BitmapEncoder enc = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 92 },
            ".bmp" => new BmpBitmapEncoder(),
            _ => new PngBitmapEncoder(),
        };
        enc.Frames.Add(BitmapFrame.Create(img));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>Opslaan met dialoog (of direct, bij "snel opslaan"). Geeft het pad terug of null bij annuleren.</summary>
    public static string? Save(BitmapSource img, Settings s, Window? owner, string? app = null)
    {
        string folder = s.EffectiveSaveFolder;
        string name = s.BuildFileName(app);
        string path;
        if (s.QuickSave)
        {
            path = UniquePath(Path.Combine(folder, name));
        }
        else
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = L.T("save.title"),
                InitialDirectory = folder,
                FileName = name,
                Filter = L.T("save.filter"),
                FilterIndex = s.Format == "jpg" ? 2 : s.Format == "bmp" ? 3 : 1,
                AddExtension = true,
                OverwritePrompt = true,
            };
            bool ok = owner != null ? dlg.ShowDialog(owner) == true : dlg.ShowDialog() == true;
            if (!ok) return null;
            path = dlg.FileName;
            s.LastFolder = Path.GetDirectoryName(path) ?? folder;
            s.Format = dlg.FilterIndex == 2 ? "jpg" : dlg.FilterIndex == 3 ? "bmp" : "png";
            s.Save();
        }
        SaveToFile(img, path);
        return path;
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!, stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            var p = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
    }

    public static void Print(BitmapSource img)
    {
        var dlg = new PrintDialog();
        try
        {
            dlg.PrintTicket.PageOrientation = img.PixelWidth > img.PixelHeight ? PageOrientation.Landscape : PageOrientation.Portrait;
        }
        catch { }
        // De overlay is al dicht: een onzichtbaar hulpvenster op de voorgrond zorgt dat de printdialoog
        // daarvoor verschijnt (PrintDialog neemt het actieve venster als eigenaar) en niet achter andere programma's.
        var owner = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Opacity = 0,
            ShowInTaskbar = false, Width = 1, Height = 1, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000,
        };
        bool? ok;
        try
        {
            owner.Show();
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(owner).Handle);
            owner.Activate();
            ok = dlg.ShowDialog();
        }
        finally { owner.Close(); }
        if (ok != true) return;

        double pw = dlg.PrintableAreaWidth, ph = dlg.PrintableAreaHeight;
        var caps = dlg.PrintQueue.GetPrintCapabilities(dlg.PrintTicket);
        double ox = caps.PageImageableArea?.OriginWidth ?? 0, oy = caps.PageImageableArea?.OriginHeight ?? 0;
        double aw = caps.PageImageableArea?.ExtentWidth ?? pw, ah = caps.PageImageableArea?.ExtentHeight ?? ph;
        const double margin = 24; // 1/4 inch extra
        aw -= margin * 2; ah -= margin * 2;

        // Nooit groter afdrukken dan op het scherm (96 dpi), wel verkleinen als het niet past.
        double w = img.PixelWidth, h = img.PixelHeight;
        double f = Math.Min(1.0, Math.Min(aw / w, ah / h));
        var image = new Image { Source = img, Width = w * f, Height = h * f, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

        var page = new FixedPage { Width = pw, Height = ph };
        FixedPage.SetLeft(image, ox + margin);
        FixedPage.SetTop(image, oy + margin);
        page.Children.Add(image);
        var content = new PageContent();
        ((System.Windows.Markup.IAddChild)content).AddChild(page);
        var doc = new FixedDocument();
        doc.DocumentPaginator.PageSize = new Size(pw, ph);
        doc.Pages.Add(content);
        dlg.PrintDocument(doc.DocumentPaginator, AppInfo.DisplayName);
    }

    /// <summary>Lokale tekstherkenning met de ingebouwde Windows OCR (geen internet nodig).</summary>
    public static async Task<string?> RecognizeText(BitmapSource img)
    {
        var ocr = await RunOcr(img);
        if (ocr == null) return null;
        return string.Join(Environment.NewLine, ocr.Value.result.Lines.Select(l => l.Text)).Trim();
    }

    /// <summary>
    /// Windows OCR op een afbeelding. Geeft het resultaat en de schaal t.o.v. het origineel
    /// (woordposities delen door scale = pixels in img), of null als er geen OCR-taal is.
    /// minScale vergroot de afbeelding vooraf; kleine schermtekst wordt dan beter gelezen.
    /// </summary>
    public static async Task<(Windows.Media.Ocr.OcrResult result, double scale)?> RunOcr(BitmapSource img, double minScale = 1)
    {
        var engine = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
                     ?? Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages
                         .Select(Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage).FirstOrDefault(e => e != null);
        if (engine == null) return null;

        // Kleine uitsneden vergroten: Windows OCR leest dan veel beter.
        double scale = minScale;
        if (img.PixelHeight * scale < 120 || img.PixelWidth * scale < 120)
            scale = Math.Min(4.0, Math.Max(120.0 / img.PixelHeight, 120.0 / img.PixelWidth));
        double max = Windows.Media.Ocr.OcrEngine.MaxImageDimension;
        if (Math.Max(img.PixelWidth, img.PixelHeight) * scale > max)
            scale = max / Math.Max(img.PixelWidth, img.PixelHeight);
        BitmapSource src = Math.Abs(scale - 1) < 0.001 ? img : new TransformedBitmap(img, new ScaleTransform(scale, scale));

        var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int stride = bgra.PixelWidth * 4;
        var pixels = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(pixels, stride, 0);
        using var sb = new Windows.Graphics.Imaging.SoftwareBitmap(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, bgra.PixelWidth, bgra.PixelHeight, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
        sb.CopyFromBuffer(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(pixels));

        // Werkelijke schaal (TransformedBitmap rondt af op hele pixels); vóór de await, want bitmaps horen bij de UI-thread.
        double actual = (double)src.PixelWidth / img.PixelWidth;
        var result = await engine.RecognizeAsync(sb);
        return (result, actual);
    }
}
