using System;

namespace Riichi.Core;

public readonly struct Meld : IEquatable<Meld>, IComparable<Meld>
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

    internal ushort EncodedData => _data;

    internal int BaseFaceCode => _data & 0x3F;

    public MeldType Type => (MeldType)((_data >> TypeShift) & 7);

    public MeldSource Source => (MeldSource)((_data >> SourceShift) & 3);

    public bool HasRedDora => ((_data >> RedShift) & 1) != 0;

    public bool IsValid => TileCount != 0;

    public bool IsOpen => Type 
        is MeldType.Chi 
        or MeldType.Pon
        or MeldType.Daiminkan
        or MeldType.Kakan;

    public bool IsKan => Type 
        is MeldType.Daiminkan 
        or MeldType.Ankan 
        or MeldType.Kakan;

    public int TileCount => Type switch
    {
        MeldType.Chi or MeldType.Pon => 3,
        MeldType.Daiminkan or MeldType.Ankan or MeldType.Kakan => 4,
        _ => 0
    };

    public Tile BaseTile => IsValid
        ? Tile.FromEncodedData((byte)(BaseFaceCode << 1))
        : throw new InvalidOperationException("Invalid meld.");

    public bool HasCalledTile => IsOpen;
    public bool HasAddedTile => Type == MeldType.Kakan;

    public int CalledTileIndex => HasCalledTile ? (_data >> CalledShift) & 3 : -1;
    public int AddedTileIndex => HasAddedTile ? (_data >> AddedShift) & 3 : -1;

    public Tile CalledTile => HasCalledTile
        ? this[CalledTileIndex]
        : throw new InvalidOperationException("This meld has no called tile.");

    public Tile AddedTile => HasAddedTile
        ? this[AddedTileIndex]
        : throw new InvalidOperationException("This meld has no added tile.");

    // Preserve the previous Hand's face-first ordering, not raw ushort order.
    private int SortKey => (BaseFaceCode << 10) | ((int)Type << 7)
        | ((int)Source << 5) | ((HasRedDora ? 1 : 0) << 4)
        | (((_data >> CalledShift) & 3) << 2) | ((_data >> AddedShift) & 3);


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

    public void CopyTilesTo(Span<Tile> destination)
    {
        if (!IsValid)
            throw new InvalidOperationException("Invalid meld.");
        if (destination.Length < TileCount)
            throw new ArgumentException("Destination is too small.", nameof(destination));

        for (int i = 0; i < TileCount; i++)
            destination[i] = this[i];
    }

    public static Meld CreateChi(Tile a, Tile b, Tile c, Tile calledTile, MeldSource source)
    {
        return CreateGroup(MeldType.Chi, [a, b, c], calledTile, source);
    }

    public static Meld CreatePon(Tile a, Tile b, Tile c, Tile calledTile, MeldSource source)
    {
        return CreateGroup(MeldType.Pon, [a, b, c], calledTile, source);
    }

    public static Meld CreateDaiminkan(Tile a, Tile b, Tile c, Tile d, Tile calledTile, MeldSource source)
    {
        return CreateGroup(MeldType.Daiminkan, [a, b, c, d], calledTile, source);
    }

    public static Meld CreateAnkan(Tile a, Tile b, Tile c, Tile d)
    {
        return CreateGroup(MeldType.Ankan, [a, b, c, d], null, MeldSource.None);
    }

    public static Meld CreateKakan(Meld pon, Tile addedTile)
    {
        if (pon.Type != MeldType.Pon)
            throw new ArgumentException("Only a pon can be upgraded to kakan.", nameof(pon));

        ValidateTile(addedTile);
        if ((addedTile.EncodedData >> 1) != pon.BaseFaceCode)
            throw new ArgumentException("Added tile must have the same face.", nameof(addedTile));
        if (pon.HasRedDora && addedTile.IsRedDora)
            throw new ArgumentException("Multiple red fives are not supported.", nameof(addedTile));

        bool red = pon.HasRedDora || addedTile.IsRedDora;
        int called = pon.CalledTile.IsRedDora ? 3 : 0;
        int added = addedTile.IsRedDora ? 3 : red ? 2 : 3;

        return Pack(pon.BaseFaceCode, MeldType.Kakan, pon.Source, red, called, added);
    }

    internal static Meld FromEncodedData(ushort data)
    {
        return new(data);
    }

    private static Meld CreateGroup(MeldType type, ReadOnlySpan<Tile> tiles, Tile? calledTile, MeldSource source)
    {
        if (type == MeldType.Ankan)
        {
            if (source != MeldSource.None || calledTile.HasValue)
                throw new ArgumentException("An ankan has no called tile or source.");
        }
        else if (source is not (MeldSource.Shimocha or MeldSource.Toimen or MeldSource.Kamicha)
            || (type == MeldType.Chi && source != MeldSource.Kamicha))
        {
            throw new ArgumentException("Invalid meld source.", nameof(source));
        }

        int minFace = int.MaxValue;
        int maxFace = -1;
        ulong faceMask = 0;
        int redCount = 0;
        bool containsCalled = false;

        foreach (Tile tile in tiles)
        {
            ValidateTile(tile);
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
            throw new ArgumentException("Multiple red fives are not supported.", nameof(tiles));

        if (type == MeldType.Chi)
        {
            if ((minFace >> 4) == 3 || (minFace >> 4) != (maxFace >> 4)
                || maxFace != minFace + 2 || (faceMask >> minFace) != 0b111UL)
                throw new ArgumentException("Invalid chi tiles.", nameof(tiles));
        }
        else if (minFace != maxFace)
        {
            throw new ArgumentException("All tiles must have the same face.", nameof(tiles));
        }

        int calledIndex = 0;
        if (calledTile is Tile called)
        {
            if (!containsCalled)
                throw new ArgumentException("Called tile must belong to this meld.", nameof(calledTile));

            calledIndex = type == MeldType.Chi
                ? (called.EncodedData >> 1) - minFace
                : called.IsRedDora ? tiles.Length - 1 : 0;
        }

        return Pack(minFace, type, source, redCount != 0, calledIndex, 0);
    }

    private static void ValidateTile(Tile tile)
    {
        if (!Tile.IsTileValid(tile.Type, tile.Value, tile.IsRedDora))
            throw new ArgumentException("Invalid tile.", nameof(tile));
    }

    private static Meld Pack(int face, MeldType type, MeldSource source, bool red, int called, int added)
        => new((ushort)(face | ((int)type << TypeShift) | ((int)source << SourceShift)
            | ((red ? 1 : 0) << RedShift) | (called << CalledShift) | (added << AddedShift)));
        
    public int CompareTo(Meld other)
    {
        return SortKey.CompareTo(other.SortKey);
    }

    public bool Equals(Meld other)
    {
        return _data == other._data;
    }

    public override bool Equals(object? obj)
    {
        return obj is Meld other && Equals(other);
    }

    public override int GetHashCode()
    {
        return _data;
    }

    public static bool operator ==(Meld left, Meld right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(Meld left, Meld right)
    {
        return !left.Equals(right);
    }

    public static bool operator <(Meld left, Meld right)
    {
        return left.CompareTo(right) < 0;
    }

    public static bool operator <=(Meld left, Meld right)
    {
        return left.CompareTo(right) <= 0;
    }

    public static bool operator >(Meld left, Meld right)
    {
        return left.CompareTo(right) > 0;
    }

    public static bool operator >=(Meld left, Meld right)
    {
        return left.CompareTo(right) >= 0;
    }
}
