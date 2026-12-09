using Riichi.Binary;
using Riichi.Core;
using System.Buffers.Binary;
using System.Text;
using System.Text.Unicode;

namespace Riichi.DiscardProblem;

/// <summary>Ranks possible discard tiles and explains the ranking.</summary>
/// <param name="RanksByTile">The rank assigned to each distinct discard tile.</param>
/// <param name="DetailedExplanation">The text explaining the discard ranks.</param>
/// <remarks>The binary format stores tile/rank pairs followed by UTF-8 text. Each section starts with its byte length as a little-endian Int32.</remarks>
public record class HandDiscardAnswer(
    IReadOnlyDictionary<Tile, Rank> RanksByTile,
    string DetailedExplanation)
    : IBinarySerializable<HandDiscardAnswer>
{
    private const int MaxRankCount = 3 * (9 + 1) + 7; // Nine ranks and a red five per numbered suit, plus seven honors.
    private static int RankEntrySize => Tile.BinarySize + sizeof(byte);
    private static readonly UTF8Encoding TextEncoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <inheritdoc cref="IBinarySerializable{HandDiscardAnswer}.Serialize"/>
    /// <exception cref="ArgumentNullException">The answer, rank map, or explanation is null.</exception>
    /// <exception cref="ArgumentException">The destination is too short, a tile or rank is invalid, or the explanation contains an unpaired surrogate.</exception>
    public static int Serialize(HandDiscardAnswer value, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(value.RanksByTile);
        ArgumentNullException.ThrowIfNull(value.DetailedExplanation);

        Span<byte> entries = stackalloc byte[MaxRankCount * RankEntrySize];
        int ranksLength = 0;
        foreach (var (tile, rank) in value.RanksByTile)
        {
            if (!Tile.IsTileValid(tile.Type, tile.Value, tile.IsRedDora) || !Enum.IsDefined(rank))
                throw new ArgumentException("The answer contains an invalid tile or rank.", nameof(value));
            if (ranksLength == entries.Length)
                throw new ArgumentException("The rank map exceeds the number of distinct tiles.", nameof(value));

            Tile.Serialize(in tile, entries[ranksLength..]);
            entries[ranksLength + Tile.BinarySize] = (byte)rank;
            ranksLength += RankEntrySize;
        }

        int textLength = TextEncoding.GetByteCount(value.DetailedExplanation);
        long totalLength = 2L * sizeof(int) + ranksLength + textLength;
        if (destination.Length < totalLength)
            throw new ArgumentException($"Destination too small ({destination.Length} < {totalLength}).", nameof(destination));

        BinaryPrimitives.WriteInt32LittleEndian(destination, ranksLength);
        entries[..ranksLength].CopyTo(destination[sizeof(int)..]);
        Span<byte> textSection = destination[(sizeof(int) + ranksLength)..];
        BinaryPrimitives.WriteInt32LittleEndian(textSection, textLength);
        TextEncoding.GetBytes(value.DetailedExplanation, textSection[sizeof(int)..]);
        return (int)totalLength;
    }

    /// <inheritdoc cref="IBinarySerializable{HandDiscardAnswer}.Deserialize"/>
    public static HandDiscardAnswer Deserialize(ReadOnlySpan<byte> source, int length)
    {
        if (length < 0 || length > source.Length)
            throw new ArgumentOutOfRangeException(nameof(length));
        ReadOnlySpan<byte> payload = source[..length];
        if (payload.Length < 2 * sizeof(int))
            throw new FormatException("Missing discard answer section lengths.");

        int ranksLength = BinaryPrimitives.ReadInt32LittleEndian(payload);
        if (ranksLength < 0 || ranksLength > payload.Length - 2 * sizeof(int)
            || ranksLength > MaxRankCount * RankEntrySize || ranksLength % RankEntrySize != 0)
            throw new FormatException("Invalid rank table byte length.");

        ReadOnlySpan<byte> entries = payload.Slice(sizeof(int), ranksLength);
        ReadOnlySpan<byte> textSection = payload[(sizeof(int) + ranksLength)..];
        int textLength = BinaryPrimitives.ReadInt32LittleEndian(textSection);
        ReadOnlySpan<byte> text = textSection[sizeof(int)..];
        if (textLength != text.Length)
            throw new FormatException("The explanation byte length does not match the payload.");

        var ranks = new Dictionary<Tile, Rank>(ranksLength / RankEntrySize);
        for (int offset = 0; offset < entries.Length; offset += RankEntrySize)
        {
            Tile tile = Tile.Deserialize(entries[offset..]);
            Rank rank = (Rank)entries[offset + Tile.BinarySize];
            if (!Enum.IsDefined(rank))
                throw new FormatException($"Invalid discard rank {(byte)rank}.");
            if (!ranks.TryAdd(tile, rank))
                throw new FormatException($"Duplicate discard tile {tile}.");
        }

        if (!Utf8.IsValid(text))
            throw new FormatException("The explanation contains invalid UTF-8.");
        return new HandDiscardAnswer(ranks, TextEncoding.GetString(text));
    }
}
