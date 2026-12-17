using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing.Common;

namespace KizCopy;

static class Printing
{
    // Test GTIN and serial are synthetic. No production payload is stored.
    public static BitMatrix Sample() => Mark.Parse("0100000000000000215TEST193DEMO")!.Encode();

    public static BitmapSource Preview(BitMatrix matrix)
    {
        int n = matrix.Width + 2;
        byte[] pixels = new byte[n * n];
        Array.Fill(pixels, (byte)255);
        for (int y = 0; y < matrix.Height; y++)
            for (int x = 0; x < matrix.Width; x++)
                if (matrix[x,y]) pixels[(y + 1) * n + x + 1] = 0;
        var image = BitmapSource.Create(n, n, 96, 96, PixelFormats.Gray8, null, pixels, n);
        image.Freeze();
        return image;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode)]
    static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode)]
    static extern bool GetPrinter(IntPtr handle, int level, out uint status, int length, out int needed);
    [DllImport("winspool.drv")]
    static extern bool ClosePrinter(IntPtr handle);

    static void CheckPrinter(string name)
    {
        if (!OpenPrinter(name, out var handle, IntPtr.Zero))
            throw new InvalidOperationException("Нет доступа к принтеру.");
        try
        {
            // PRINTER_INFO_6: paused, error, deleting, jam, paper out/manual feed,
            // paper problem, offline, unavailable, toner out, intervention, memory, door.
            const uint faults = 1|2|4|8|16|32|64|128|4096|262144|1048576|2097152|4194304;
            if (GetPrinter(handle, 6, out var status, 4, out _) && (status & faults) != 0)
                throw new InvalidOperationException("Проверьте принтер, бумагу и очередь Windows.");
        }
        finally { ClosePrinter(handle); }
    }

    public static void Send(Settings settings, BitMatrix matrix)
    {
        settings.Validate();
        CheckPrinter(settings.Printer);
        var label = settings.Label;
        using var doc = new PrintDocument
        {
            DocumentName = "KIZ Copy",
            PrintController = new StandardPrintController(),
            PrinterSettings = new PrinterSettings { PrinterName = settings.Printer, Copies = 1 }
        };
        if (!doc.PrinterSettings.IsValid) throw new InvalidOperationException("Принтер недоступен.");
        int w = (int)Math.Round(label.Width / 0.254);
        int h = (int)Math.Round(label.Height / 0.254);
        var page = doc.DefaultPageSettings;
        page.Landscape = false;
        page.Margins = new Margins(0,0,0,0);
        page.PaperSize = doc.PrinterSettings.PaperSizes.Cast<PaperSize>()
            .FirstOrDefault(p => p.Width == w && p.Height == h) ?? new PaperSize("KIZ", w, h);
        bool drawn = false;
        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            int dpi = (int)Math.Round(g.DpiX);
            if (Math.Abs(g.DpiY - dpi) > 0.5)
                throw new InvalidOperationException("Требуется одинаковое разрешение по обеим осям.");
            var p = label.Fit(matrix.Width, dpi);
            g.PageUnit = GraphicsUnit.Pixel;
            g.SmoothingMode = SmoothingMode.None;
            var bounds = e.PageSettings!.PrintableArea;
            int x = p.Left - (int)Math.Round(bounds.Left * dpi / 100);
            int y = p.Top - (int)Math.Round(bounds.Top * dpi / 100);
            if (x < 0 || y < 0 || x + p.Side > Math.Round(bounds.Width * dpi / 100)
                || y + p.Side > Math.Round(bounds.Height * dpi / 100))
                throw new InvalidOperationException("Код выходит за область печати. Проверьте формат бумаги.");
            for (int row = 0; row < matrix.Height; row++)
                for (int col = 0; col < matrix.Width; col++)
                    if (matrix[col,row])
                        g.FillRectangle(System.Drawing.Brushes.Black, x + col*p.Pitch, y + row*p.Pitch, p.Pitch, p.Pitch);
            drawn = true;
        };
        doc.Print();
        if (!drawn) throw new InvalidOperationException("Задание отменено драйвером.");
    }
}
