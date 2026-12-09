using Riichi.Common;
using System.Text;

namespace Riichi.Core;

internal ref struct TileNotationReader(ReadOnlySpan<char> text)
{
    private ReadOnlySpan<char> _remaining = text.TrimStart(' ');

    internal bool AtEnd => _remaining.IsEmpty;
    internal char Current => AtEnd ? '\0' : _remaining[0];

    private void Advance() => _remaining = _remaining[1..].TrimStart(' ');

    internal bool Consume(char token)
    {
        if (AtEnd || Current != token)
            return false;

        Advance();
        return true;
    }

    internal Optional<int> ReadTiles(scoped Span<Tile> destination)
    {
        int written = 0;
        Span<char> digits = stackalloc char[destination.Length];
        while (char.IsAsciiDigit(Current))
        {
            int count = 0;
            do
            {
                if (count == destination.Length - written)
                    return Optional<int>.Failed(new FormatException("Too many tiles in this group."));

                digits[count++] = Current;
                Advance();
            } while (char.IsAsciiDigit(Current));

            if (!TileType.TryParse(Current, out TileType suit))
                return Optional<int>.Failed(new FormatException("Expected a suit after the tile digits."));
            Advance();

            foreach (char digit in digits[..count])
            {
                Optional<Tile> tile = Tile.ParseDigit(digit, suit);
                if (!tile.Succeed)
                    return Optional<int>.Failed(tile.Exception);
                destination[written++] = tile.Result;
            }
        }

        return Optional<int>.Successful(written);
    }

    internal Optional<Tile> ReadTile()
    {
        Span<Tile> tile = stackalloc Tile[1];
        Optional<int> count = ReadTiles(tile);
        if (!count.Succeed)
            return Optional<Tile>.Failed(count.Exception);

        return count.Result == 1 ? Optional<Tile>.Successful(tile[0])
            : Optional<Tile>.Failed(new FormatException("Expected one tile."));
    }
}

internal static class TileNotation
{
    internal static T GetParsedValue<T>(Optional<T> parsed) where T : struct
    {
        // The same tile-combination checks also serve the public Create methods.
        if (parsed.Exception is ArgumentException error)
            throw new FormatException(error.Message, error);
        return parsed.ThrowIfFailed().Result;
    }

    internal static void AppendTiles(StringBuilder text, ReadOnlySpan<Tile> tiles, int skipIndex)
    {
        char suit = '\0';
        for (int i = 0; i < tiles.Length; i++)
        {
            if (i == skipIndex)
                continue;

            Tile tile = tiles[i];
            if (suit != '\0' && suit != tile.TypeId)
                text.Append(suit);
            text.Append(tile.ValueId);
            suit = tile.TypeId;
        }

        if (suit != '\0')
            text.Append(suit);
    }
}
