namespace LeasePdfGeneratorPOC;

public sealed class TemplateRules
{
    public bool SkipIfEmpty { get; set; } = true;

    // Key: flag name; Value: keys that require that flag true
    public Dictionary<string, FlagRule> Flags { get; set; } = new();
}

public sealed class FlagRule
{
    public List<string> RequiredForKeys { get; set; } = new();
}
