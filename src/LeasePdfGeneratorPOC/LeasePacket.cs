namespace LeasePdfGeneratorPOC;

public sealed record LeasePacket
{
    public int LeaseId { get; init; }
    public Dictionary<string, string> Values { get; init; } = new();
    public Dictionary<string, bool> Flags { get; init; } = new();
}
