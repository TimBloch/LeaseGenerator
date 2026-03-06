using System.Text.Json;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;

namespace LeasePdfGeneratorPOC;

public sealed class GridOverlayGenerator
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<string> GenerateAsync(
        string basePdfPath,
        string? mappingBoxesPath = null,
        int gridStep = 18,
        bool includeBoxes = true)
    {
        if (!File.Exists(basePdfPath))
            throw new FileNotFoundException("Base template PDF not found.", basePdfPath);

        var boxes = new List<SlotBox>();
        if (includeBoxes && !string.IsNullOrWhiteSpace(mappingBoxesPath) && File.Exists(mappingBoxesPath))
        {
            boxes = JsonSerializer.Deserialize<List<SlotBox>>(
                        await File.ReadAllTextAsync(mappingBoxesPath), JsonOpts)
                    ?? new List<SlotBox>();
        }

        var form = XPdfForm.FromFile(basePdfPath);
        using var outDoc = new PdfDocument();

        for (int i = 0; i < form.PageCount; i++)
        {
            var pageNumber = i + 1;
            form.PageNumber = pageNumber;

            var outPage = outDoc.AddPage();
            outPage.Width = form.PointWidth;
            outPage.Height = form.PointHeight;

            using var gfx = XGraphics.FromPdfPage(outPage);
            gfx.DrawImage(form, 0, 0, outPage.Width, outPage.Height);

            DrawGrid(gfx, outPage, gridStep);
            if (includeBoxes)
                DrawMappingBoxes(gfx, outPage, boxes.Where(b => b.Page == pageNumber));
        }

        var outDir = Path.Combine(AppContext.BaseDirectory, "output");
        Directory.CreateDirectory(outDir);
        var suffix = includeBoxes ? "" : "_gridonly";
        var outPath = Path.Combine(outDir, $"template_grid_{gridStep}pt{suffix}.pdf");

        try
        {
            outDoc.Save(outPath);
            return outPath;
        }
        catch (IOException)
        {
            var fallbackPath = Path.Combine(outDir, $"template_grid_{gridStep}pt{suffix}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
            outDoc.Save(fallbackPath);
            return fallbackPath;
        }
    }

    private static void DrawGrid(XGraphics gfx, PdfPage page, int step)
    {
        step = Math.Max(8, step);

        var gridPen = new XPen(XColor.FromArgb(90, 220, 0, 0), 0.3);
        var axisPen = new XPen(XColor.FromArgb(180, 0, 70, 180), 0.8);
        var font = new XFont("DefaultFont", 6);

        // Vertical lines (x in PDF coords equals draw x)
        for (var x = 0; x <= page.Width; x += step)
        {
            var pen = (x % (step * 5) == 0) ? axisPen : gridPen;
            gfx.DrawLine(pen, x, 0, x, page.Height);
            if (x % (step * 5) == 0)
                gfx.DrawString($"x{x}", font, XBrushes.DarkBlue, new XPoint(x + 1, 7));
        }

        // Horizontal lines labeled with PDF-space y (origin at bottom-left)
        for (var yPdf = 0; yPdf <= page.Height; yPdf += step)
        {
            var yTop = page.Height - yPdf;
            var pen = (yPdf % (step * 5) == 0) ? axisPen : gridPen;
            gfx.DrawLine(pen, 0, yTop, page.Width, yTop);
            if (yPdf % (step * 5) == 0)
                gfx.DrawString($"y{yPdf}", font, XBrushes.DarkBlue, new XPoint(2, Math.Max(7, yTop - 1)));
        }
    }

    private static void DrawMappingBoxes(XGraphics gfx, PdfPage page, IEnumerable<SlotBox> boxes)
    {
        var pen = new XPen(XColor.FromArgb(180, 200, 0, 0), 0.6);
        var font = new XFont("DefaultFont", 5);

        foreach (var b in boxes)
        {
            var w = b.X1 - b.X0;
            var h = b.Y1 - b.Y0;
            var yTop = page.Height - b.Y1;
            gfx.DrawRectangle(pen, b.X0, yTop, w, h);
            gfx.DrawString($"S{b.Id}", font, XBrushes.DarkRed, new XPoint(b.X0, Math.Max(6, yTop - 1)));
        }
    }
}
