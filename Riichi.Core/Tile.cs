using Riichi.Binary;
using Riichi.Common;
using System.Diagnostics.CodeAnalysis;

namespace Riichi.Core;

/// <summary>Represents a riichi mahjong tile by its type, rank, and red-five flag.</summary>
public readonly struct Tile : IEquatable<Tile>, IComparable<Tile>, ISpanParsable<Tile>, IUnmanagedFixedBinarySerializable<Tile>
{
    private const byte TileTypeMask = 0b_1110_0000;
    private const byte ValueMask = 0b_0001_1110;
    private const int ValueShift = 1;
    private const byte IsRedDoraMask = 0b_0000_0001;
    internal const int SuitCount = 4;
    internal const int FaceCodeCount = SuitCount * 16;

    // 0b 000   0000            0
    //    type  value(0-based)  isRedDora
    //
    // type 0: Characters
    // type 1: Circles
    // type 2: Bamboos
    // type 3: Honor
    // value 0-8: 1-based value 1-9
    private readonly byte _data;

    private Tile(byte data) => _data = data;

    /// <summary>Gets the one-byte size of an encoded tile.</summary>
    public static int BinarySize => 1;

    internal byte EncodedData => _data;

    /// <summary>Gets the tile type.</summary>
    public TileType Type => (TileType)(_data & TileTypeMask);

    /// <summary>Gets the rank (1 to 9 for suited tiles, 1 to 7 for honors). A red five has rank 5.</summary>
    public int Value => ((_data & ValueMask) >> ValueShift) + 1;

    /// <summary>Indicates whether this tile is a red five.</summary>
    public bool IsRedDora => (_data & IsRedDoraMask) == 1;

    /// <summary>Gets the MPSZ suit character (<c>m</c>, <c>p</c>, <c>s</c>, or <c>z</c>).</summary>
    public char TypeId => Type.Id;

    /// <summary>Gets the MPSZ rank character, with <c>0</c> denoting a red five.</summary>
    public char ValueId => (char)(IsRedDora ? '0' : ('0' + Value));

    /// <summary>Tests whether two tiles have the same type, rank, and red-five flag.</summary>
    public bool Equals(Tile other)
    {
        return _data == other._data;
    }

    /// <summary>Compares by type (characters, circles, bamboos, honors), then by rank. A regular five sorts before a red five of the same suit.</summary>
    public int CompareTo(Tile other)
    {
        return _data - other._data;
    }

    /// <summary>Tests whether <paramref name="obj"/> is a <see cref="Tile"/> equal to this tile.</summary>
    public override bool Equals(object? obj)
    {
        return obj is Tile tile && _data == tile._data;
    }

    /// <summary>Returns a hash code for the tile type, rank, and red-five flag.</summary>
    public override int GetHashCode()
    {
        return _data;
    }

    /// <summary>Returns the two-character MPSZ code, such as <c>1z</c> or <c>0p</c>.</summary>
    public override string ToString()
    {
        return new string([ValueId, TypeId]);
    }

    /// <summary>Checks that the rank is valid for the tile type and that only a suited five is marked red.</summary>
    public static bool IsTileValid(TileType tileType, int value, bool isRedDora)
    {
        return tileType switch
        {
            TileType.Honor =>
                value is >= 1 and <= 7 && !isRedDora,

            TileType.Characters or
            TileType.Circles or
            TileType.Bamboos =>
                value is >= 1 and <= 9 && (!isRedDora || value == 5),

            _ => false
        };
    }

    /// <summary>Creates a tile with the given type, rank, and red-five flag. Pass a rank of 5 for a red five.</summary>
    /// <exception cref="InvalidOperationException">The tile type, rank, and red-five flag form an invalid combination.</exception>
    public static Tile Create(TileType tileType, int value, bool isRedDora)
    {
        return CreateInternal(tileType, value, isRedDora).ThrowIfFailed().Result;
    }

    /// <summary>Tries to create a tile with the given type, rank, and red-five flag.</summary>
    /// <returns><see langword="true"/> on success, or <see langword="false"/> with <paramref name="result"/> set to its default value.</returns>
    public static bool TryCreate(TileType tileType, int value, bool isRedDora, out Tile result)
    {
        Optional<Tile> createResult = CreateInternal(tileType, value, isRedDora);
        result = createResult.Succeed ? createResult.Result : default;
        return createResult.Succeed;
    }

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider)"/>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    public static Tile Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return ParseInternal(s).ThrowIfFailed().Result;
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider, out Tile)"/>
    /// <remarks>Returns <see langword="false"/> for <see langword="null"/> input.</remarks>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Tile result)
    {
        Optional<Tile> parseResult = ParseInternal(s);
        result = parseResult.Succeed ? parseResult.Result : default;
        return parseResult.Succeed;
    }

    /// <summary>Parses exactly one ASCII digit followed by one lowercase MPSZ suit character.</summary>
    /// <param name="s">The tile code. Use <c>0</c> for a red five.</param>
    /// <param name="provider">Ignored. MPSZ notation is culture independent.</param>
    /// <exception cref="FormatException">The length, suit character, or rank is invalid.</exception>
    public static Tile Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return ParseInternal(s).ThrowIfFailed().Result;
    }

    /// <summary>Tries to parse a two-character MPSZ code such as <c>5m</c> or <c>0p</c>.</summary>
    /// <returns><see langword="true"/> on success, or <see langword="false"/> with <paramref name="result"/> set to its default value.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, [MaybeNullWhen(false)] out Tile result)
    {
        Optional<Tile> parseResult = ParseInternal(s);
        result = parseResult.Succeed ? parseResult.Result : default;
        return parseResult.Succeed;
    }

    internal static Tile FromEncodedData(byte data)
    {
        return new Tile(data);
    }

    internal ArgumentException? ValidateAndCount(Span<byte> faceCounts, Span<byte> redCounts, string? paramName = null)
    {
        if (!IsTileValid(Type, Value, IsRedDora))
            return new ArgumentException("Invalid tile.", paramName);

        // Regular and red fives count toward the same four-tile limit.
        if (++faceCounts[_data >> 1] > 4)
            return new ArgumentException("More than four copies of one tile face.", paramName);

        if (IsRedDora && ++redCounts[_data >> 5] > 1)
            return new ArgumentException("More than one red five in the same suit.", paramName);

        return null;
    }

    private static Optional<Tile> CreateInternal(TileType tileType, int value, bool isRedDora)
    {
        if (!IsTileValid(tileType, value, isRedDora))
        {
            return Optional<Tile>.Failed(new InvalidOperationException($"Invalid tile. Type: {tileType}, Value: {value}, IsRedDora: {isRedDora}"));
        }

        return Optional<Tile>.Successful(CreateWithoutCheckInternal(tileType, value, isRedDora));
    }

    private static Optional<Tile> ParseInternal(ReadOnlySpan<char> s)
    {
        if (s.Length != 2)
        {
            return Optional<Tile>.Failed(new FormatException("String length must equals to 2."));
        }

        char valueId = s[0];
        char typeId = s[1];

        if (valueId is < '0' or > '9')
        {
            return Optional<Tile>.Failed(new FormatException($"Invalid tile value id '{valueId}'."));
        }

        if (!TileType.TryParse(typeId, out TileType tileType))
        {
            return Optional<Tile>.Failed(new FormatException($"Invalid tile type id '{typeId}'."));
        }

        return ParseDigit(valueId, tileType);
    }

    internal static Optional<Tile> ParseDigit(char valueId, TileType tileType)
    {
        bool isRedDora = valueId == '0';
        int value = isRedDora ? 5 : valueId - '0';

        if (!IsTileValid(tileType, value, isRedDora))
        {
            return Optional<Tile>.Failed(new FormatException($"Invalid tile. Type: {tileType}, Value: {value}, IsRedDora: {isRedDora}"));
        }

        return Optional<Tile>.Successful(CreateWithoutCheckInternal(tileType, value, isRedDora));
    }

    private static Tile CreateWithoutCheckInternal(TileType tileType, int value, bool isRedDora)
    {
        return new Tile((byte)((int)tileType | ((value - 1) << ValueShift) | (isRedDora ? 1 : 0)));
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{Tile}.Serialize"/>
    public static void Serialize(in Tile value, Span<byte> destination)
    {
        if (destination.Length < BinarySize)
        {
            throw new ArgumentException($"Destination too small ({destination.Length} < {BinarySize}).", nameof(destination));
        }

        destination[0] = value._data;
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{Tile}.Deserialize"/>
    public static Tile Deserialize(ReadOnlySpan<byte> source)
    {
        if (source.Length < BinarySize)
        {
            throw new ArgumentException($"Source too small ({source.Length} < {BinarySize}).", nameof(source));
        }

        var tile = new Tile(source[0]);
        if (!IsTileValid(tile.Type, tile.Value, tile.IsRedDora))
            throw new FormatException($"Invalid tile encoding 0x{source[0]:X2}.");

        return tile;
    }

    /// <inheritdoc cref="Equals(Tile)"/>
    public static bool operator ==(Tile left, Tile right)
    {
        return left._data == right._data;
    }

    /// <summary>Tests whether the tiles differ in type, rank, or red-five flag.</summary>
    public static bool operator !=(Tile left, Tile right)
    {
        return left._data != right._data;
    }

    /// <summary>Tests whether the left tile sorts before the right tile.</summary>
    public static bool operator <(Tile left, Tile right)
    {
        return left._data < right._data;
    }

    /// <summary>Tests whether the left tile sorts before or is equal to the right tile.</summary>
    public static bool operator <=(Tile left, Tile right)
    {
        return left._data <= right._data;
    }

    /// <summary>Tests whether the left tile sorts after the right tile.</summary>
    public static bool operator >(Tile left, Tile right)
    {
        return left._data > right._data;
    }

    /// <summary>Tests whether the left tile sorts after or is equal to the right tile.</summary>
    public static bool operator >=(Tile left, Tile right)
    {
        return left._data >= right._data;
    }
}
