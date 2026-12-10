using Riichi.Binary;
using System.Buffers.Binary;

namespace Riichi.DiscardProblem;

/// <summary>Stores a notebook entry's UTC timestamps and practice counts.</summary>
/// <param name="CreateTimeUtc">The time the entry was created.</param>
/// <param name="UpdateTimeUtc">The time the entry was last updated.</param>
/// <param name="AttemptCount">The number of recorded attempts, including mistakes.</param>
/// <param name="MistakeCount">The number of incorrect attempts.</param>
/// <remarks>The two UTC <see cref="DateTime.ToBinary"/> values precede the two unsigned counts in little-endian order. All-zero bytes represent the default metadata.</remarks>
public record struct HandDiscardProblemMetaData(
    DateTime CreateTimeUtc,
    DateTime UpdateTimeUtc,
    uint AttemptCount,
    uint MistakeCount
) : IUnmanagedFixedBinarySerializable<HandDiscardProblemMetaData>
{
    private static readonly long MinUtc = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc).ToBinary();
    private static readonly long MaxUtc = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc).ToBinary();

    /// <summary>Gets the 24-byte size of an encoded metadata record.</summary>
    public static int BinarySize => 24;

    /// <summary>Creates metadata with both timestamps set to the current UTC time and both counts set to zero.</summary>
    public static HandDiscardProblemMetaData New()
    {
        DateTime now = DateTime.UtcNow;
        return new(now, now, 0, 0);
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{HandDiscardProblemMetaData}.Serialize"/>
    /// <exception cref="ArgumentException">The destination is too short, the timestamps are non-UTC or out of order, or mistakes exceed attempts.</exception>
    public static void Serialize(in HandDiscardProblemMetaData value, Span<byte> destination)
    {
        if (destination.Length < BinarySize)
            throw new ArgumentException("The destination is too short for problem metadata.", nameof(destination));

        // Read all fields before writing to a potentially overlapping destination.
        long created = value.CreateTimeUtc.ToBinary();
        long updated = value.UpdateTimeUtc.ToBinary();
        uint attempts = value.AttemptCount;
        uint mistakes = value.MistakeCount;
        if (!IsValidEncoding(created, updated, attempts, mistakes))
            throw new ArgumentException("Invalid UTC timestamps or practice counts.", nameof(value));

        BinaryPrimitives.WriteInt64LittleEndian(destination, created);
        BinaryPrimitives.WriteInt64LittleEndian(destination[8..], updated);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[16..], attempts);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[20..], mistakes);
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{HandDiscardProblemMetaData}.Deserialize"/>
    public static HandDiscardProblemMetaData Deserialize(ReadOnlySpan<byte> source)
    {
        if (source.Length < BinarySize)
            throw new ArgumentException("The source is too short for problem metadata.", nameof(source));

        long created = BinaryPrimitives.ReadInt64LittleEndian(source);
        long updated = BinaryPrimitives.ReadInt64LittleEndian(source[8..]);
        uint attempts = BinaryPrimitives.ReadUInt32LittleEndian(source[16..]);
        uint mistakes = BinaryPrimitives.ReadUInt32LittleEndian(source[20..]);
        if (!IsValidEncoding(created, updated, attempts, mistakes))
            throw new FormatException("Invalid UTC timestamps or practice counts.");

        return new(DateTime.FromBinary(created), DateTime.FromBinary(updated), attempts, mistakes);
    }

    private static bool IsValidEncoding(long created, long updated, uint attempts, uint mistakes) =>
        (created == 0 && updated == 0 && attempts == 0 && mistakes == 0)
        || (created >= MinUtc && updated >= created && updated <= MaxUtc && mistakes <= attempts);

    internal void Touch()
    {
        DateTime now = DateTime.UtcNow;
        if (now > UpdateTimeUtc)
            UpdateTimeUtc = now;
    }
}
