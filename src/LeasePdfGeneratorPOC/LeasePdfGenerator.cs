using System.Text.Json;
using PdfSharpCore.Drawing;
using PdfSharpCore.Drawing.Layout;
using PdfSharpCore.Pdf;
using PigPdfDocument = UglyToad.PdfPig.PdfDocument;

namespace LeasePdfGeneratorPOC;

public sealed class LeasePdfGenerator
{
    private const double GlobalYNudge = 0.0;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<string> GenerateAsync(
        LeasePacket packet,
        string basePdfPath,
        string mappingBoxesPath,
        string slotLabelsPath)
    {
        if (!File.Exists(basePdfPath))
            throw new FileNotFoundException("Base template PDF not found.", basePdfPath);

        if (!File.Exists(mappingBoxesPath))
            throw new FileNotFoundException("mapping_boxes.json not found.", mappingBoxesPath);

        if (!File.Exists(slotLabelsPath))
            throw new FileNotFoundException("slot_labels.json not found.", slotLabelsPath);

        var boxes = JsonSerializer.Deserialize<List<SlotBox>>(
                        await File.ReadAllTextAsync(mappingBoxesPath), JsonOpts)
                    ?? new List<SlotBox>();

        var slotLabels = JsonSerializer.Deserialize<Dictionary<string, string>>(
                             await File.ReadAllTextAsync(slotLabelsPath), JsonOpts)
                         ?? new Dictionary<string, string>();

        var crosswalkPath = Path.Combine(Path.GetDirectoryName(slotLabelsPath) ?? ".", "slot_id_crosswalk.json");
        var crosswalk = File.Exists(crosswalkPath)
            ? (JsonSerializer.Deserialize<Dictionary<string, string>>(
                   await File.ReadAllTextAsync(crosswalkPath), JsonOpts)
               ?? new Dictionary<string, string>())
            : new Dictionary<string, string>();
        slotLabels = RemapLabels(slotLabels, crosswalk);

        var slotOffsetsPath = Path.Combine(Path.GetDirectoryName(slotLabelsPath) ?? ".", "slot_offsets.json");
        var slotOffsets = File.Exists(slotOffsetsPath)
            ? (JsonSerializer.Deserialize<Dictionary<string, SlotOffset>>(
                   await File.ReadAllTextAsync(slotOffsetsPath), JsonOpts)
               ?? new Dictionary<string, SlotOffset>())
            : new Dictionary<string, SlotOffset>();

        Console.WriteLine($"Loaded boxes: {boxes.Count}, labels: {slotLabels.Count}, crosswalk: {crosswalk.Count}, offsets: {slotOffsets.Count}");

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

            var pageBoxes = boxes.Where(b => b.Page == pageNumber).ToList();
            if (pageBoxes.Count == 0) continue;

            foreach (var b in pageBoxes)
            {
                var hasLabel = slotLabels.TryGetValue(b.Id.ToString(), out var key);
                if (!hasLabel) continue;

                var hasValue = packet.Values.TryGetValue(key!, out var raw);
                if (!hasValue) continue;

                var value = raw?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(value)) continue;

                bool wrap = IsWrapKey(key!) || ((b.X1 - b.X0) > 260 && (b.Y1 - b.Y0) > 18);

                var dx = 0.0;
                var dy = 0.0;
                if (slotOffsets.TryGetValue(b.Id.ToString(), out var offs) && offs is not null)
                {
                    dx = offs.Dx;
                    dy = offs.Dy;
                }

                var x0 = b.X0 + dx;
                var y0 = b.Y0 + dy;
                var x1 = b.X1 + dx;
                var y1 = b.Y1 + dy;

                DrawInBox(gfx, outPage, value, x0, y0, x1, y1, fontSize: 10, wrap: wrap);
            }
        }

        var outDir = Path.Combine(AppContext.BaseDirectory, "output");
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, $"Lease_{packet.LeaseId}_RLHD3x.pdf");
        try
        {
            outDoc.Save(outPath);
            return outPath;
        }
        catch (IOException)
        {
            var fallbackPath = Path.Combine(outDir, $"Lease_{packet.LeaseId}_RLHD3x_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
            outDoc.Save(fallbackPath);
            return fallbackPath;
        }
    }

    private static bool IsWrapKey(string key) =>
        key.Equals("Premises.IncludedItems", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Premises.FullAddress", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Premises.Occupants", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith(".Address", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith(".MailingAddress", StringComparison.OrdinalIgnoreCase);

    private static void DrawInBox(
        XGraphics gfx,
        PdfPage page,
        string text,
        double x0, double y0, double x1, double y1,
        double fontSize,
        bool wrap)
    {
        double w = x1 - x0;
        double h = y1 - y0;
        double yTop = page.Height - y1 + GlobalYNudge;

        var rect = new XRect(x0, yTop, w, h);

        double fs = fontSize;
        var font = new XFont("DefaultFont", fs);
        var measured = gfx.MeasureString(text, font);

        while (!wrap && measured.Width > rect.Width && fs > 6)
        {
            fs -= 0.25;
            font = new XFont("DefaultFont", fs);
            measured = gfx.MeasureString(text, font);
        }

        if (wrap)
        {
            var fmt = new XTextFormatter(gfx)
            {
                Alignment = XParagraphAlignment.Left
            };

            fmt.DrawString(text, font, XBrushes.Black, rect, XStringFormats.TopLeft);
            return;
        }

        var x = rect.X + 1;
        var baselineY = page.Height - y0 + GlobalYNudge - 1;
        gfx.DrawString(text, font, XBrushes.Black, new XPoint(x, baselineY));
    }

    private static Dictionary<string, string> RemapLabels(
        Dictionary<string, string> labels,
        Dictionary<string, string> crosswalk)
    {
        if (crosswalk.Count == 0) return labels;

        var remapped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (sourceId, key) in labels)
        {
            var targetId = crosswalk.TryGetValue(sourceId, out var mappedId) && !string.IsNullOrWhiteSpace(mappedId)
                ? mappedId
                : sourceId;
            remapped[targetId] = key;
        }

        return remapped;
    }
}
