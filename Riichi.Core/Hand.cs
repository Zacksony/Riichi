using Riichi.Binary;
using Riichi.Common;
using System.Buffers.Binary;

namespace Riichi.Core;

/// <summary>An immutable hand containing concealed tiles, declared melds, and an optional drawn-tile marker.</summary>
/// <remarks>Drawing, discarding, and declaring melds return a new hand. The caller enforces round-specific rules.</remarks>
public readonly partial struct Hand : IEquatable<Hand>, ISpanParsable<Hand>, IUnmanagedFixedBinarySerializable<Hand>
{
    /// <summary>The maximum effective tile count for a hand.</summary>
    public const int MaxEffectiveCount = 14;

    /// <summary>The maximum number of declared melds, including concealed kans.</summary>
    public const int MaxMeldCount = 4;

    private const string CapacityError = "Hand exceeds fourteen effective slots or four melds.";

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

    /// <summary>Gets the 16-byte size of an encoded hand.</summary>
    public static int BinarySize => 16;

    /// <summary>Gets a hand with no concealed tiles or declared melds.</summary>
    public static Hand Empty => default;

    /// <summary>Gets the number of concealed tiles, including any marked drawn tile.</summary>
    public int ConcealedCount => (int)((_data >> CountShift) & (UInt128)0xF);

    /// <summary>Gets the number of declared melds, including concealed kans.</summary>
    public int MeldCount => (int)((_data >> MeldCountShift) & (UInt128)0x7);

    /// <summary>Gets the zero-based index of the first tile matching the draw among the sorted concealed tiles, or <c>-1</c> if none is marked.</summary>
    public int DrawnTileIndex => (int)((_data >> DrawnShift) & (UInt128)0xF) - 1;

    // A declared kan occupies three effective slots, but contains four tiles.
    /// <summary>Gets the concealed tile count plus three for each declared meld, including each kan.</summary>
    public int EffectiveCount => ConcealedCount + 3 * MeldCount;

    /// <summary>Gets the total number of physical tiles, counting each kan as four.</summary>
    public int PhysicalCount => EffectiveCount + KanCount;

    /// <summary>Indicates whether a drawn tile is marked.</summary>
    public bool HasDrawnTile => DrawnTileIndex >= 0;

    /// <summary>Gets the marked drawn tile, or <see langword="null"/> if none is marked.</summary>
    public Tile? DrawnTile => HasDrawnTile ? this[DrawnTileIndex] : null;

    /// <summary>Indicates whether the hand has neither concealed tiles nor declared melds.</summary>
    public bool IsEmpty => EffectiveCount == 0;

    /// <summary>Indicates whether the hand has exactly 14 effective tiles.</summary>
    public bool IsCompleteSize => EffectiveCount == 14; // Does not imply agari.

    /// <summary>Gets the total number of open, concealed, and added kans.</summary>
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

    /// <summary>Indicates whether the hand is closed (no declared melds or only concealed kans).</summary>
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

    /// <summary>Gets the concealed tile at the given zero-based index in sorted order.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the concealed tile range.</exception>
    public Tile this[int index]
    {
        get
        {
            CheckIndex(index, ConcealedCount);
            return Tile.FromEncodedData((byte)((_data >> (index * 8)) & (UInt128)0xFF));
        }
    }

    /// <summary>Validates and sorts the concealed tiles and melds to create a hand. A hand may contain up to four tiles of each face and one red five per numbered suit.</summary>
    /// <param name="concealed">The concealed tiles, including the tile to mark as drawn, if any.</param>
    /// <param name="melds">The declared melds. The span may be empty.</param>
    /// <param name="drawnTileIndex">The zero-based index of the drawn tile in the input <paramref name="concealed"/> span, or <c>-1</c> to leave the draw unmarked.</param>
    /// <exception cref="ArgumentException">A tile or meld is invalid, or the hand exceeds its size, tile copy, or red-five limits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The index is below <c>-1</c> or at least the length of the concealed tile input.</exception>
    public static Hand Create(
        ReadOnlySpan<Tile> concealed,
        ReadOnlySpan<Meld> melds = default,
        int drawnTileIndex = -1)
    {
        CheckCapacity(concealed.Length, melds.Length);
        CheckDrawnIndex(drawnTileIndex, concealed.Length);

        Span<Tile> sortedTiles = stackalloc Tile[concealed.Length];
        Span<Meld> sortedMelds = stackalloc Meld[melds.Length];
        concealed.CopyTo(sortedTiles);
        melds.CopyTo(sortedMelds);
        return CreateFromBuffers(sortedTiles, sortedMelds, drawnTileIndex).ThrowIfFailed().Result;
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{Hand}.Serialize"/>
    public static void Serialize(in Hand value, Span<byte> destination)
    {
        if (!BinaryPrimitives.TryWriteUInt128LittleEndian(destination, value._data))
            throw new ArgumentException($"Destination too small ({destination.Length} < {BinarySize}).", nameof(destination));
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{Hand}.Deserialize"/>
    /// <remarks>Tiles and melds must be in their canonical order. Unused bits must be zero.</remarks>
    public static Hand Deserialize(ReadOnlySpan<byte> source)
    {
        if (!BinaryPrimitives.TryReadUInt128LittleEndian(source, out UInt128 data))
            throw new ArgumentException($"Source too small ({source.Length} < {BinarySize}).", nameof(source));

        var hand = new Hand(data);
        int concealedCount = hand.ConcealedCount;
        int meldCount = hand.MeldCount;
        int drawn = hand.DrawnTileIndex;
        if (!FitsCapacity(concealedCount, meldCount) || drawn >= concealedCount)
            throw new FormatException("Invalid hand size or drawn tile index.");

        Span<Tile> tiles = stackalloc Tile[concealedCount];
        Span<Meld> melds = stackalloc Meld[meldCount];
        hand.CopyConcealedTo(tiles);
        hand.CopyMeldsTo(melds);
        foreach (Meld meld in melds)
        {
            if (!meld.IsCanonicalGroup())
                throw new FormatException("Invalid declared meld in the encoded hand.");
        }

        // Repacking also checks sort order, the first matching draw, and zero padding.
        Optional<Hand> canonical = CreateFromBuffers(tiles, melds, drawn);
        if (!canonical.Succeed || canonical.Result != hand)
            throw new FormatException("Invalid or noncanonical hand encoding.", canonical.Exception);

        return hand;
    }

    /// <summary>Returns the declared meld at the given zero-based index in sorted order.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the declared meld range.</exception>
    public Meld GetMeld(int index)
    {
        CheckIndex(index, MeldCount);
        return Meld.FromEncodedData(GetMeldCode(index));
    }

    /// <summary>Copies all concealed tiles, including any marked drawn tile, to the start of the destination in sorted order.</summary>
    /// <exception cref="ArgumentException">The destination has fewer than <see cref="ConcealedCount"/> elements.</exception>
    public void CopyConcealedTo(Span<Tile> destination)
    {
        if (destination.Length < ConcealedCount)
            throw new ArgumentException("Destination is too small.", nameof(destination));

        for (int i = 0; i < ConcealedCount; i++)
            destination[i] = this[i];
    }

    /// <summary>Copies the sorted melds to the start of the destination.</summary>
    /// <exception cref="ArgumentException">The destination has fewer than <see cref="MeldCount"/> elements.</exception>
    public void CopyMeldsTo(Span<Meld> destination)
    {
        if (destination.Length < MeldCount)
            throw new ArgumentException("Destination is too small.", nameof(destination));

        for (int i = 0; i < MeldCount; i++)
            destination[i] = GetMeld(i);
    }

    /// <summary>Marks the specified concealed tile as drawn, using the first equal tile in sorted order. Pass <c>-1</c> to clear the marker.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is below <c>-1</c> or at least the concealed tile count.</exception>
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

    /// <summary>Inserts a tile among the sorted concealed tiles and preserves any existing drawn-tile marker.</summary>
    /// <exception cref="ArgumentException">The tile is invalid or adding it would exceed a hand size or tile availability limit.</exception>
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

    /// <summary>Removes the concealed tile at the given index. Removing the marked tile also clears the draw marker.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the concealed tile range.</exception>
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

    /// <summary>Replaces a concealed tile and restores sort order. If the original tile was marked as drawn, the replacement receives the marker.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the concealed tile range.</exception>
    /// <exception cref="ArgumentException">The replacement tile is invalid or would exceed a tile availability limit.</exception>
    public Hand ReplaceAt(int index, Tile tile)
    {
        CheckIndex(index, ConcealedCount);

        if (this[index] == tile)
            return this;

        bool replacesDrawn = index == DrawnTileIndex;
        Hand next = RemoveAt(index).Add(tile);
        return replacesDrawn ? next.WithDrawnTileIndex(next.IndexOf(tile)) : next;
    }

    /// <summary>Replaces all declared melds and validates the new melds together with the concealed tiles.</summary>
    /// <exception cref="ArgumentException">A meld is invalid or the resulting hand exceeds a size or tile availability limit.</exception>
    public Hand WithMelds(ReadOnlySpan<Meld> melds)
    {
        Span<Tile> tiles = stackalloc Tile[MaxEffectiveCount];
        CopyConcealedTo(tiles);
        return Create(tiles[..ConcealedCount], melds, DrawnTileIndex);
    }

    /// <summary>Adds a meld to the declared melds. To take tiles from the hand for a call or an added kan, use <see cref="ApplyMeld"/> or <see cref="UpgradePon"/>.</summary>
    /// <exception cref="ArgumentException">The meld is invalid or adding it would exceed a size or tile availability limit.</exception>
    public Hand AddMeld(Meld meld)
    {
        CheckCapacity(ConcealedCount, MeldCount + 1);
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyMeldsTo(melds);
        melds[MeldCount] = meld;
        return WithMelds(melds[..(MeldCount + 1)]);
    }

    /// <summary>Removes the declared meld at the given index.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the declared meld range.</exception>
    public Hand RemoveMeldAt(int index)
    {
        CheckIndex(index, MeldCount);
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyMeldsTo(melds);
        melds[(index + 1)..MeldCount].CopyTo(melds[index..]);
        return WithMelds(melds[..(MeldCount - 1)]);
    }

    /// <summary>Replaces the declared meld at the given index and restores meld sort order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the declared meld range.</exception>
    /// <exception cref="ArgumentException">The replacement meld is invalid or would exceed a tile availability limit.</exception>
    public Hand ReplaceMeldAt(int index, Meld meld)
    {
        CheckIndex(index, MeldCount);
        Span<Meld> melds = stackalloc Meld[MaxMeldCount];
        CopyMeldsTo(melds);
        melds[index] = meld;
        return WithMelds(melds[..MeldCount]);
    }

    /// <summary>Draws a tile and marks it as the current draw.</summary>
    /// <exception cref="InvalidOperationException">The hand has an effective tile count other than 13 or already has a marked drawn tile.</exception>
    /// <exception cref="ArgumentException">The drawn tile is invalid or would exceed a tile availability limit.</exception>
    public Hand Draw(Tile tile)
    {
        RequireEffectiveCount(13);
        if (HasDrawnTile)
            throw new InvalidOperationException("A drawn tile is already marked.");

        Hand next = Add(tile);
        return next.WithDrawnTileIndex(next.IndexOf(tile));
    }

    /// <summary>Discards the concealed tile at the given index from a hand of 14 effective tiles and clears the draw marker.</summary>
    /// <exception cref="InvalidOperationException">The hand has an effective tile count other than 14.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the concealed tile range.</exception>
    public Hand DiscardAt(int index)
    {
        RequireEffectiveCount(14);
        return RemoveAt(index).WithDrawnTileIndex(-1);
    }

    /// <summary>Applies a chi, pon, open kan, or concealed kan, removing the caller's contribution from the concealed tiles and clearing the draw marker.</summary>
    /// <remarks>An open call requires 13 effective tiles, no draw marker, and a known called tile. A concealed kan requires 14 effective tiles. Use <see cref="UpgradePon"/> for an added kan.</remarks>
    /// <exception cref="ArgumentException">The meld is invalid, is an added kan, lacks the called tile for an open call, or would exceed a tile availability limit.</exception>
    /// <exception cref="InvalidOperationException">The tile count or draw marker prevents the action, four melds are already declared, or the hand lacks a required concealed tile.</exception>
    public Hand ApplyMeld(Meld meld)
    {
        if (!meld.IsValid)
            throw new ArgumentException("Invalid meld.", nameof(meld));
        if (meld.Type is MeldType.Kakan)
            throw new ArgumentException("Use UpgradePon for an added kan.", nameof(meld));
        if (meld.IsOpen && !meld.HasCalledTile)
            throw new ArgumentException("Applying an open meld requires its called tile.", nameof(meld));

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

    /// <summary>Upgrades the specified pon to an added kan using a concealed tile and clears the draw marker.</summary>
    /// <exception cref="InvalidOperationException">The effective tile count differs from 14 or the required tile is missing from the concealed tiles.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="meldIndex"/> is outside the declared meld range.</exception>
    /// <exception cref="ArgumentException">The specified meld and added tile cannot form an added kan.</exception>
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

    /// <summary>Returns the first zero-based index of an exact concealed tile match, distinguishing red fives, or <c>-1</c> if absent.</summary>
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

    /// <summary>Tests whether any concealed tile exactly matches the given tile.</summary>
    public bool ContainsConcealed(Tile tile) => IndexOf(tile) >= 0;

    /// <summary>Tests whether any concealed tile or tile in a declared meld exactly matches the given tile.</summary>
    public bool Contains(Tile tile) => CountOf(tile) > 0;

    /// <summary>Counts matching concealed and meld tiles. If <paramref name="ignoreRedDora"/> is <see langword="true"/>, regular and red fives of the same suit count together.</summary>
    public int CountOf(Tile tile, bool ignoreRedDora = false)
    {
        CountFaceAndRed(tile, out int total, out int reds);
        return ignoreRedDora ? total : tile.IsRedDora ? reds : total - reds;
    }

    /// <summary>Tests whether two hands have identical concealed tiles, declared melds, and drawn-tile markers.</summary>
    public bool Equals(Hand other)
    {
        return _data == other._data;
    }

    /// <summary>Tests whether <paramref name="obj"/> is a <see cref="Hand"/> equal to this hand.</summary>
    public override bool Equals(object? obj)
    {
        return obj is Hand other && Equals(other);
    }

    /// <summary>Returns a hash code for the concealed tiles, declared melds, and drawn-tile marker.</summary>
    public override int GetHashCode()
    {
        return _data.GetHashCode();
    }

    private static void RemoveMatching(Span<Tile> tiles, ref int count, Tile tile)
    {
        int index = tiles[..count].IndexOf(tile);
        if (index < 0)
            throw new InvalidOperationException("Required tile is not in the concealed hand.");

        tiles[(index + 1)..count].CopyTo(tiles[index..]);
        count--;
    }

    private static bool FitsCapacity(int concealedCount, int meldCount) =>
        meldCount <= MaxMeldCount && concealedCount <= MaxEffectiveCount - 3 * meldCount;

    private static void CheckCapacity(int concealedCount, int meldCount)
    {
        if (!FitsCapacity(concealedCount, meldCount))
            throw new ArgumentException(CapacityError);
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

    private static Optional<Hand> CreateFromBuffers(Span<Tile> concealed, Span<Meld> melds, int drawnTileIndex)
    {
        Tile? drawn = drawnTileIndex < 0 ? null : concealed[drawnTileIndex];
        concealed.Sort();

        Span<byte> faceCounts = stackalloc byte[Tile.FaceCodeCount];
        Span<byte> redCounts = stackalloc byte[Tile.SuitCount];
        faceCounts.Clear();
        redCounts.Clear();

        foreach (Tile tile in concealed)
        {
            if (tile.ValidateAndCount(faceCounts, redCounts) is { } error)
                return Optional<Hand>.Failed(error);
        }

        foreach (Meld meld in melds)
        {
            if (!meld.IsValid)
                return Optional<Hand>.Failed(new ArgumentException("Invalid meld.", nameof(melds)));
            for (int j = 0; j < meld.TileCount; j++)
            {
                if (meld[j].ValidateAndCount(faceCounts, redCounts) is { } error)
                    return Optional<Hand>.Failed(error);
            }
        }
        melds.Sort();

        UInt128 data = (UInt128)0;
        for (int i = 0; i < concealed.Length; i++)
            data |= (UInt128)concealed[i].EncodedData << (i * 8);

        for (int i = 0; i < melds.Length; i++)
            data |= (UInt128)melds[i].EncodedData << (PayloadBits - (i + 1) * MeldBits);

        // Identical Tile values have no individual physical identity.
        // Use the first equal tile as the canonical drawn-tile index.
        int drawnCode = drawn.HasValue ? concealed.IndexOf(drawn.Value) + 1 : 0;

        data |= (UInt128)concealed.Length << CountShift;
        data |= (UInt128)melds.Length << MeldCountShift;
        data |= (UInt128)drawnCode << DrawnShift;

        return Optional<Hand>.Successful(new Hand(data));
    }

    private static UInt128 LowMask(int bits) => ((UInt128)1 << bits) - (UInt128)1;

    private ushort GetMeldCode(int index) =>
        (ushort)((_data >> (PayloadBits - (index + 1) * MeldBits)) & (UInt128)0xFFFF);

    private MeldType GetMeldType(int index) =>
        Meld.FromEncodedData(GetMeldCode(index)).Type;

    private void RequireEffectiveCount(int count)
    {
        if (EffectiveCount != count)
            throw new InvalidOperationException($"Expected {count} effective tiles.");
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

    /// <inheritdoc cref="Equals(Hand)"/>
    public static bool operator ==(Hand left, Hand right)
    {
        return left.Equals(right);
    }

    /// <summary>Tests whether two hands differ in their concealed tiles, declared melds, or drawn-tile markers.</summary>
    public static bool operator !=(Hand left, Hand right)
    {
        return !left.Equals(right);
    }
}
