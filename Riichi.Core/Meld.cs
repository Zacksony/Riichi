using Riichi.Binary;
using Riichi.Common;
using System.Buffers.Binary;

namespace Riichi.Core;

/// <summary>Represents a declared chi, pon, or kan with its tiles in sorted order and any known called or added tile.</summary>
/// <remarks>Regular and red fives of the same suit share a face. A meld may contain at most one red five.</remarks>
public readonly partial struct Meld : IEquatable<Meld>, IComparable<Meld>, ISpanParsable<Meld>, IUnmanagedFixedBinarySerializable<Meld>
{
    private const int TypeShift = 6;
    private const int SourceShift = 9;
    private const int RedShift = 11;
    private const int CalledShift = 12;
    private const int AddedShift = 14;

    // [15:14] added index | [13:12] called index | [11] red
    // [10:9] source | [8:6] type | [5:0] base face
    private readonly ushort _data;

    private Meld(ushort data) => _data = data;

    /// <summary>Gets the two-byte size of an encoded meld.</summary>
    public static int BinarySize => 2;

    internal ushort EncodedData => _data;

    internal int BaseFaceCode => _data & 0x3F;

    /// <summary>Gets the kind of meld.</summary>
    public MeldType Type => (MeldType)((_data >> TypeShift) & 7);

    /// <summary>Gets the discarder's seat relative to the caller, or <see cref="MeldSource.None"/> for a concealed kan or an unspecified source.</summary>
    public MeldSource Source => (MeldSource)((_data >> SourceShift) & 3);

    /// <summary>Indicates whether the meld contains a red five.</summary>
    public bool HasRedDora => ((_data >> RedShift) & 1) != 0;

    /// <summary>Indicates whether this value represents a chi, pon, or kan. The default value is an invalid meld.</summary>
    public bool IsValid => TileCount != 0;

    /// <summary>Indicates whether the meld is a chi, pon, open kan, or added kan.</summary>
    public bool IsOpen => Type 
        is MeldType.Chi 
        or MeldType.Pon
        or MeldType.Daiminkan
        or MeldType.Kakan;

    /// <summary>Indicates whether the meld is an open, concealed, or added kan.</summary>
    public bool IsKan => Type 
        is MeldType.Daiminkan 
        or MeldType.Ankan 
        or MeldType.Kakan;

    /// <summary>Gets the physical tile count (three for a chi or pon, four for a kan, and zero for an invalid meld).</summary>
    public int TileCount => Type switch
    {
        MeldType.Chi or MeldType.Pon => 3,
        MeldType.Daiminkan or MeldType.Ankan or MeldType.Kakan => 4,
        _ => 0
    };

    /// <summary>Gets the lowest tile face in a sequence or the shared face of a triplet or kan, represented as a non-red tile.</summary>
    /// <exception cref="InvalidOperationException">The meld is invalid.</exception>
    public Tile BaseTile => IsValid
        ? Tile.FromEncodedData((byte)(BaseFaceCode << 1))
        : throw new InvalidOperationException("Invalid meld.");

    /// <summary>Indicates whether the called tile is recorded. MPSZ meld notation omits this information.</summary>
    public bool HasCalledTile => IsOpen && Source != MeldSource.None;

    /// <summary>Indicates whether the tile added to a pon is known. Shorthand such as <c>[5550p=]</c> leaves the added tile unspecified.</summary>
    public bool HasAddedTile => Type == MeldType.Kakan && (_data >> AddedShift) != 0;

    /// <summary>Gets the zero-based index of the called tile in sorted order, or <c>-1</c> if none is recorded.</summary>
    public int CalledTileIndex => HasCalledTile ? (_data >> CalledShift) & 3 : -1;

    /// <summary>Gets the zero-based index of the added tile in sorted order, or <c>-1</c> if none is known.</summary>
    public int AddedTileIndex => HasAddedTile ? (_data >> AddedShift) & 3 : -1;

    /// <summary>Gets the tile called from another player, including its red-five flag.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasCalledTile"/> is <see langword="false"/>.</exception>
    public Tile CalledTile => HasCalledTile
        ? this[CalledTileIndex]
        : throw new InvalidOperationException("This meld has no known called tile.");

    /// <summary>Gets the tile added to the original pon, including its red-five flag.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HasAddedTile"/> is <see langword="false"/>.</exception>
    public Tile AddedTile => HasAddedTile
        ? this[AddedTileIndex]
        : throw new InvalidOperationException("This meld has no known added tile.");

    // Preserve the previous Hand's face-first ordering, not raw ushort order.
    private int SortKey => (BaseFaceCode << 10) | ((int)Type << 7)
        | ((int)Source << 5) | ((HasRedDora ? 1 : 0) << 4)
        | (((_data >> CalledShift) & 3) << 2) | ((_data >> AddedShift) & 3);

    /// <summary>Gets the tile at the given zero-based index in the sorted meld.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the meld's tile range.</exception>
    public Tile this[int index]
    {
        get
        {
            if (index < 0 || index >= TileCount)
                throw new ArgumentOutOfRangeException(nameof(index));

            int face = BaseFaceCode + (Type == MeldType.Chi ? index : 0);
            bool red = HasRedDora && (Type == MeldType.Chi
                ? (face & 0xF) == 4
                : index == TileCount - 1);

            return Tile.FromEncodedData((byte)((face << 1) | (red ? 1 : 0)));
        }
    }

    /// <summary>Creates a chi from three consecutive tiles of one numbered suit. The group must include <paramref name="calledTile"/> from the player to the left.</summary>
    /// <exception cref="ArgumentException">The tiles, called tile, or discard source are invalid.</exception>
    public static Meld CreateChi(Tile a, Tile b, Tile c, Tile calledTile, MeldSource source)
    {
        return CreateGroup(MeldType.Chi, [a, b, c], calledTile, source).ThrowIfFailed().Result;
    }

    /// <summary>Creates a pon from three tiles of the same face and records the called tile and its source.</summary>
    /// <exception cref="ArgumentException">The tiles, called tile, or discard source are invalid.</exception>
    public static Meld CreatePon(Tile a, Tile b, Tile c, Tile calledTile, MeldSource source)
    {
        return CreateGroup(MeldType.Pon, [a, b, c], calledTile, source).ThrowIfFailed().Result;
    }

    /// <summary>Creates an open kan from four tiles of the same face and records the called tile and its source.</summary>
    /// <exception cref="ArgumentException">The tiles, called tile, or discard source are invalid.</exception>
    public static Meld CreateDaiminkan(Tile a, Tile b, Tile c, Tile d, Tile calledTile, MeldSource source)
    {
        return CreateGroup(MeldType.Daiminkan, [a, b, c, d], calledTile, source).ThrowIfFailed().Result;
    }

    /// <summary>Creates a concealed kan from four tiles of the same face.</summary>
    /// <exception cref="ArgumentException">The tiles are invalid, have different faces, or include more than one red five.</exception>
    public static Meld CreateAnkan(Tile a, Tile b, Tile c, Tile d)
    {
        return CreateGroup(MeldType.Ankan, [a, b, c, d]).ThrowIfFailed().Result;
    }

    /// <summary>Upgrades a pon to an added kan, retaining its call information and recording the added tile and its red-five flag.</summary>
    /// <exception cref="ArgumentException">The original meld type is invalid or the added tile cannot complete a valid kan.</exception>
    public static Meld CreateKakan(Meld pon, Tile addedTile)
    {
        if (pon.Type != MeldType.Pon)
            throw new ArgumentException("Only a pon can be upgraded to kakan.", nameof(pon));

        if (ValidateTile(addedTile) is { } error)
            throw error;
        if ((addedTile.EncodedData >> 1) != pon.BaseFaceCode)
            throw new ArgumentException("Added tile must have the same face.", nameof(addedTile));
        if (pon.HasRedDora && addedTile.IsRedDora)
            throw new ArgumentException("Multiple red fives are not supported.", nameof(addedTile));

        bool red = pon.HasRedDora || addedTile.IsRedDora;
        int called = pon.HasCalledTile && pon.CalledTile.IsRedDora ? 3 : 0;

        return Pack(pon.BaseFaceCode, MeldType.Kakan, pon.Source, red, called, GetAddedIndex(red, addedTile));
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{Meld}.Serialize"/>
    public static void Serialize(in Meld value, Span<byte> destination)
    {
        if (!BinaryPrimitives.TryWriteUInt16LittleEndian(destination, value._data))
            throw new ArgumentException($"Destination too small ({destination.Length} < {BinarySize}).", nameof(destination));
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{Meld}.Deserialize"/>
    /// <remarks>Two zero bytes represent the default, invalid meld.</remarks>
    public static Meld Deserialize(ReadOnlySpan<byte> source)
    {
        if (!BinaryPrimitives.TryReadUInt16LittleEndian(source, out ushort data))
            throw new ArgumentException($"Source too small ({source.Length} < {BinarySize}).", nameof(source));

        var meld = new Meld(data);
        if (data != 0 && !meld.IsCanonicalGroup())
            throw new FormatException($"Invalid meld encoding 0x{data:X4}.");

        return meld;
    }

    /// <summary>Copies the meld's tiles in sorted order to the start of the destination.</summary>
    /// <exception cref="InvalidOperationException">The meld is invalid.</exception>
    /// <exception cref="ArgumentException">The destination has fewer than <see cref="TileCount"/> elements.</exception>
    public void CopyTilesTo(Span<Tile> destination)
    {
        if (!IsValid)
            throw new InvalidOperationException("Invalid meld.");
        if (destination.Length < TileCount)
            throw new ArgumentException("Destination is too small.", nameof(destination));

        for (int i = 0; i < TileCount; i++)
            destination[i] = this[i];
    }

    /// <summary>Compares melds by base face, type, source, red-five flag, called tile index, and added tile index, in that order.</summary>
    public int CompareTo(Meld other)
    {
        return SortKey.CompareTo(other.SortKey);
    }

    /// <summary>Tests whether two melds have identical tiles, type, discard source, called tile, and added tile.</summary>
    public bool Equals(Meld other)
    {
        return _data == other._data;
    }

    /// <summary>Tests whether <paramref name="obj"/> is a <see cref="Meld"/> equal to this meld.</summary>
    public override bool Equals(object? obj)
    {
        return obj is Meld other && Equals(other);
    }

    /// <summary>Returns a hash code for the meld's type, tiles, source, and called and added tile indices.</summary>
    public override int GetHashCode()
    {
        return _data;
    }

    internal static Meld FromEncodedData(ushort data)
    {
        return new(data);
    }

    internal bool IsCanonicalGroup()
    {
        int count = TileCount;
        if (count == 0 || CalledTileIndex >= count)
            return false;

        // A known call belongs to the original pon, before the recorded addition.
        if (Type == MeldType.Kakan && HasCalledTile && (!HasAddedTile || CalledTileIndex == AddedTileIndex))
            return false;

        Span<Tile> tiles = stackalloc Tile[4];
        CopyTilesTo(tiles);
        Optional<Meld> canonical = CreateGroup(Type, tiles[..count],
            HasCalledTile ? CalledTile : null, HasCalledTile ? Source : MeldSource.None,
            HasAddedTile ? AddedTile : null);
        return canonical.Succeed && canonical.Result == this;
    }

    private static Optional<Meld> CreateGroup(MeldType type, ReadOnlySpan<Tile> tiles,
        Tile? calledTile = null, MeldSource source = MeldSource.None, Tile? addedTile = null)
    {
        if (calledTile.HasValue && (source is not (MeldSource.Shimocha or MeldSource.Toimen or MeldSource.Kamicha)
            || (type == MeldType.Chi && source != MeldSource.Kamicha)))
        {
            return Optional<Meld>.Failed(new ArgumentException("Invalid meld source.", nameof(source)));
        }

        int minFace = int.MaxValue;
        int maxFace = -1;
        ulong faceMask = 0;
        int redCount = 0;
        bool containsCalled = false;

        foreach (Tile tile in tiles)
        {
            if (ValidateTile(tile) is { } error)
                return Optional<Meld>.Failed(error);
            int face = tile.EncodedData >> 1;
            minFace = Math.Min(minFace, face);
            maxFace = Math.Max(maxFace, face);
            faceMask |= 1UL << face;
            if (tile.IsRedDora)
                redCount++;
            if (calledTile.HasValue && tile == calledTile.Value)
                containsCalled = true;
        }

        if (redCount > 1)
            return Optional<Meld>.Failed(new ArgumentException("Multiple red fives are not supported.", nameof(tiles)));

        if (type == MeldType.Chi)
        {
            if ((minFace >> 4) == 3 || (minFace >> 4) != (maxFace >> 4)
                || maxFace != minFace + 2 || (faceMask >> minFace) != 0b111UL)
                return Optional<Meld>.Failed(new ArgumentException("Invalid chi tiles.", nameof(tiles)));
        }
        else if (minFace != maxFace)
        {
            return Optional<Meld>.Failed(new ArgumentException("All tiles must have the same face.", nameof(tiles)));
        }

        int calledIndex = 0;
        if (calledTile is Tile called)
        {
            if (!containsCalled)
                return Optional<Meld>.Failed(new ArgumentException("Called tile must belong to this meld.", nameof(calledTile)));

            calledIndex = type == MeldType.Chi
                ? (called.EncodedData >> 1) - minFace
                : called.IsRedDora ? tiles.Length - 1 : 0;
        }

        bool red = redCount != 0;
        int addedIndex = type == MeldType.Kakan ? GetAddedIndex(red, addedTile) : 0;
        return Optional<Meld>.Successful(Pack(minFace, type, source, red, calledIndex, addedIndex));
    }

    private static int GetAddedIndex(bool hasRed, Tile? addedTile)
    {
        // Equal ordinary tiles are interchangeable. Zero is reserved for an ambiguous shorthand.
        if (!hasRed)
            return 3;
        return addedTile switch
        {
            null => 0,
            { IsRedDora: true } => 3,
            _ => 2
        };
    }

    private static ArgumentException? ValidateTile(Tile tile) =>
        Tile.IsTileValid(tile.Type, tile.Value, tile.IsRedDora) ? null : new ArgumentException("Invalid tile.", nameof(tile));

    private static Meld Pack(int face, MeldType type, MeldSource source, bool red, int called, int added)
        => new((ushort)(face | ((int)type << TypeShift) | ((int)source << SourceShift)
            | ((red ? 1 : 0) << RedShift) | (called << CalledShift) | (added << AddedShift)));

    /// <inheritdoc cref="Equals(Meld)"/>
    public static bool operator ==(Meld left, Meld right)
    {
        return left.Equals(right);
    }

    /// <summary>Tests whether the melds differ in type, tiles, discard source, called tile, or added tile.</summary>
    public static bool operator !=(Meld left, Meld right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tests whether the left meld sorts before the right meld.</summary>
    public static bool operator <(Meld left, Meld right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Tests whether the left meld sorts before or is equal to the right meld.</summary>
    public static bool operator <=(Meld left, Meld right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Tests whether the left meld sorts after the right meld.</summary>
    public static bool operator >(Meld left, Meld right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Tests whether the left meld sorts after or is equal to the right meld.</summary>
    public static bool operator >=(Meld left, Meld right)
    {
        return left.CompareTo(right) >= 0;
    }
}
