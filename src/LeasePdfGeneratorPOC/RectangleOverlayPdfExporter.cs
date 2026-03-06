using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;

namespace LeasePdfGeneratorPOC;

public static class RectangleOverlayPdfExporter
{
    public static string Export(string basePdfPath, IReadOnlyCollection<SlotBox> boxes, string outputPdfPath)
    {
        if (!File.Exists(basePdfPath))
            throw new FileNotFoundException("Base template PDF not found.", basePdfPath);

        var form = XPdfForm.FromFile(basePdfPath);
        using var outDoc = new PdfDocument();
        var pen = new XPen(XColor.FromArgb(210, 220, 0, 0), 0.9);
        var brush = new XSolidBrush(XColor.FromArgb(50, 220, 0, 0));
        var font = new XFont("DefaultFont", 7);

        for (var i = 0; i < form.PageCount; i++)
        {
            var pageNumber = i + 1;
            form.PageNumber = pageNumber;

            var outPage = outDoc.AddPage();
            outPage.Width = form.PointWidth;
            outPage.Height = form.PointHeight;

            using var gfx = XGraphics.FromPdfPage(outPage);
            gfx.DrawImage(form, 0, 0, outPage.Width, outPage.Height);

            foreach (var b in boxes.Where(x => x.Page == pageNumber))
            {
                var x0 = Math.Min(b.X0, b.X1);
                var y0 = Math.Min(b.Y0, b.Y1);
                var x1 = Math.Max(b.X0, b.X1);
                var y1 = Math.Max(b.Y0, b.Y1);
                var w = Math.Max(0.5, x1 - x0);
                var h = Math.Max(0.5, y1 - y0);
                var yTop = outPage.Height - y1;

                gfx.DrawRectangle(brush, x0, yTop, w, h);
                gfx.DrawRectangle(pen, x0, yTop, w, h);

                var tag = string.IsNullOrWhiteSpace(b.Label) ? $"S{b.Id}" : $"S{b.Id} {b.Label}";
                gfx.DrawString(tag, font, XBrushes.DarkRed, new XPoint(x0 + 1, Math.Max(8, yTop - 1)));
            }
        }

        var outDir = Path.GetDirectoryName(outputPdfPath);
        if (!string.IsNullOrWhiteSpace(outDir))
            Directory.CreateDirectory(outDir);

        outDoc.Save(outputPdfPath);
        return outputPdfPath;
    }
}
