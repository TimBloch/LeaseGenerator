namespace LeasePdfGeneratorPOC;

public sealed class FieldMap
{
    public string Key { get; set; } = "";
    public int Page { get; set; } // 1-based
    public string Anchor { get; set; } = "";
    public int Occurrence { get; set; } = 0;

    // Offsets from the anchor bounding box (PdfPig coords, origin bottom-left)
    public double Dx { get; set; } = 0;
    public double Dy { get; set; } = 0;

    public double MaxWidth { get; set; } = 300;
    public double FontSize { get; set; } = 10;
    public string? Format { get; set; } = null; // currency | date_long | etc.
}
