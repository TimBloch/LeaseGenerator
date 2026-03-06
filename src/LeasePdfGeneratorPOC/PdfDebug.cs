using UglyToad.PdfPig;
using System.Text.RegularExpressions;

namespace LeasePdfGeneratorPOC;

public static class PdfDebug
{
    /// <summary>
    /// Dumps phrases (sliding-window) from a page to help you pick stable anchor strings.
    /// </summary>
    public static void DumpPhrases(string pdfPath, int pageNumber, int maxLines = 200)
    {
        using var doc = PdfDocument.Open(pdfPath);
        var page = doc.GetPage(pageNumber);
        var words = page.GetWords().Select(w => w.Text).ToList();

        Console.WriteLine($"Page {pageNumber} word count: {words.Count}");
        Console.WriteLine("Sample phrases:");
        int printed = 0;

        for (int win = 2; win <= 6; win++)
        {
            for (int i = 0; i <= words.Count - win; i++)
            {
                var phrase = string.Join(" ", words.Skip(i).Take(win));
                if (phrase.Length < 12) continue;
                Console.WriteLine(phrase);
                printed++;
                if (printed >= maxLines) return;
            }
        }
    }

    public static void DumpWordBoxes(string pdfPath, int pageNumber, string regexPattern, int maxLines = 200)
    {
        using var doc = PdfDocument.Open(pdfPath);
        var page = doc.GetPage(pageNumber);
        var rx = new Regex(regexPattern, RegexOptions.Compiled);

        Console.WriteLine($"Word boxes in '{Path.GetFileName(pdfPath)}' page {pageNumber} matching /{regexPattern}/");
        int printed = 0;

        foreach (var w in page.GetWords())
        {
            if (!rx.IsMatch(w.Text)) continue;

            var b = w.BoundingBox;
            Console.WriteLine($"text='{w.Text}' x0={b.Left:0.##} y0={b.Bottom:0.##} x1={b.Right:0.##} y1={b.Top:0.##}");
            printed++;
            if (printed >= maxLines) break;
        }
    }
}
