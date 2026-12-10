namespace Riichi.DiscardProblem;

/// <summary>Grades a discard from D (lowest) to S (highest).</summary>
public enum DiscardRank : byte
{
    /// <summary>The lowest discard rank.</summary>
    D = 0,

    /// <summary>The rank immediately above D.</summary>
    C = 1,

    /// <summary>The rank immediately above C.</summary>
    B = 2,

    /// <summary>The rank immediately above B.</summary>
    A = 3,

    /// <summary>The highest discard rank.</summary>
    S = 4
}
