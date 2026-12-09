using Riichi.Binary;
using Riichi.Common;
using System.Buffers.Binary;

namespace Riichi.Core;

/// <summary>Stores the winds, round and turn numbers, honba count, and visible dora indicators.</summary>
public readonly struct GlobalGameState : IEquatable<GlobalGameState>, IUnmanagedFixedBinarySerializable<GlobalGameState>
{
    /// <summary>The maximum number of visible dora indicators.</summary>
    public const int MaxDoraIndicatorCount = 5;

    // 0..39: five indicator bytes in reveal order. 40..42: indicator count.
    // 43..44: round wind. 45..46: seat wind. 47..48: round number minus one.
    // 49..53: turn number. 54..60: honba. 61..62: reserved (zero). 63: valid.
    private readonly ulong _data;

    private const int DoraCountShift = 40;
    private const int RoundWindShift = 43;
    private const int SeatWindShift = 45;
    private const int RoundNumberShift = 47;
    private const int TurnNumberShift = 49;
    private const int HonbaShift = 54;
    private const int TurnNumberMask = 0x1F;
    private const int HonbaMask = 0x7F;
    private const ulong ValidMask = 1UL << 63;

    private GlobalGameState(ulong data) => _data = data;

    /// <summary>Gets the eight-byte size of an encoded game state.</summary>
    public static int BinarySize => 8;

    /// <summary>Gets the number of stored dora indicators.</summary>
    public int DoraIndicatorCount => (int)((_data >> DoraCountShift) & 0b111);

    /// <summary>Gets the prevailing wind of the round.</summary>
    public Wind RoundWind => (Wind)((_data >> RoundWindShift) & 0b11);

    /// <summary>Gets the player's seat wind.</summary>
    public Wind SeatWind => (Wind)((_data >> SeatWindShift) & 0b11);

    /// <summary>Gets the one-based hand number within the prevailing wind (1 through 4).</summary>
    public int RoundNumber => (int)((_data >> RoundNumberShift) & 0b11) + 1;

    /// <summary>Gets the turn number (0 through 31).</summary>
    public int TurnNumber => (int)((_data >> TurnNumberShift) & TurnNumberMask);

    /// <summary>Gets the number of honba counters (0 through 127).</summary>
    public int Honba => (int)((_data >> HonbaShift) & HonbaMask);

    /// <summary>Indicates whether the state was successfully created. The default state is invalid.</summary>
    public bool IsValid => (_data & ValidMask) != 0;

    /// <summary>Creates a game state and stores the dora indicators in the supplied order.</summary>
    /// <param name="doraIndicators">Zero to five indicators in reveal order, with at most four of each face and one red five per suit.</param>
    /// <param name="roundWind">The prevailing wind.</param>
    /// <param name="seatWind">The player's seat wind.</param>
    /// <param name="roundNumber">The hand number within the prevailing wind, from 1 through 4.</param>
    /// <param name="turnNumber">The turn number, from 0 through 31.</param>
    /// <param name="honba">The number of honba counters, from 0 through 127.</param>
    /// <exception cref="ArgumentOutOfRangeException">A wind, number, or indicator count is out of range.</exception>
    /// <exception cref="ArgumentException">An indicator is invalid, or the indicators exceed the tile supply.</exception>
    public static GlobalGameState Create(ReadOnlySpan<Tile> doraIndicators, Wind roundWind, Wind seatWind,
        int roundNumber, int turnNumber, int honba = 0)
    {
        return CreateInternal(doraIndicators, roundWind, seatWind, roundNumber, turnNumber, honba).ThrowIfFailed().Result;
    }

    /// <summary>Tries to create a game state using the same bounds as <see cref="Create"/>.</summary>
    /// <returns><see langword="true"/> on success, or <see langword="false"/> with <paramref name="result"/> set to the default invalid state.</returns>
    public static bool TryCreate(
        ReadOnlySpan<Tile> doraIndicators, Wind roundWind, Wind seatWind,
        int roundNumber, int turnNumber, int honba, out GlobalGameState result)
    {
        Optional<GlobalGameState> state = CreateInternal(doraIndicators, roundWind, seatWind, roundNumber, turnNumber, honba);
        result = state.Result;
        return state.Succeed;
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{GlobalGameState}.Serialize"/>
    public static void Serialize(in GlobalGameState value, Span<byte> destination)
    {
        if (!BinaryPrimitives.TryWriteUInt64LittleEndian(destination, value._data))
            throw new ArgumentException($"Destination too small ({destination.Length} < {BinarySize}).", nameof(destination));
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{GlobalGameState}.Deserialize"/>
    /// <remarks>Eight zero bytes represent the default, invalid game state.</remarks>
    public static GlobalGameState Deserialize(ReadOnlySpan<byte> source)
    {
        if (!BinaryPrimitives.TryReadUInt64LittleEndian(source, out ulong data))
            throw new ArgumentException($"Source too small ({source.Length} < {BinarySize}).", nameof(source));
        if (data == 0)
            return default;

        var state = new GlobalGameState(data);
        int count = state.DoraIndicatorCount;
        if (!state.IsValid || count > MaxDoraIndicatorCount)
            throw new FormatException("Invalid game state marker or dora indicator count.");

        Span<Tile> indicators = stackalloc Tile[count];
        for (int i = 0; i < count; i++)
            indicators[i] = state.GetDoraIndicator(i);

        Optional<GlobalGameState> canonical = CreateInternal(indicators, state.RoundWind, state.SeatWind,
            state.RoundNumber, state.TurnNumber, state.Honba);
        if (!canonical.Succeed || canonical.Result != state)
            throw new FormatException("Invalid indicators, unused slots, or reserved bits in the game state.", canonical.Exception);

        return state;
    }

    /// <summary>Returns the dora indicator at the zero-based index in reveal order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the stored indicators.</exception>
    public Tile GetDoraIndicator(int index)
    {
        if (index < 0 || index >= DoraIndicatorCount)
            throw new ArgumentOutOfRangeException(nameof(index));

        byte data = (byte)((_data >> (index * 8)) & 0xFF);

        return Tile.FromEncodedData(data);
    }

    /// <summary>Tests whether all fields and the ordered dora indicators match.</summary>
    public bool Equals(GlobalGameState other)
    {
        return _data == other._data;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is GlobalGameState globalGameState && _data == globalGameState._data;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return _data.GetHashCode();
    }

    private static Optional<GlobalGameState> CreateInternal(
        ReadOnlySpan<Tile> doraIndicators, Wind roundWind,
        Wind seatWind, int roundNumber, int turnNumber, int honba)
    {
        if (doraIndicators.Length > MaxDoraIndicatorCount)
            return Optional<GlobalGameState>.Failed(new ArgumentOutOfRangeException(nameof(doraIndicators)));
        if (roundWind > Wind.North)
            return Optional<GlobalGameState>.Failed(new ArgumentOutOfRangeException(nameof(roundWind)));
        if (seatWind > Wind.North)
            return Optional<GlobalGameState>.Failed(new ArgumentOutOfRangeException(nameof(seatWind)));
        if (roundNumber is < 1 or > 4)
            return Optional<GlobalGameState>.Failed(new ArgumentOutOfRangeException(nameof(roundNumber)));
        if (turnNumber is < 0 or > TurnNumberMask)
            return Optional<GlobalGameState>.Failed(new ArgumentOutOfRangeException(nameof(turnNumber)));
        if (honba is < 0 or > HonbaMask)
            return Optional<GlobalGameState>.Failed(new ArgumentOutOfRangeException(nameof(honba)));

        ulong data = ValidMask
            | ((ulong)doraIndicators.Length << DoraCountShift)
            | ((ulong)roundWind << RoundWindShift)
            | ((ulong)seatWind << SeatWindShift)
            | ((ulong)(roundNumber - 1) << RoundNumberShift)
            | ((ulong)turnNumber << TurnNumberShift)
            | ((ulong)honba << HonbaShift);

        Span<byte> faceCounts = stackalloc byte[Tile.FaceCodeCount];
        Span<byte> redCounts = stackalloc byte[Tile.SuitCount];
        faceCounts.Clear();
        redCounts.Clear();
        for (int i = 0; i < doraIndicators.Length; i++)
        {
            Tile tile = doraIndicators[i];
            if (tile.ValidateAndCount(faceCounts, redCounts, nameof(doraIndicators)) is { } error)
                return Optional<GlobalGameState>.Failed(error);
            data |= (ulong)tile.EncodedData << (i * 8);
        }

        return Optional<GlobalGameState>.Successful(new GlobalGameState(data));
    }

    /// <inheritdoc cref="Equals(GlobalGameState)"/>
    public static bool operator ==(GlobalGameState left, GlobalGameState right)
    {
        return left._data == right._data;
    }

    /// <summary>Tests whether any field or ordered dora indicator differs between two states.</summary>
    public static bool operator !=(GlobalGameState left, GlobalGameState right)
    {
        return left._data != right._data;
    }
}
