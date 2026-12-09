using Riichi.Binary;
using Riichi.Core;

namespace Riichi.DiscardProblem;

/// <summary>Pairs a hand with the game state for a discard decision.</summary>
/// <param name="globalGameState">The round information and visible dora indicators.</param>
/// <param name="hand">The player's concealed tiles and declared melds before the discard.</param>
public readonly struct HandDiscardProblem(GlobalGameState globalGameState, Hand hand)
    : IEquatable<HandDiscardProblem>, IUnmanagedFixedBinarySerializable<HandDiscardProblem>
{
    private readonly GlobalGameState _globalGameState = globalGameState;

    private readonly Hand _hand = hand;

    /// <summary>Gets the combined size of the encoded game state and hand, in bytes.</summary>
    public static int BinarySize => GlobalGameState.BinarySize + Hand.BinarySize;

    /// <summary>Gets the round information and visible dora indicators.</summary>
    public GlobalGameState GlobalGameState => _globalGameState;

    /// <summary>Gets the hand from which the player is to discard.</summary>
    public Hand Hand => _hand;

    /// <summary>Indicates whether the game state is valid, the hand has 14 effective tiles, and the hand and indicators fit the tile supply.</summary>
    /// <remarks>A draw marker is optional. Regular and red fives share the four-copy limit. Each suit allows at most one red five.</remarks>
    public bool IsValid
    {
        get
        {
            if (!_globalGameState.IsValid || !_hand.IsCompleteSize)
                return false;

            int doraIndicatorCount = _globalGameState.DoraIndicatorCount;
            for (int i = 0; i < doraIndicatorCount; i++)
            {
                Tile indicator = _globalGameState.GetDoraIndicator(i);
                if (indicator.IsRedDora && _hand.Contains(indicator))
                    return false;

                int copies = _hand.CountOf(indicator, ignoreRedDora: true) + 1;
                for (int j = 0; j < i; j++)
                {
                    Tile previous = _globalGameState.GetDoraIndicator(j);
                    if (previous.Type == indicator.Type && previous.Value == indicator.Value)
                        copies++;
                }
                if (copies > 4)
                    return false;
            }
            return true;
        }
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{HandDiscardProblem}.Serialize"/>
    /// <remarks>The eight-byte game state precedes the 16-byte hand.</remarks>
    public static void Serialize(in HandDiscardProblem value, Span<byte> destination)
    {
        if (destination.Length < BinarySize)
        {
            throw new ArgumentException($"Destination too small ({destination.Length} < {BinarySize}).", nameof(destination));
        }

        // Writing the state can overwrite the source hand when the buffers overlap.
        Hand hand = value._hand;
        GlobalGameState.Serialize(in value._globalGameState, destination);
        Hand.Serialize(in hand, destination[GlobalGameState.BinarySize..]);
    }

    /// <inheritdoc cref="IUnmanagedFixedBinarySerializable{HandDiscardProblem}.Deserialize"/>
    /// <remarks>Both components are validated. <see cref="IsValid"/> indicates whether the pair permits a discard.</remarks>
    public static HandDiscardProblem Deserialize(ReadOnlySpan<byte> source)
    {
        if (source.Length < BinarySize)
        {
            throw new ArgumentException($"Source too small ({source.Length} < {BinarySize}).", nameof(source));
        }

        GlobalGameState globalGameState = GlobalGameState.Deserialize(source);
        Hand hand = Hand.Deserialize(source[GlobalGameState.BinarySize..]);

        return new(globalGameState, hand);
    }

    /// <summary>Tests whether the hand and game state match those of another discard problem.</summary>
    public bool Equals(HandDiscardProblem other)
    {
        return (_hand == other._hand)
            && (_globalGameState == other._globalGameState);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is HandDiscardProblem problem
            && (_hand == problem._hand)
            && (_globalGameState == problem._globalGameState);
    }

    /// <summary>Returns a hash code for the hand and game state.</summary>
    public override int GetHashCode()
    {
        return HashCode.Combine(_globalGameState, _hand);
    }

    /// <summary>Tests whether two discard problems have equal hands and game states.</summary>
    public static bool operator ==(HandDiscardProblem left, HandDiscardProblem right)
    {
        return (left._hand == right._hand)
            && (left._globalGameState == right._globalGameState);
    }

    /// <summary>Tests whether two discard problems differ in hand or game state.</summary>
    public static bool operator !=(HandDiscardProblem left, HandDiscardProblem right)
    {
        return (left._hand != right._hand)
            || (left._globalGameState != right._globalGameState);
    }
}
