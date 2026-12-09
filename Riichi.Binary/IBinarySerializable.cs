namespace Riichi.Binary;

/// <summary>Defines binary serialization of a type with an explicitly sized payload.</summary>
/// <typeparam name="TSelf">The type being encoded.</typeparam>
public interface IBinarySerializable<TSelf>
    where TSelf : IBinarySerializable<TSelf>
{
    /// <summary>Writes the value at the start of the destination and preserves any trailing bytes.</summary>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The destination is too short for the encoded value.</exception>
    static abstract int Serialize(TSelf value, Span<byte> destination);

    /// <summary>Reads a value from the first <paramref name="length"/> bytes of the source.</summary>
    /// <param name="source">The input buffer. Bytes beyond the payload are ignored.</param>
    /// <param name="length">The byte length of the encoded value.</param>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or exceeds the source length.</exception>
    /// <exception cref="FormatException">The payload violates the type's format.</exception>
    static abstract TSelf Deserialize(ReadOnlySpan<byte> source, int length);
}
