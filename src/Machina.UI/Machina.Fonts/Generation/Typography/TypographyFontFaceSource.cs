namespace Machina.Fonts.Generation.Typography;

public sealed record TypographyFontFaceSource
{
    public TypographyFontFaceSource(
        FontFaceId face,
        string path,
        int faceIndex = 0)
        : this(face, path, "latn", languageTag: null, faceIndex: faceIndex)
    {
    }

    /// <summary>Configures an OpenType script and optional language for this source's text runs.</summary>
    public TypographyFontFaceSource(
        FontFaceId face,
        string path,
        string scriptTag,
        string? languageTag = null,
        int faceIndex = 0)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        if (faceIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(faceIndex), "Face index must be greater than or equal to zero.");
        }

        string trimmedPath = path.Trim();
        if (trimmedPath.Length == 0)
        {
            throw new ArgumentException("Font path must not be empty.", nameof(path));
        }

        Face = face;
        Path = trimmedPath;
        FaceIndex = faceIndex;
        ScriptTag = scriptTag;
        LanguageTag = languageTag;
        ScriptTagValue = EncodeTag(scriptTag, nameof(scriptTag));
        LanguageTagValue = languageTag is null ? 0 : EncodeTag(languageTag, nameof(languageTag));
    }

    public FontFaceId Face { get; }

    public string Path { get; }

    public int FaceIndex { get; }

    public string ScriptTag { get; }

    public string? LanguageTag { get; }

    internal uint ScriptTagValue { get; }

    internal uint LanguageTagValue { get; }

    private static uint EncodeTag(string tag, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(tag, parameterName);
        if (tag.Length != 4 || tag.Any(character => character is < ' ' or > '~'))
        {
            throw new ArgumentException("An OpenType tag must contain four printable ASCII characters.", parameterName);
        }

        uint value = 0;
        foreach (char character in tag)
        {
            value = (value << 8) | character;
        }
        return value;
    }
}
