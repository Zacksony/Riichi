namespace Riichi.Core;

public enum TileType : byte
{
    Characters = 0b_0000_0000,
    Circles    = 0b_0010_0000,
    Bamboos    = 0b_0100_0000,
    Honor      = 0b_0110_0000,
}

public static class TileTypeExtensions
{
    extension(TileType t)
    {
        public char Id => t switch
        {
            TileType.Characters => 'm',
            TileType.Circles => 'p',
            TileType.Bamboos => 's',
            TileType.Honor => 'z',
            _ => throw new InvalidOperationException($"Unknown tile type: {t}")
        };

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
