using System.Runtime.InteropServices;
using NUnit.Framework;
using Riichi.Binary;
using Riichi.Core;
using Riichi.DiscardProblem;

namespace Riichi.Tests;

[TestFixture]
internal sealed class BinarySerializationTests
{
    [Test]
    public void RecordsUseFixedLittleEndianBytesAndRespectSpanBoundaries()
    {
        var hand = Hand.Parse("1z[555p];0m");
        var state = GlobalGameState.Create([Tile.Parse("0s", null)], Wind.South, Wind.West, 2, 3, 1);
        const string handHex = "09600000000000000000000094009200";
        const string stateHex = "4900000000C94680";

        CheckRecord(Tile.Parse("0p", null), "29");
        CheckRecord(Meld.Parse("[555p]"), "9400");
        CheckRecord(CalledKakan(), "54BD");
        CheckRecord(hand, handHex);
        CheckRecord(state, stateHex);
        CheckRecord(new HandDiscardProblem(state, hand), stateHex + handHex);
    }

    [Test]
    public void DefaultValuesRoundTrip()
    {
        CheckRecord(default(Tile), "00");
        CheckRecord(default(Meld), "0000");
        CheckRecord(Hand.Empty, new string('0', 32));
        CheckRecord(default(GlobalGameState), new string('0', 16));
        CheckRecord(default(HandDiscardProblem), new string('0', 48));
    }

    [TestCase("123456789m1234p;5p")]
    [TestCase("550m;5m")]
    [TestCase("1z[1111m][2222p-][3333s=][4444z];2z")]
    public void HandsAtTileAndMeldLimitsRoundTrip(string notation)
    {
        var hand = Hand.Parse(notation);
        Assert.That(Hand.Deserialize(Encode(hand)), Is.EqualTo(hand));
    }

    [Test]
    public void GameStatesWithZeroOrFiveIndicatorsRoundTrip()
    {
        var empty = GlobalGameState.Create([], Wind.East, Wind.East, 1, 0);
        CheckRecord(empty, "0000000000000080");

        Tile normal = Tile.Parse("5m", null);
        Tile red = Tile.Parse("0m", null);
        var state = GlobalGameState.Create([normal, red, normal, Tile.Parse("7z", null), normal],
            Wind.North, Wind.North, 4, 31, 127);
        Assert.That(GlobalGameState.Deserialize(Encode(state)), Is.EqualTo(state));
    }

    [Test]
    public void TileDecoderAcceptsExactlyThe37ConstructibleTiles()
    {
        byte[] bytes = new byte[1];
        int accepted = 0;
        for (int code = 0; code <= byte.MaxValue; code++)
        {
            bytes[0] = (byte)code;
            if (Tile.TryCreate((TileType)(code & 0xE0), 1 + ((code >> 1) & 15), (code & 1) != 0, out Tile tile))
            {
                Assert.That(Tile.Deserialize(bytes), Is.EqualTo(tile));
                accepted++;
            }
            else
            {
                Assert.Throws<FormatException>(() => Tile.Deserialize(bytes));
            }
        }
        Assert.That(accepted, Is.EqualTo(37));
    }

    [TestCase("123456789m1234p;5p", 14, 0x8E)] // Draw index 14 in a 14-tile hand.
    [TestCase("11m;1m", 15, 0x01)]              // A later copy of an equal drawn tile.
    [TestCase("", 14, 0x0F)]                     // Fifteen concealed tiles.
    [TestCase("", 14, 0x50)]                     // Five declared melds.
    [TestCase("[111m]", 14, 0x1C)]               // Fifteen effective tiles.
    [TestCase("12m", 0, 0x04)]                   // Unsorted concealed tiles.
    [TestCase("[123m][456m]", 12, 0x46)]         // Unsorted melds.
    [TestCase("1m", 0, 0x01)]                    // Red one.
    [TestCase("50m", 0, 0x09)]                   // Two red fives in a suit.
    [TestCase("1m[2222m]", 0, 0x02)]             // Fifth copy of a tile in a kan.
    [TestCase("[123m]", 12, 0x70)]               // Honor chi.
    [TestCase("[123m]", 12, 0x00)]               // Default meld in an occupied slot.
    [TestCase("", 0, 0x02)]                      // Nonzero unused tile slot.
    [TestCase("", 15, 0x08)]                     // Reserved header bit.
    public void RejectsMalformedHandsAloneAndInsideAProblem(string notation, int offset, int replacement)
    {
        byte[] bytes = Encode(Hand.Parse(notation));
        bytes[offset] = (byte)replacement;
        Assert.Throws<FormatException>(() => Hand.Deserialize(bytes));

        var state = GlobalGameState.Create([], Wind.East, Wind.East, 1, 1);
        byte[] problem = [.. Encode(state), .. bytes];
        Assert.Throws<FormatException>(() => HandDiscardProblem.Deserialize(problem));
    }

