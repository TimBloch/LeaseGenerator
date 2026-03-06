using System.Text.Json;
using PdfSharpCore.Drawing;
using PdfSharpCore.Drawing.Layout;
using PdfSharpCore.Pdf;
using PigPdfDocument = UglyToad.PdfPig.PdfDocument;

namespace LeasePdfGeneratorPOC;

public sealed class LeasePdfGeneratorV2
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<string> GenerateAsync(
        LeasePacket packet,
        string basePdfPath,
        string fieldMapPath,
        bool debugOverlay = false)
    {
        if (!File.Exists(basePdfPath))
            throw new FileNotFoundException("Base template PDF not found.", basePdfPath);

        if (!File.Exists(fieldMapPath))
            throw new FileNotFoundException("field_map.json not found.", fieldMapPath);

        var placements = JsonSerializer.Deserialize<List<FieldPlacement>>(
                             await File.ReadAllTextAsync(fieldMapPath), JsonOpts)
                         ?? new List<FieldPlacement>();

        Console.WriteLine($"Loaded placements: {placements.Count}, debugOverlay: {debugOverlay}");

        using var pigDoc = PigPdfDocument.Open(basePdfPath);
        var form = XPdfForm.FromFile(basePdfPath);
        using var outDoc = new PdfDocument();

        for (int i = 0; i < pigDoc.NumberOfPages; i++)
        {
            int pageNumber = i + 1;
            form.PageNumber = pageNumber;

            var outPage = outDoc.AddPage();
            outPage.Width = form.PointWidth;
            outPage.Height = form.PointHeight;

            using var gfx = XGraphics.FromPdfPage(outPage);
            gfx.DrawImage(form, 0, 0, outPage.Width, outPage.Height);

            foreach (var p in placements.Where(p => p.Page == pageNumber))
            {
                var rect = ToTopLeftRect(outPage, p);

                if (debugOverlay)
                {
                    DrawDebugOverlay(gfx, p, rect);
                }

                var value = ResolveValue(packet, p);
                if (string.IsNullOrWhiteSpace(value)) continue;

                DrawValue(gfx, rect, value, p);
            }
        }

        var outDir = Path.Combine(AppContext.BaseDirectory, "output");
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"Lease_{packet.LeaseId}_RLHD3x_v2.pdf");

        try
        {
            outDoc.Save(outPath);
            return outPath;
        }
        catch (IOException)
        {
            var fallbackPath = Path.Combine(outDir, $"Lease_{packet.LeaseId}_RLHD3x_v2_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
            outDoc.Save(fallbackPath);
            return fallbackPath;
        }
    }

    private static XRect ToTopLeftRect(PdfPage page, FieldPlacement p)
    {
        // field_map coordinates are PDF user-space (origin bottom-left).
        var yTop = page.Height - (p.Y + p.Height);
        return new XRect(p.X, yTop, p.Width, p.Height);
    }

    private static void DrawValue(XGraphics gfx, XRect rect, string value, FieldPlacement placement)
    {
        var inner = new XRect(rect.X + 1, rect.Y + 1, Math.Max(0, rect.Width - 2), Math.Max(0, rect.Height - 2));
        var align = ParseAlign(placement.Align);

        double fontSize = placement.FontSize <= 0 ? 10 : placement.FontSize;
        var font = new XFont("DefaultFont", fontSize);

        // For single-line fields, shrink font to fit width.
        if (!placement.Wrap)
        {
            var measured = gfx.MeasureString(value, font);
            while (measured.Width > inner.Width && fontSize > 6)
            {
                fontSize -= 0.25;
                font = new XFont("DefaultFont", fontSize);
                measured = gfx.MeasureString(value, font);
            }
        }

        var formatter = new XTextFormatter(gfx)
        {
            Alignment = align
        };
        formatter.DrawString(value, font, XBrushes.Black, inner, XStringFormats.TopLeft);
    }

    private static XParagraphAlignment ParseAlign(string? align)
    {
        if (align is null) return XParagraphAlignment.Left;

        return align.Trim().ToLowerInvariant() switch
        {
            "center" => XParagraphAlignment.Center,
            "right" => XParagraphAlignment.Right,
            _ => XParagraphAlignment.Left
        };
    }

    private static void DrawDebugOverlay(XGraphics gfx, FieldPlacement p, XRect rect)
    {
        var pen = new XPen(XColors.Red, 0.6);
        gfx.DrawRectangle(pen, rect);

        var idPart = p.LearnedId.HasValue
            ? $"L{p.LearnedId}"
            : (p.SlotId.HasValue ? $"S{p.SlotId}" : "");
        var keyPart = !string.IsNullOrWhiteSpace(p.Key)
            ? p.Key
            : string.Join("+", p.ValueKeys);
        var label = string.IsNullOrWhiteSpace(idPart) ? keyPart : $"{idPart}:{keyPart}";
        var labelFont = new XFont("DefaultFont", 6);
        gfx.DrawString(label, labelFont, XBrushes.Red, new XPoint(rect.X, Math.Max(6, rect.Y - 1)));
    }

    private static string ResolveValue(LeasePacket packet, FieldPlacement p)
    {
        if (p.ValueKeys is { Count: > 0 })
        {
            var parts = p.ValueKeys
                .Select(k => packet.Values.TryGetValue(k, out var v) ? (v?.Trim() ?? "") : "")
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .ToList();
            return string.Join(p.Separator ?? " ", parts);
        }

        if (string.IsNullOrWhiteSpace(p.Key)) return "";
        return packet.Values.TryGetValue(p.Key, out var raw) ? (raw?.Trim() ?? "") : "";
    }
}
