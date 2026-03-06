using System.Text.Json;

namespace LeasePdfGeneratorPOC;

public static class SlotLabelBuilder
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    /// <summary>
    /// Builds templates/rlhd3x/slot_labels.json from suggested_labels.json.
    /// Only includes suggestions >= minConfidence.
    /// If multiple suggestions target the same key, keeps the highest confidence.
    /// </summary>
    public static void Build(string suggestedLabelsPath, string outputSlotLabelsPath, double minConfidence = 0.92)
    {
        if (!File.Exists(suggestedLabelsPath))
            throw new FileNotFoundException("suggested_labels.json not found", suggestedLabelsPath);

        // suggested_labels.json can be either:
        //  A) { "12": { suggestedKey, confidence, reason } ... }
        //  B) [ { slotId, suggestedKey, confidence } ... ]
        var json = File.ReadAllText(suggestedLabelsPath);

        Dictionary<int, SuggestedLabel> suggestions = TryParseDict(json) ?? TryParseArray(json) ?? new();

        // key -> best suggestion
        var bestByKey = new Dictionary<string, SuggestedLabel>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in suggestions.Values)
        {
            if (s.Confidence < minConfidence) continue;
            if (string.IsNullOrWhiteSpace(s.SuggestedKey)) continue;

            if (!bestByKey.TryGetValue(s.SuggestedKey, out var current) || s.Confidence > current.Confidence)
            {
                bestByKey[s.SuggestedKey] = s;
            }
        }

        // slotId -> key
        var slotLabels = bestByKey.Values
            .OrderByDescending(v => v.Confidence)
            .ToDictionary(v => v.SlotId.ToString(), v => v.SuggestedKey);

        Directory.CreateDirectory(Path.GetDirectoryName(outputSlotLabelsPath)!);
        File.WriteAllText(outputSlotLabelsPath, JsonSerializer.Serialize(slotLabels, JsonOpts));

        Console.WriteLine($"Wrote {slotLabels.Count} labels to: {outputSlotLabelsPath}");
    }

    private static Dictionary<int, SuggestedLabel>? TryParseDict(string json)
    {
        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, SuggestedLabel>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (dict is null || dict.Count == 0) return null;

            var result = new Dictionary<int, SuggestedLabel>();
            foreach (var (k, v) in dict)
            {
                if (!int.TryParse(k, out var id)) continue;
                v.SlotId = id;
                result[id] = v;
            }
            return result;
        }
        catch { return null; }
    }

    private static Dictionary<int, SuggestedLabel>? TryParseArray(string json)
    {
        try
        {
            var arr = JsonSerializer.Deserialize<List<SuggestedLabel>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (arr is null || arr.Count == 0) return null;

            return arr.Where(a => a.SlotId > 0)
                      .GroupBy(a => a.SlotId)
                      .Select(g => g.OrderByDescending(x => x.Confidence).First())
                      .ToDictionary(x => x.SlotId, x => x);
        }
        catch { return null; }
    }
}