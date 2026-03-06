namespace LeasePdfGeneratorPOC;

public sealed class SlotBox
{
    public int Id { get; set; }
    public int Page { get; set; }      // 1-based
    public double X0 { get; set; }     // bottom-left coords
    public double Y0 { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; }

    // Optional metadata
    public string Label { get; set; } = "";
    public int Count { get; set; }
    public List<string> Samples { get; set; } = new();
}
