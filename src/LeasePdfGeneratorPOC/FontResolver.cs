using PdfSharpCore.Fonts;

namespace LeasePdfGeneratorPOC;

public sealed class FileFontResolver : IFontResolver
{
    private readonly byte[] _regular;

    public FileFontResolver(string ttfPath)
    {
        if (!File.Exists(ttfPath))
            throw new FileNotFoundException("TTF font file not found", ttfPath);

        _regular = File.ReadAllBytes(ttfPath);
    }

    public byte[] GetFont(string faceName) => _regular;

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        // We ignore style for now and always return our one font.
        return new FontResolverInfo("DefaultFont#Regular");
    }

    public string DefaultFontName => "DefaultFont";
}