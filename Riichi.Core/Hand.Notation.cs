using Riichi.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Riichi.Core;

public readonly partial struct Hand
{
    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider)"/>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    public static Hand Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider, out Hand)"/>
    /// <remarks>An empty string represents an empty hand. The method returns <see langword="false"/> for <see langword="null"/> input.</remarks>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Hand result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>Parses MPSZ concealed tiles, followed by bracketed melds and an optional draw after <c>;</c>, as in <c>123m[555p];0s</c>.</summary>
    /// <param name="s">The hand text. ASCII spaces are ignored. Empty input represents <see cref="Empty"/>.</param>
    /// <param name="provider">Ignored. MPSZ notation is culture independent.</param>
    /// <exception cref="FormatException">The notation is invalid or the hand exceeds a size or tile availability limit.</exception>
    public static Hand Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
        => TileNotation.GetParsedValue(ParseInternal(s));

    /// <summary>Tries to parse an MPSZ hand and records the index of the optional drawn tile among the sorted concealed tiles.</summary>
    /// <returns><see langword="true"/> on success, or <see langword="false"/> with <paramref name="result"/> set to <see cref="Empty"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Hand result)
    {
        Optional<Hand> parsed = ParseInternal(s);
        result = parsed.Result;
        return parsed.Succeed;
    }

    private static Optional<Hand> ParseInternal(ReadOnlySpan<char> s)
    {
        var reader = new TileNotationReader(s);
        Span<Tile> tiles = stackalloc Tile[MaxEffectiveCount];
        Optional<int> concealed = reader.ReadTiles(tiles);
        if (!concealed.Succeed)
            return Optional<Hand>.Failed(concealed.Exception);

        int count = concealed.Result;
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        int meldCount = 0;
        while (reader.Current == '[')
        {
            if (!FitsCapacity(count, meldCount + 1))
                return Optional<Hand>.Failed(new FormatException(CapacityError));

            Optional<Meld> meld = Meld.Read(ref reader);
            if (!meld.Succeed)
                return Optional<Hand>.Failed(meld.Exception);
            melds[meldCount++] = meld.Result;
        }

        int drawnIndex = -1;
        if (reader.Consume(';'))
        {
            if (!FitsCapacity(count + 1, meldCount))
                return Optional<Hand>.Failed(new FormatException(CapacityError));

            Optional<Tile> tile = reader.ReadTile();
            if (!tile.Succeed)
                return Optional<Hand>.Failed(tile.Exception);
            drawnIndex = count;
            tiles[count++] = tile.Result;
        }

        if (!reader.AtEnd)
            return Optional<Hand>.Failed(new FormatException($"Unexpected character '{reader.Current}' in the hand."));

        return CreateFromBuffers(tiles[..count], melds[..meldCount], drawnIndex);
    }

    /// <summary>Formats the concealed tiles, each meld, and the optional draw (such as <c>;5m</c>) separated by single spaces. An empty hand yields an empty string.</summary>
    /// <remarks>Melds sort by base face, meld type, red-five presence, and the added tile when distinguished in MPSZ.</remarks>
    public override string ToString()
    {
        if (IsEmpty)
            return string.Empty;

        var text = new StringBuilder();
        Span<Tile> tiles = stackalloc Tile[MaxEffectiveCount];
        CopyConcealedTo(tiles);
        TileNotation.AppendTiles(text, tiles[..ConcealedCount], DrawnTileIndex);
        Span<Meld> melds = stackalloc Meld[MeldCount];
        CopyMeldsTo(melds);
        melds.Sort(static (left, right) => left.NotationSortKey.CompareTo(right.NotationSortKey));
        foreach (Meld meld in melds)
        {
            if (text.Length > 0)
                text.Append(' ');
            meld.AppendTo(text);
        }
        if (DrawnTile is Tile drawn)
        {
            if (text.Length > 0)
                text.Append(' ');
            text.Append(';').Append(drawn.ValueId).Append(drawn.TypeId);
        }
        return text.ToString();
    }
}
