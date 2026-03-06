using Microsoft.Extensions.Configuration;
using PdfSharpCore.Fonts;
using LeasePdfGeneratorPOC;

namespace LeasePdfGeneratorPOC;

public static class Program
{
    [STAThread]
    public static async Task<int> Main(string[] args)
    {
        var leaseId = 27;
        var mode = "generate-learned"; // generate-learned | debug-learned | generate-v2 | debug-v2 | generate | grid-map | dump-anchors | map-editor
        var gridStep = 18;
        var gridOnly = false;
        var fillablePath = @"C:\Users\Tim\Downloads\forms (6)\Residential Lease for Single Family Home and Duplex_RLHD-3x.pdf";
        string? pdfPathArg = null;
        string? boxesPathArg = null;
        string? outPdfPathArg = null;
        string? fieldMapPathArg = null;
        var loadBoxesOnStart = false;

        foreach (var a in args)
        {
            if (a.StartsWith("--leaseId=", StringComparison.OrdinalIgnoreCase))
                leaseId = int.Parse(a.Split("=", 2)[1]);
            if (a.StartsWith("--mode=", StringComparison.OrdinalIgnoreCase))
                mode = a.Split("=", 2)[1];
            if (a.StartsWith("--fillablePath=", StringComparison.OrdinalIgnoreCase))
                fillablePath = a.Split("=", 2)[1];
            if (a.StartsWith("--pdfPath=", StringComparison.OrdinalIgnoreCase))
                pdfPathArg = a.Split("=", 2)[1];
            if (a.StartsWith("--boxesPath=", StringComparison.OrdinalIgnoreCase))
                boxesPathArg = a.Split("=", 2)[1];
            if (a.StartsWith("--outPdfPath=", StringComparison.OrdinalIgnoreCase))
                outPdfPathArg = a.Split("=", 2)[1];
            if (a.StartsWith("--fieldMapPath=", StringComparison.OrdinalIgnoreCase))
                fieldMapPathArg = a.Split("=", 2)[1];
            if (a.Equals("--loadBoxes", StringComparison.OrdinalIgnoreCase))
                loadBoxesOnStart = true;
            if (a.StartsWith("--gridStep=", StringComparison.OrdinalIgnoreCase))
                gridStep = int.Parse(a.Split("=", 2)[1]);
            if (a.Equals("--gridOnly", StringComparison.OrdinalIgnoreCase))
                gridOnly = true;
        }

        var templatesRoot = Path.Combine(AppContext.BaseDirectory, "templates", "rlhd3x");
        var basePdfPath = Path.Combine(templatesRoot, "base_flat.pdf");
        var mappingBoxesPath = Path.Combine(templatesRoot, "mapping_boxes.json");
        var suggestedLabelsPath = Path.Combine(templatesRoot, "suggested_labels.json");
        var slotLabelsPath = Path.Combine(templatesRoot, "slot_labels.json");
        var fieldMapPath = Path.Combine(templatesRoot, "field_map.json");
        var learnedFieldMapPath = Path.Combine(templatesRoot, "learned_field_map.json");
        var mapEditorPdfPath = string.IsNullOrWhiteSpace(pdfPathArg) ? basePdfPath : pdfPathArg;
        var defaultBoxesPath = Path.Combine(
            Path.GetDirectoryName(mapEditorPdfPath) ?? templatesRoot,
            $"{Path.GetFileNameWithoutExtension(mapEditorPdfPath)}.rectangles.json");
        var mapEditorBoxesPath = string.IsNullOrWhiteSpace(boxesPathArg) ? defaultBoxesPath : boxesPathArg;
        var mapEditorOutPdfPath = string.IsNullOrWhiteSpace(outPdfPathArg)
            ? Path.Combine(templatesRoot, "mapping_rectangles_preview.pdf")
            : outPdfPathArg;

        if (mode.Equals("build-slot-labels", StringComparison.OrdinalIgnoreCase))
        {
            SlotLabelBuilder.Build(suggestedLabelsPath, slotLabelsPath, minConfidence: 0.92);
            return 0;
        }

        var fontPath = Path.Combine(AppContext.BaseDirectory, "fonts", "DejaVuSans.ttf");
        GlobalFontSettings.FontResolver = new FileFontResolver(fontPath);


        if (!File.Exists(basePdfPath))
        {
            Console.Error.WriteLine($"Missing template PDF: {basePdfPath}");
            return 3;
        }

        if (mode.Equals("map-editor", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(mapEditorPdfPath))
            {
                Console.Error.WriteLine($"Missing PDF: {mapEditorPdfPath}");
                return 3;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var form = new PdfRectangleMapEditorForm(
                mapEditorPdfPath,
                mapEditorBoxesPath,
                mapEditorOutPdfPath,
                loadBoxesOnStart);
            Application.Run(form);
            return 0;
        }

        if (mode.Equals("dump-anchors", StringComparison.OrdinalIgnoreCase))
        {
            PdfDebug.DumpPhrases(basePdfPath, pageNumber: 2, maxLines: 200);
            return 0;
        }

        if (mode.Equals("dump-word-boxes", StringComparison.OrdinalIgnoreCase))
        {
            var learnedPreviewPath = Path.Combine(templatesRoot, "learned_preview.pdf");
            PdfDebug.DumpWordBoxes(learnedPreviewPath, pageNumber: 2, regexPattern: "^18$|^20$|^32$|^33$");
            return 0;
        }

        if (mode.Equals("dump-form-fields", StringComparison.OrdinalIgnoreCase))
        {
            AcroFormTools.DumpFields(fillablePath);
            return 0;
        }

        if (mode.Equals("grid-map", StringComparison.OrdinalIgnoreCase))
        {
            var grid = new GridOverlayGenerator();
            var output = await grid.GenerateAsync(basePdfPath, mappingBoxesPath, gridStep, includeBoxes: !gridOnly);
            Console.WriteLine($"Generated: {output}");
            return 0;
        }

        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        var cs = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(cs) || cs.Contains("***REPLACE_ME***", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Update appsettings.json with a valid ConnectionStrings:DefaultConnection before running.");
            return 2;
        }

        var packetBuilder = new LeasePacketBuilder(cs);
        var packet = await packetBuilder.BuildAsync(leaseId);

        string outputPath;
        if (mode.Equals("generate", StringComparison.OrdinalIgnoreCase))
        {
            var legacyGenerator = new LeasePdfGenerator();
            outputPath = await legacyGenerator.GenerateAsync(packet, basePdfPath, mappingBoxesPath, slotLabelsPath);
        }
        else
        {
            var v2 = new LeasePdfGeneratorV2();
            var debugOverlay = mode.Equals("debug-v2", StringComparison.OrdinalIgnoreCase) ||
                               mode.Equals("debug-learned", StringComparison.OrdinalIgnoreCase);
            var activeMapPath = mode.Equals("generate-learned", StringComparison.OrdinalIgnoreCase) ||
                                mode.Equals("debug-learned", StringComparison.OrdinalIgnoreCase)
                ? learnedFieldMapPath
                : fieldMapPath;
            if (!string.IsNullOrWhiteSpace(fieldMapPathArg))
                activeMapPath = fieldMapPathArg;
            outputPath = await v2.GenerateAsync(packet, basePdfPath, activeMapPath, debugOverlay);
        }

        Console.WriteLine($"Generated: {outputPath}");
        return 0;
    }
}
