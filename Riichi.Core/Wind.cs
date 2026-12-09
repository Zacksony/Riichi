using System;
using System.Collections.Generic;
using System.Text;

namespace Riichi.Core;

/// <summary>A prevailing wind or a player's seat wind.</summary>
public enum Wind : byte
{
    /// <summary>East.</summary>
    East = 0,
    /// <summary>South.</summary>
    South = 1,
    /// <summary>West.</summary>
    West = 2,
    /// <summary>North.</summary>
    North = 3
}
