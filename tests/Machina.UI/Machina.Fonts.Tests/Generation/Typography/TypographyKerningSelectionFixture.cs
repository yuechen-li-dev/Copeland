using System.Buffers.Binary;
using Typography.OpenFont;

namespace Machina.Fonts.Tests.Generation.Typography;

internal sealed class TypographyKerningSelectionFixture : IDisposable
{
    private const uint GposTag = 0x47504f53;
    private const uint KernTag = 0x6b65726e;
    public TypographyKerningSelectionFixture()
    {
        byte[] font = File.ReadAllBytes(TypographyFixtureFont.FontPath);
        using var stream = new MemoryStream(font);
        Typeface face = new OpenFontReader().Read(stream);
        ushort a = face.GetGlyphIndex('A');
        ushort v = face.GetGlyphIndex('V');
        ushort w = face.GetGlyphIndex('W');

        byte[] gpos = BuildGpos(a, v);
        byte[] kern = Words(0, 1, 0, 26, 1, 2, 12, 1, 0, a, v, Signed(-15), w, v, Signed(-50));
        byte[] fixture = ReplaceTables(font, gpos, kern);

        FontPath = Path.GetTempFileName();
        File.WriteAllBytes(FontPath, fixture);
    }

    public string FontPath { get; }

    public void Dispose() => File.Delete(FontPath);

    private static byte[] BuildGpos(ushort left, ushort right)
    {
        byte[] scripts = Words(
            3, 0x4446, 0x4c54, 20, 0x6379, 0x726c, 32, 0x6c61, 0x746e, 44, // DFLT, cyrl, latn
            4, 0, 0, 0xffff, 1, 1, // DFLT uses its own kern feature
            4, 0, 0, 0xffff, 1, 0, // cyrl exposes only dist
            16, 2, 0x4445, 0x5520, 26, 0x5452, 0x4b20, 34, // latn with DEU and TRK
            0, 0xffff, 2, 0, 2, // default Latin uses dist and kern
            0, 0xffff, 1, 0, // DEU uses only dist
            0, 3, 0); // TRK declares kern as its required feature
        byte[] features = Words(
            4, 0x6469, 0x7374, 26, 0x6b65, 0x726e, 32, 0x6b65, 0x726e, 38, 0x6b65, 0x726e, 48,
            0, 1, 4, // dist
            0, 1, 0, // DFLT kern
            0, 3, 2, 1, 2, // Latin kern lookup indices in reverse order, with a duplicate
            0, 1, 3); // TRK kern
        byte[] lookups = Words(5, 12, 44, 76, 108, 140);
        return
        [
            .. Words(1, 0, 10, (ushort)(10 + scripts.Length), (ushort)(10 + scripts.Length + features.Length)),
            .. scripts, .. features, .. lookups,
            .. PairLookup(left, right, -20),
            .. PairLookup(left, right, -30),
            .. PairLookup(left, right, -40),
            .. PairLookup(left, right, -90),
            .. PairLookup(left, right, -300),
        ];
    }

    private static byte[] PairLookup(ushort left, ushort right, short distance) => Words(
        2, 0, 1, 8, // Pair positioning lookup
        1, 12, 4, 0, 1, 18, // PairPos format 1, first glyph xAdvance
        1, 1, left, // Coverage
        1, right, Signed(distance));

    private static byte[] ReplaceTables(byte[] font, byte[] gpos, byte[] kern)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new SortedDictionary<uint, byte[]>();
        for (int index = 0; index < count; index++)
        {
            ReadOnlySpan<byte> record = font.AsSpan(12 + 16 * index, 16);
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(record);
            int offset = BinaryPrimitives.ReadInt32BigEndian(record[8..]);
            int length = BinaryPrimitives.ReadInt32BigEndian(record[12..]);
            tables.Add(tag, font.AsSpan(offset, length).ToArray());
        }
        tables[GposTag] = gpos;
        tables[KernTag] = kern;

        int offsetInFont = 12 + 16 * tables.Count;
        byte[] result = new byte[offsetInFont + tables.Values.Sum(table => (table.Length + 3) & ~3)];
        font.AsSpan(0, 4).CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)tables.Count);
        int directoryOffset = 12;
        foreach ((uint tag, byte[] table) in tables)
        {
            Span<byte> record = result.AsSpan(directoryOffset, 16);
            BinaryPrimitives.WriteUInt32BigEndian(record, tag);
            BinaryPrimitives.WriteInt32BigEndian(record[8..], offsetInFont);
            BinaryPrimitives.WriteInt32BigEndian(record[12..], table.Length);
            table.CopyTo(result, offsetInFont);
            directoryOffset += 16;
            offsetInFont += (table.Length + 3) & ~3;
        }
        return result;
    }

    private static byte[] Words(params ushort[] words)
    {
        byte[] bytes = new byte[words.Length * sizeof(ushort)];
        for (int index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(index * sizeof(ushort)), words[index]);
        }
        return bytes;
    }

    private static ushort Signed(short value) => unchecked((ushort)value);
}
