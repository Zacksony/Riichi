namespace Riichi.Core;

/// <summary>Identifies the kind of declared meld.</summary>
public enum MeldType : byte
{
    /// <summary>No meld.</summary>
    None = 0,
    /// <summary>A sequence formed with a discard from the player to the left.</summary>
    Chi = 1,
    /// <summary>A triplet formed with another player's discard.</summary>
    Pon = 2,
    /// <summary>An open kan formed with a discard and three concealed tiles of the same face.</summary>
    Daiminkan = 3,
    /// <summary>A concealed kan formed from four concealed tiles of the same face.</summary>
    Ankan = 4,
    /// <summary>An added kan formed by adding a fourth tile of the same face to a pon.</summary>
    Kakan = 5
}