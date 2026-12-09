using System;

namespace Riichi.Core;

/// <summary>Stores the concealed tiles, declared melds, and drawn-tile marker of a hand.</summary>
/// <remarks>Action methods update the hand shape. The caller validates round-specific rules.</remarks>
public readonly struct Hand : IEquatable<Hand>
{
    public const int MaxEffectiveCount = 14;
    public const int MaxMeldCount = 4;

    // Bits  0..111: loose tiles grow upward (8 bits each).
    //               melds grow downward from bit 111 (16 bits each).
    // Bits 112..115: loose tile count
    // Bits 116..118: meld count
    // Bits 119..122: drawn tile index + 1 (0 means no drawn tile)
    // Bits 123..127: reserved, always zero
    private const int PayloadBits = 112;
    private const int MeldBits = 16;
    private const int CountShift = 112;
    private const int MeldCountShift = 116;
    private const int DrawnShift = 119;

    private readonly UInt128 _data;

    private Hand(UInt128 data) => _data = data;

    public static Hand Empty => default;

    public int ConcealedCount => (int)((_data >> CountShift) & (UInt128)0xF);
    public int MeldCount => (int)((_data >> MeldCountShift) & (UInt128)0x7);
    public int DrawnTileIndex => (int)((_data >> DrawnShift) & (UInt128)0xF) - 1;

    // A declared kan occupies three effective slots, but contains four tiles.
    public int EffectiveCount => ConcealedCount + 3 * MeldCount;
    public int PhysicalCount => EffectiveCount + KanCount;
    public bool HasDrawnTile => DrawnTileIndex >= 0;
    public Tile? DrawnTile => HasDrawnTile ? this[DrawnTileIndex] : null;
    public bool IsEmpty => EffectiveCount == 0;
    public bool IsCompleteSize => EffectiveCount == 14; // Does not imply agari.

    public int KanCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < MeldCount; i++)
            {
                if (GetMeldType(i) is MeldType.Daiminkan or MeldType.Ankan or MeldType.Kakan)
                    count++;
            }
            return count;
        }
    }

    public bool IsMenzen
    {
        get
        {
            for (int i = 0; i < MeldCount; i++)
            {
                if (GetMeldType(i) != MeldType.Ankan)
                    return false;
            }
            return true;
        }
    }

    public Tile this[int index]
    {
        get
        {
            CheckIndex(index, ConcealedCount);
            return Tile.FromEncodedData((byte)((_data >> (index * 8)) & (UInt128)0xFF));
        }
    }

    public Meld GetMeld(int index)
    {
        CheckIndex(index, MeldCount);
        return Meld.FromEncodedData(GetMeldCode(index));
    }

    private ushort GetMeldCode(int index) =>
        (ushort)((_data >> (PayloadBits - (index + 1) * MeldBits)) & (UInt128)0xFFFF);

    private MeldType GetMeldType(int index) =>
        Meld.FromEncodedData(GetMeldCode(index)).Type;

    public void CopyConcealedTo(Span<Tile> destination)
    {
        if (destination.Length < ConcealedCount)
            throw new ArgumentException("Destination is too small.", nameof(destination));

        for (int i = 0; i < ConcealedCount; i++)
            destination[i] = this[i];
    }

    public void CopyMeldsTo(Span<Meld> destination)
    {
        if (destination.Length < MeldCount)
            throw new ArgumentException("Destination is too small.", nameof(destination));

        for (int i = 0; i < MeldCount; i++)
            destination[i] = GetMeld(i);
    }

    public static Hand Create(
        ReadOnlySpan<Tile> concealed,
        ReadOnlySpan<Meld> melds = default,
        int drawnTileIndex = -1)
    {
        CheckCapacity(concealed.Length, melds.Length);
        CheckDrawnIndex(drawnTileIndex, concealed.Length);

        Tile? drawn = drawnTileIndex < 0 ? null : concealed[drawnTileIndex];

        Span<Tile> sortedTiles = stackalloc Tile[MaxEffectiveCount];
        concealed.CopyTo(sortedTiles);
        sortedTiles = sortedTiles[..concealed.Length];
        sortedTiles.Sort();

        Span<Meld> sortedMelds = stackalloc Meld[MaxMeldCount];
        sortedMelds = sortedMelds[..melds.Length];

        // Face codes are 0..63 (four suits with 16 slots each).
        Span<byte> faceCounts = stackalloc byte[64];
        Span<byte> redCounts = stackalloc byte[4];
        faceCounts.Clear();
        redCounts.Clear();

        foreach (Tile tile in sortedTiles)
            ValidateAndCount(tile, faceCounts, redCounts);

        for (int i = 0; i < melds.Length; i++)
        {
            Meld meld = melds[i];
            if (!meld.IsValid)
                throw new ArgumentException("Invalid meld.", nameof(melds));

            for (int j = 0; j < meld.TileCount; j++)
                ValidateAndCount(meld[j], faceCounts, redCounts);

            sortedMelds[i] = meld;
        }
        sortedMelds.Sort();

        UInt128 data = (UInt128)0;
        for (int i = 0; i < sortedTiles.Length; i++)
            data |= (UInt128)sortedTiles[i].EncodedData << (i * 8);

        for (int i = 0; i < sortedMelds.Length; i++)
            data |= (UInt128)sortedMelds[i].EncodedData << (PayloadBits - (i + 1) * MeldBits);

        // Identical Tile values have no individual physical identity.
        // Use the first equal tile as the canonical drawn-tile index.
        int drawnCode = drawn.HasValue ? sortedTiles.IndexOf(drawn.Value) + 1 : 0;

        data |= (UInt128)concealed.Length << CountShift;
        data |= (UInt128)melds.Length << MeldCountShift;
        data |= (UInt128)drawnCode << DrawnShift;

        return new Hand(data);
    }

    public Hand WithDrawnTileIndex(int index)
    {
        CheckDrawnIndex(index, ConcealedCount);
        if (index >= 0)
        {
            Tile tile = this[index];
            while (index > 0 && this[index - 1] == tile)
                index--;
        }

        UInt128 mask = (UInt128)0xF << DrawnShift;
        return new Hand((_data & ~mask) | ((UInt128)(index + 1) << DrawnShift));
    }

    public Hand Add(Tile tile)
    {
        CheckCapacity(ConcealedCount + 1, MeldCount);
        if (!Tile.IsTileValid(tile.Type, tile.Value, tile.IsRedDora))
            throw new ArgumentException("Invalid tile.", nameof(tile));

        CountFaceAndRed(tile, out int total, out int reds);
        if (total >= 4 || (tile.IsRedDora && reds >= 1))
            throw new ArgumentException("Tile availability exceeded.", nameof(tile));

        int index = 0;
        while (index < ConcealedCount && this[index] < tile)
            index++;

        int drawn = DrawnTileIndex;
        if (drawn >= 0)
        {
            if (this[drawn] == tile)
                drawn = index; // First equal tile is canonical.
            else if (drawn >= index)
                drawn++;
        }

        UInt128 payload = _data & LowMask(ConcealedCount * 8);
        UInt128 lower = payload & LowMask(index * 8);
        UInt128 upper = payload & ~LowMask(index * 8);

        payload = lower | ((UInt128)tile.EncodedData << (index * 8)) | (upper << 8);
        return WithConcealedPayload(payload, ConcealedCount + 1, drawn);
    }

    public Hand RemoveAt(int index)
    {
        CheckIndex(index, ConcealedCount);

        int drawn = DrawnTileIndex;
        if (drawn == index)
            drawn = -1;
        else if (drawn > index)
            drawn--;

        UInt128 payload = _data & LowMask(ConcealedCount * 8);
        UInt128 lower = payload & LowMask(index * 8);
        UInt128 upper = payload & ~LowMask((index + 1) * 8);

        return WithConcealedPayload(lower | (upper >> 8), ConcealedCount - 1, drawn);
    }

    public Hand ReplaceAt(int index, Tile tile)
    {
        CheckIndex(index, ConcealedCount);

        if (this[index] == tile)
            return this;

        bool replacesDrawn = index == DrawnTileIndex;
        Hand next = RemoveAt(index).Add(tile);
        return replacesDrawn ? next.WithDrawnTileIndex(next.IndexOf(tile)) : next;
    }

    private static UInt128 LowMask(int bits) => ((UInt128)1 << bits) - (UInt128)1;

    private Hand WithConcealedPayload(UInt128 payload, int count, int drawn)
    {
        UInt128 clearMask = LowMask(ConcealedCount * 8)
                          | ((UInt128)0xF << CountShift)
                          | ((UInt128)0xF << DrawnShift);

        return new Hand((_data & ~clearMask)
                      | payload
                      | ((UInt128)count << CountShift)
                      | ((UInt128)(drawn + 1) << DrawnShift));
    }

    public Hand WithMelds(ReadOnlySpan<Meld> melds)
    {
        Span<Tile> tiles = stackalloc Tile[MaxEffectiveCount];
        CopyConcealedTo(tiles);
        return Create(tiles[..ConcealedCount], melds, DrawnTileIndex);
    }

    public Hand AddMeld(Meld meld)
    {
        CheckCapacity(ConcealedCount, MeldCount + 1);
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyMeldsTo(melds);
        melds[MeldCount] = meld;
        return WithMelds(melds[..(MeldCount + 1)]);
    }

    public Hand RemoveMeldAt(int index)
    {
        CheckIndex(index, MeldCount);
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyMeldsTo(melds);
        melds[(index + 1)..MeldCount].CopyTo(melds[index..]);
        return WithMelds(melds[..(MeldCount - 1)]);
    }

    public Hand ReplaceMeldAt(int index, Meld meld)
    {
        CheckIndex(index, MeldCount);
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyMeldsTo(melds);
        melds[index] = meld;
        return WithMelds(melds[..MeldCount]);
    }

    public Hand Draw(Tile tile)
    {
        RequireEffectiveCount(13);
        if (HasDrawnTile)
            throw new InvalidOperationException("A drawn tile is already marked.");

        Hand next = Add(tile);
        return next.WithDrawnTileIndex(next.IndexOf(tile));
    }

    public Hand DiscardAt(int index)
    {
        RequireEffectiveCount(14);
        return RemoveAt(index).WithDrawnTileIndex(-1);
    }

    public Hand ApplyMeld(Meld meld)
    {
        if (!meld.IsValid)
            throw new ArgumentException("Invalid meld.", nameof(meld));
        if (meld.Type is MeldType.Kakan)
            throw new ArgumentException("Use UpgradePon for an added kan.", nameof(meld));

        RequireEffectiveCount(meld.Type == MeldType.Ankan ? 14 : 13);
        if (meld.Type != MeldType.Ankan && HasDrawnTile)
            throw new InvalidOperationException("Cannot call with a marked drawn tile.");

        if (MeldCount == MaxMeldCount)
            throw new InvalidOperationException("Hand already has four declared groups.");

        Span<Tile> tiles = stackalloc Tile[MaxEffectiveCount];
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyConcealedTo(tiles);
        CopyMeldsTo(melds);
        int count = ConcealedCount;

        for (int i = 0; i < meld.TileCount; i++)
        {
            if (i != meld.CalledTileIndex)
                RemoveMatching(tiles, ref count, meld[i]);
        }

        melds[MeldCount] = meld;
        return Create(tiles[..count], melds[..(MeldCount + 1)]);
    }

    public Hand UpgradePon(int meldIndex, Tile addedTile)
    {
        RequireEffectiveCount(14);
        CheckIndex(meldIndex, MeldCount);

        Span<Tile> tiles = stackalloc Tile[MaxEffectiveCount];
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyConcealedTo(tiles);
        CopyMeldsTo(melds);

        Meld kakan = Meld.CreateKakan(melds[meldIndex], addedTile);
        int count = ConcealedCount;
        RemoveMatching(tiles, ref count, addedTile);
        melds[meldIndex] = kakan;
        return Create(tiles[..count], melds[..MeldCount]);
    }

    /// <summary>Returns the first matching concealed tile index, or -1 if absent.</summary>
    public int IndexOf(Tile tile)
    {
        // At most 14 elements; early-out on sorted data.
        for (int i = 0; i < ConcealedCount; i++)
        {
            int cmp = this[i].CompareTo(tile);
            if (cmp == 0)
                return i;
            if (cmp > 0)
                break;
        }
        return -1;
    }

    public bool ContainsConcealed(Tile tile) => IndexOf(tile) >= 0;

    /// <summary>Checks for an exact tile match among concealed tiles and declared melds.</summary>
    public bool Contains(Tile tile) => CountOf(tile) > 0;

    public int CountOf(Tile tile, bool ignoreRedDora = false)
    {
        CountFaceAndRed(tile, out int total, out int reds);
        return ignoreRedDora ? total : tile.IsRedDora ? reds : total - reds;
    }

    private void CountFaceAndRed(Tile tile, out int total, out int reds)
    {
        int face = tile.EncodedData >> 1;
        total = 0;
        reds = 0;

        for (int i = 0; i < ConcealedCount; i++)
        {
            Tile current = this[i];
            if ((current.EncodedData >> 1) != face)
                continue;

            total++;
            if (current.IsRedDora)
                reds++;
        }

        for (int i = 0; i < MeldCount; i++)
        {
            Meld meld = GetMeld(i);
            int firstFace = meld.BaseFaceCode;
            MeldType type = meld.Type;
            int redCount = meld.HasRedDora ? 1 : 0;

            if (type == MeldType.Chi)
            {
                if (face < firstFace || face > firstFace + 2)
                    continue;

                total++;
                if ((face & 0xF) == 4)
                    reds += redCount;
            }
            else if (face == firstFace)
            {
                total += type == MeldType.Pon ? 3 : 4;
                reds += redCount;
            }
        }
    }

    private static void RemoveMatching(Span<Tile> tiles, ref int count, Tile tile)
    {
        int index = tiles[..count].IndexOf(tile);
        if (index < 0)
            throw new InvalidOperationException("Required tile is not in the concealed hand.");

        tiles[(index + 1)..count].CopyTo(tiles[index..]);
        count--;
    }

    private static void CheckCapacity(int concealedCount, int meldCount)
    {
        if (meldCount > MaxMeldCount ||
            concealedCount > MaxEffectiveCount - 3 * meldCount)
            throw new ArgumentException("Hand exceeds fourteen effective slots or four melds.");
    }

    private static void CheckIndex(int index, int count)
    {
        if (index < 0 || index >= count)
            throw new ArgumentOutOfRangeException(nameof(index));
    }

    private static void CheckDrawnIndex(int index, int count)
    {
        if (index < -1 || index >= count)
            throw new ArgumentOutOfRangeException(nameof(index));
    }

    private void RequireEffectiveCount(int count)
    {
        if (EffectiveCount != count)
            throw new InvalidOperationException($"Expected {count} effective tiles.");
    }

    private static void ValidateAndCount(
        Tile tile, Span<byte> faceCounts, Span<byte> redCounts)
    {
        if (!Tile.IsTileValid(tile.Type, tile.Value, tile.IsRedDora))
            throw new ArgumentException("Invalid tile.");

        int raw = tile.EncodedData;

        // Ignore the red bit for the four-per-face limit.
        if (++faceCounts[raw >> 1] > 4)
            throw new ArgumentException("More than four copies of one tile face.");

        // Matches the one-red-per-suit policy in the Meld.
        if (tile.IsRedDora && ++redCounts[raw >> 5] > 1)
            throw new ArgumentException("More than one red five in the same suit.");
    }

    public bool Equals(Hand other)
    {
        return _data == other._data;
    }

    public override bool Equals(object? obj)
    {
        return obj is Hand other && Equals(other);
    }

    public override int GetHashCode()
    {
        return _data.GetHashCode();
    }

    public static bool operator ==(Hand left, Hand right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(Hand left, Hand right)
    {
        return !left.Equals(right);
    }
}