    [TestCase("0000000000060080")] // Six indicators.
    [TestCase("0000000000070080")] // Seven indicators.
    [TestCase("0200000000010000")] // Nonzero state with the valid bit clear.
    [TestCase("00000000000000A0")] // Reserved bit.
    [TestCase("0002000000010080")] // Nonzero unused indicator slot.
    [TestCase("0100000000010080")] // Invalid indicator tile.
    [TestCase("2929000000020080")] // Two red fives in a suit.
    [TestCase("2828282829050080")] // Five copies including a red five.
    public void RejectsMalformedGameStatesAloneAndInsideAProblem(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        Assert.Throws<FormatException>(() => GlobalGameState.Deserialize(bytes));
        byte[] problem = [.. bytes, .. Encode(Hand.Parse("123456789m1234p;5p"))];
        Assert.Throws<FormatException>(() => HandDiscardProblem.Deserialize(problem));
    }

    [Test]
    public void SerializingOverlappingProblemStoragePreservesTheOriginalRecord()
    {
        var hand = Hand.Parse("123456789m1z;2z").AddMeld(CalledKakan());
        var state = GlobalGameState.Create([Tile.Parse("7z", null)], Wind.South, Wind.West, 4, 31, 127);
        var original = new HandDiscardProblem(state, hand);
        Assert.That(original.IsValid, Is.True);
        byte[] expected = Encode(original);

        var records = new HandDiscardProblem[3];
        Span<byte> storage = MemoryMarshal.AsBytes(records.AsSpan());
        for (int offset = 0; offset <= storage.Length - expected.Length; offset++)
        {
            records[1] = original;
            var destination = storage.Slice(offset, expected.Length);
            HandDiscardProblem.Serialize(in records[1], destination);
            Assert.That(destination.ToArray(), Is.EqualTo(expected), $"Destination offset {offset}");
            Assert.That(HandDiscardProblem.Deserialize(destination), Is.EqualTo(original));
        }
    }

    private static Meld CalledKakan()
    {
        var five = Tile.Parse("5p", null);
        var red = Tile.Parse("0p", null);
        return Meld.CreateKakan(Meld.CreatePon(five, five, red, red, MeldSource.Toimen), five);
    }

    private static byte[] Encode<T>(T value) where T : unmanaged, IUnmanagedFixedBinarySerializable<T>
    {
        byte[] bytes = new byte[T.BinarySize];
        T.Serialize(in value, bytes);
        return bytes;
    }

    private static void CheckRecord<T>(T value, string hex) where T : unmanaged, IUnmanagedFixedBinarySerializable<T>
    {
        byte[] expected = Convert.FromHexString(hex);
        Assert.That(Encode(value), Is.EqualTo(expected));
        Assert.That(T.Deserialize(expected), Is.EqualTo(value));

        byte[] buffer = Enumerable.Repeat((byte)0xCC, expected.Length + 3).ToArray();
        T.Serialize(in value, buffer.AsSpan(1));
        byte[] guarded = [0xCC, .. expected, 0xCC, 0xCC];
        Assert.That(buffer, Is.EqualTo(guarded));
        Assert.That(T.Deserialize(buffer.AsSpan(1)), Is.EqualTo(value));

        for (int size = 0; size < expected.Length; size++)
        {
            byte[] shortBuffer = Enumerable.Repeat((byte)0xCC, size).ToArray();
            Assert.Throws<ArgumentException>(() => T.Deserialize(shortBuffer));
            Assert.Throws<ArgumentException>(() => T.Serialize(in value, shortBuffer));
            Assert.That(shortBuffer, Is.All.EqualTo(0xCC));
        }
    }
}
