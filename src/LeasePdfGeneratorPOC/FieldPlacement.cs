namespace LeasePdfGeneratorPOC;

public sealed class FieldPlacement
{
    public string Key { get; set; } = "";
    public List<string> ValueKeys { get; set; } = new();
    public string Separator { get; set; } = " ";
    public int Page { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double FontSize { get; set; } = 10;
    public string Align { get; set; } = "left"; // left | center | right
    public bool Wrap { get; set; } = false;
    public int? LearnedId { get; set; }
    public int? SlotId { get; set; } // optional origin tracking
}
