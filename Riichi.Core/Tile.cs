using Riichi.Common;
using System.Diagnostics.CodeAnalysis;

namespace Riichi.Core;

public readonly struct Tile : IEquatable<Tile>, IComparable<Tile>, ISpanParsable<Tile>
{
    private const byte TileTypeMask = 0b_1110_0000;
    private const byte ValueMask = 0b_0001_1110;
    private const int ValueShift = 1;
    private const byte IsRedDoraMask = 0b_0000_0001;

    // 0b 000   0000            0
    //    type  value(0-based)  isRedDora
    //
    // type 0: Characters
    // type 1: Circles
    // type 2: Bamboos
    // type 3: Honor
    // value 0-8: 1-based value 1-9
    private readonly byte _data;

    private Tile(byte data) => _data = data;

    internal byte EncodedData => _data;

    public TileType Type => (TileType)(_data & TileTypeMask);

    public int Value => ((_data & ValueMask) >> ValueShift) + 1;

    public bool IsRedDora => (_data & IsRedDoraMask) == 1;

    public char TypeId => Type.Id;

    public char ValueId => (char)(IsRedDora ? '0' : ('0' + Value));

    public bool Equals(Tile other)
    {
        return _data == other._data;
    }

    public int CompareTo(Tile other)
    {
        return _data - other._data;
    }

    public override bool Equals(object? obj)
    {
        return obj is Tile tile && _data == tile._data;
    }

    public override int GetHashCode()
    {
        return _data;
    }

    public override string ToString()
    {
        return new string([ValueId, TypeId]);
    }

    public static bool IsTileValid(TileType tileType, int value, bool isRedDora)
    {
        return tileType switch
        {
            TileType.Honor =>
                value is >= 1 and <= 7 && !isRedDora,

            TileType.Characters or
            TileType.Circles or
            TileType.Bamboos =>
                value is >= 1 and <= 9 && (!isRedDora || value == 5),

            _ => false
        };
    }

    public static Tile Create(TileType tileType, int value, bool isRedDora)
    {
        return CreateInternal(tileType, value, isRedDora).ThrowIfFailed().Result;
    }

    public static bool TryCreate(TileType tileType, int value, bool isRedDora, out Tile result)
    {
        Optional<Tile> createResult = CreateInternal(tileType, value, isRedDora);
        result = createResult.Succeed ? createResult.Result : default;
        return createResult.Succeed;
    }

    public static Tile Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return ParseInternal(s).ThrowIfFailed().Result;
    }

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Tile result)
    {
        Optional<Tile> parseResult = ParseInternal(s);
        result = parseResult.Succeed ? parseResult.Result : default;
        return parseResult.Succeed;
    }

    public static Tile Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return ParseInternal(s).ThrowIfFailed().Result;
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, [MaybeNullWhen(false)] out Tile result)
    {
        Optional<Tile> parseResult = ParseInternal(s);
        result = parseResult.Succeed ? parseResult.Result : default;
        return parseResult.Succeed;
    }

    internal static Tile FromEncodedData(byte data)
    {
        return new Tile(data);
    }

    private static Optional<Tile> CreateInternal(TileType tileType, int value, bool isRedDora)
    {
        if (!IsTileValid(tileType, value, isRedDora))
        {
            return Optional<Tile>.Failed(new InvalidOperationException($"Invalid tile. Type: {tileType}, Value: {value}, IsRedDora: {isRedDora}"));
        }

        return Optional<Tile>.Successful(CreateWithoutCheckInternal(tileType, value, isRedDora));
    }

    private static Optional<Tile> ParseInternal(ReadOnlySpan<char> s)
    {
        if (s.Length != 2)
        {
            return Optional<Tile>.Failed(new FormatException("String length must equals to 2."));
        }

        char valueId = s[0];
        char typeId = s[1];

        if (valueId is < '0' or > '9')
        {
            return Optional<Tile>.Failed(new FormatException($"Invalid tile value id '{valueId}'."));
        }

        if (!TileType.TryParse(typeId, out TileType tileType))
        {
            return Optional<Tile>.Failed(new FormatException($"Invalid tile type id '{typeId}'."));
        }
        bool isRedDora = valueId == '0';
        int value = isRedDora ? 5 : valueId - '0';

        if (!IsTileValid(tileType, value, isRedDora))
        {
            return Optional<Tile>.Failed(new FormatException($"Invalid tile. Type: {tileType}, Value: {value}, IsRedDora: {isRedDora}"));
        }

        return Optional<Tile>.Successful(CreateWithoutCheckInternal(tileType, value, isRedDora));
    }

    private static Tile CreateWithoutCheckInternal(TileType tileType, int value, bool isRedDora)
    {
        return new Tile((byte)((int)tileType | ((value - 1) << ValueShift) | (isRedDora ? 1 : 0)));
    }

    public static bool operator ==(Tile left, Tile right)
    {
        return left._data == right._data;
    }

    public static bool operator !=(Tile left, Tile right)
    {
        return left._data != right._data;
    }

    public static bool operator <(Tile left, Tile right)
    {
        return left._data < right._data;
    }

    public static bool operator <=(Tile left, Tile right)
    {
        return left._data <= right._data;
    }

    public static bool operator >(Tile left, Tile right)
    {
        return left._data > right._data;
    }

    public static bool operator >=(Tile left, Tile right)
    {
        return left._data >= right._data;
    }
}
