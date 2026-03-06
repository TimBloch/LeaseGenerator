namespace LeasePdfGeneratorPOC;

public sealed class SuggestedLabel
{
    public int SlotId { get; set; }
    public string SuggestedKey { get; set; } = "";
    public double Confidence { get; set; }
    public string? Reason { get; set; }
}