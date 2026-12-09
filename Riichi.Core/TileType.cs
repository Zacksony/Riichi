namespace Riichi.Core;

/// <summary>The four tile types in MPSZ notation.</summary>
public enum TileType : byte
{
    /// <summary>Characters (<c>m</c>).</summary>
    Characters = 0b_0000_0000,
    /// <summary>Circles (<c>p</c>).</summary>
    Circles    = 0b_0010_0000,
    /// <summary>Bamboos (<c>s</c>).</summary>
    Bamboos    = 0b_0100_0000,
    /// <summary>Honors (<c>z</c>).</summary>
    Honor      = 0b_0110_0000,
}

/// <summary>Converts between tile types and MPSZ suit characters.</summary>
public static class TileTypeExtensions
{
    extension(TileType t)
    {
        /// <summary>Gets the lowercase MPSZ character for this tile type.</summary>
        /// <exception cref="InvalidOperationException">The tile type is undefined.</exception>
        public char Id => t switch
        {
            TileType.Characters => 'm',
            TileType.Circles => 'p',
            TileType.Bamboos => 's',
            TileType.Honor => 'z',
            _ => throw new InvalidOperationException($"Unknown tile type: {t}")
        };

        /// <summary>Parses <c>m</c>, <c>p</c>, <c>s</c>, or <c>z</c> as a tile type.</summary>
        /// <returns><see langword="true"/> on success, or <see langword="false"/> with <paramref name="result"/> set to its default value.</returns>
        public static bool TryParse(char c, out TileType result)
        {
            TileType? parsed = c switch
            {
                'm' => TileType.Characters,
                'p' => TileType.Circles,
                's' => TileType.Bamboos,
                'z' => TileType.Honor,
                _ => null
            };

            result = parsed ?? default;
            return parsed.HasValue;
        }
    }
}
