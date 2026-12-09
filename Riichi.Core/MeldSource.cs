namespace Riichi.Core;

/// <summary>Identifies the player who discarded the called tile, relative to the caller.</summary>
public enum MeldSource : byte
{
    /// <summary>The meld has no discard source, or the source is unknown.</summary>
    None = 0,
    /// <summary>The player to the caller's right.</summary>
    Shimocha = 1,
    /// <summary>The player across from the caller.</summary>
    Toimen = 2,
    /// <summary>The player to the caller's left.</summary>
    Kamicha = 3
}