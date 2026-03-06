using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace LeasePdfGeneratorPOC;

public static class AnchorFinder
{
    /// <summary>
    /// Finds a phrase on the page using a sliding window over words. Returns the bounding box of the matched phrase.
    /// </summary>
    public static PdfRectangle? Find(Page page, string anchorPhrase, int occurrence = 0)
    {
        if (string.IsNullOrWhiteSpace(anchorPhrase))
            return null;

        var anchorWords = anchorPhrase
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize)
            .ToList();

        if (anchorWords.Count == 0)
            return null;

        var words = page.GetWords().ToList();
        var normalized = words.Select(w => Normalize(w.Text)).ToList();

        var matches = new List<(int start, int end)>();

        for (int i = 0; i <= normalized.Count - anchorWords.Count; i++)
        {
            bool ok = true;
            for (int j = 0; j < anchorWords.Count; j++)
            {
                if (normalized[i + j] != anchorWords[j])
                {
                    ok = false;
                    break;
                }
            }
            if (ok)
                matches.Add((i, i + anchorWords.Count - 1));
        }

        if (matches.Count == 0)
            return null;

        var idx = Math.Clamp(occurrence, 0, matches.Count - 1);
        var (s, e) = matches[idx];

        // Combine bounding boxes from s..e
        var box = words[s].BoundingBox;
        for (int k = s + 1; k <= e; k++)
        {
            box = Union(box, words[k].BoundingBox);
        }
        return box;
    }

    private static string Normalize(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = s.Trim();

        // Normalize punctuation and underscores
        s = s.Replace("’", "'").Replace("“", "\"").Replace("”", "\"");
        s = new string(s.Where(ch => !char.IsPunctuation(ch) || ch == '$' || ch == '_' ).ToArray());
        s = s.Replace("\u00A0", " ");
        s = s.ToLowerInvariant();
        s = s.Replace(" ", "");
        return s;
    }

    private static PdfRectangle Union(PdfRectangle a, PdfRectangle b)
    {
        var left = Math.Min(a.Left, b.Left);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        var right = Math.Max(a.Right, b.Right);
        var top = Math.Max(a.Top, b.Top);
        return new PdfRectangle(left, bottom, right, top);
    }
}
