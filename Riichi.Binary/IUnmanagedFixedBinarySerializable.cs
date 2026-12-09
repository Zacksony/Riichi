namespace Riichi.Binary;

/// <summary>Defines a fixed-size binary representation with little-endian numeric fields.</summary>
/// <typeparam name="TSelf">The unmanaged value type being encoded.</typeparam>
public interface IUnmanagedFixedBinarySerializable<TSelf>
    where TSelf : unmanaged, IUnmanagedFixedBinarySerializable<TSelf>
{
    /// <summary>Gets the number of bytes in one encoded value.</summary>
    static abstract int BinarySize { get; }

    /// <summary>Writes the value to the first <see cref="BinarySize"/> bytes of the destination.</summary>
    /// <param name="value">The value to encode. Its storage may overlap the destination.</param>
    /// <param name="destination">The output buffer. Trailing bytes are preserved.</param>
    /// <exception cref="ArgumentException">The destination is shorter than <see cref="BinarySize"/>.</exception>
    static abstract void Serialize(in TSelf value, Span<byte> destination);

    /// <summary>Reads one value from the first <see cref="BinarySize"/> bytes of the source.</summary>
    /// <param name="source">The input buffer. Trailing bytes are ignored.</param>
    /// <exception cref="ArgumentException">The source is shorter than <see cref="BinarySize"/>.</exception>
    /// <exception cref="FormatException">The encoded bytes violate the type's format.</exception>
    static abstract TSelf Deserialize(ReadOnlySpan<byte> source);
}
