using Riichi.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Riichi.Core;

public readonly partial struct Meld
{
    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider)"/>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    public static Meld Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider, out Meld)"/>
    /// <remarks>Returns <see langword="false"/> for <see langword="null"/> input.</remarks>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Meld result)
        => TryParse(s.AsSpan(), provider, out result);

    /// <summary>Parses one bracketed MPSZ meld. For an added kan, the tile after <c>=</c> specifies the addition, as in <c>[555p=0p]</c>.</summary>
    /// <param name="s">The meld text, including both brackets. ASCII spaces are ignored. Four tiles of one face form a concealed kan by default, an open kan with <c>-</c>, or an added kan with <c>=</c>.</param>
    /// <param name="provider">Ignored. MPSZ notation is culture independent.</param>
    /// <exception cref="FormatException">The brackets are missing, the tile group or suffix is invalid, or extra input follows the meld.</exception>
    public static Meld Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
        => TileNotation.GetParsedValue(ParseInternal(s));

    /// <summary>Tries to parse one bracketed MPSZ meld.</summary>
    /// <returns><see langword="true"/> on success, or <see langword="false"/> with <paramref name="result"/> set to the default (invalid) meld.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Meld result)
    {
        Optional<Meld> parsed = ParseInternal(s);
        result = parsed.Result;
        return parsed.Succeed;
    }

    private static Optional<Meld> ParseInternal(ReadOnlySpan<char> s)
    {
        var reader = new TileNotationReader(s);
        Optional<Meld> meld = Read(ref reader);
        if (meld.Succeed && !reader.AtEnd)
            return Optional<Meld>.Failed(new FormatException("Unexpected text after the meld."));
        return meld;
    }

    internal static Optional<Meld> Read(ref TileNotationReader reader)
    {
        if (!reader.Consume('['))
            return Optional<Meld>.Failed(new FormatException("Expected '[' before the meld tiles."));

        Span<Tile> tiles = stackalloc Tile[4];
        Optional<int> read = reader.ReadTiles(tiles);
        if (!read.Succeed)
            return Optional<Meld>.Failed(read.Exception);

        int count = read.Result;
        MeldType type;
        Tile? added = null;
        if (reader.Consume('='))
        {
            type = MeldType.Kakan;
            if (reader.Current != ']')
            {
                if (count != 3)
                    return Optional<Meld>.Failed(new FormatException("Expected three pon tiles before '='."));

                Optional<Tile> tile = reader.ReadTile();
                if (!tile.Succeed)
                    return Optional<Meld>.Failed(tile.Exception);
                added = tile.Result;
                tiles[count++] = tile.Result;
            }
        }
        else if (reader.Consume('-'))
            type = MeldType.Daiminkan;
        else if (count == 3)
            type = tiles[0].Value == tiles[1].Value && tiles[1].Value == tiles[2].Value
                ? MeldType.Pon : MeldType.Chi;
        else
            type = MeldType.Ankan;

        if (!reader.Consume(']'))
            return Optional<Meld>.Failed(new FormatException("Expected ']' after the meld tiles."));
        if (count != (type is MeldType.Chi or MeldType.Pon ? 3 : 4))
            return Optional<Meld>.Failed(new FormatException("Expected three tiles for a chi or pon, or four for a kan."));

        return CreateGroup(type, tiles[..count], addedTile: added);
    }

    /// <summary>Formats the meld in bracketed MPSZ notation. An added kan with a red five uses the full form, such as <c>[550p=5p]</c>, when the added tile is known.</summary>
    /// <remarks>The notation omits the discard source and called tile position. An invalid meld yields an empty string.</remarks>
    public override string ToString()
    {
        if (!IsValid)
            return string.Empty;

        var text = new StringBuilder();
        AppendTo(text);
        return text.ToString();
    }

    private int NotationAddedTileIndex => HasRedDora ? AddedTileIndex : -1;

    internal (int Face, MeldType Type, bool HasRedDora, int AddedIndex) NotationSortKey =>
        (BaseFaceCode, Type, HasRedDora, NotationAddedTileIndex);

    internal void AppendTo(StringBuilder text)
    {
        Span<Tile> tiles = stackalloc Tile[4];
        CopyTilesTo(tiles);
        int added = NotationAddedTileIndex;

        text.Append('[');
        TileNotation.AppendTiles(text, tiles[..TileCount], added);
        if (Type == MeldType.Daiminkan)
            text.Append('-');
        if (Type == MeldType.Kakan)
        {
            text.Append('=');
            if (added >= 0)
                text.Append(tiles[added].ValueId).Append(tiles[added].TypeId);
        }
        text.Append(']');
    }
}
