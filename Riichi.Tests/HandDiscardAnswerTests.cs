using System.Text;
using NUnit.Framework;
using Riichi.Core;
using Riichi.DiscardProblem;

namespace Riichi.Tests;

[TestFixture]
internal sealed class HandDiscardAnswerTests
{
    // Four bytes of ranks, then the seven UTF-8 bytes for the explanation.
    private const string SampleHex = "040000002904280007000000E58887F09F8084";

    private static HandDiscardAnswer Sample() => new(new Dictionary<Tile, Rank>
    {
        [Tile.Parse("0p", null)] = Rank.S,
        [Tile.Parse("5p", null)] = Rank.D
    }, "切🀄");

    [Test]
    public void WritesBothLengthsAtTheirOffsetsAndPreservesTrailingBytes()
    {
        byte[] expected = Convert.FromHexString(SampleHex);
        byte[] buffer = Enumerable.Repeat((byte)0xCC, expected.Length + 2).ToArray();
        int written = HandDiscardAnswer.Serialize(Sample(), buffer.AsSpan(1));

        byte[] guarded = [0xCC, .. expected, 0xCC];
        Assert.That(written, Is.EqualTo(expected.Length));
        Assert.That(buffer, Is.EqualTo(guarded));
    }

    [Test]
    public void ReadsOnlyTheSpecifiedRecordFromConcatenatedAnswers()
    {
        byte[] first = Convert.FromHexString(SampleHex);
        byte[] buffer = [.. first, .. new byte[8]];
        var answer = HandDiscardAnswer.Deserialize(buffer, first.Length);
        Assert.That(answer.RanksByTile, Is.EqualTo(Sample().RanksByTile));
        Assert.That(answer.DetailedExplanation, Is.EqualTo("切🀄"));

        var empty = HandDiscardAnswer.Deserialize(buffer.AsSpan(first.Length), 8);
        Assert.That(empty.RanksByTile, Is.Empty);
        Assert.That(empty.DetailedExplanation, Is.Empty);
        byte[] encoded = Enumerable.Repeat((byte)0xFF, 8).ToArray();
        Assert.That(HandDiscardAnswer.Serialize(empty, encoded), Is.EqualTo(8));
        Assert.That(encoded, Is.EqualTo(new byte[8]));
    }

    [TestCase("000000000100000078", "x", 0)]
    [TestCase("02000000000300000000", "", 1)]
    public void EitherSectionCanBeEmpty(string hex, string explanation, int rankCount)
    {
        byte[] bytes = Convert.FromHexString(hex);
        var answer = HandDiscardAnswer.Deserialize(bytes, bytes.Length);
        Assert.That(answer.DetailedExplanation, Is.EqualTo(explanation));
        Assert.That(answer.RanksByTile.Count, Is.EqualTo(rankCount));
        byte[] encoded = new byte[bytes.Length];
        Assert.That(HandDiscardAnswer.Serialize(answer, encoded), Is.EqualTo(bytes.Length));
        Assert.That(encoded, Is.EqualTo(bytes));
    }

    [Test]
    public void AllTileKeysAndRanksRoundTripWithMultibyteText()
    {
        var ranks = new Dictionary<Tile, Rank>();
        var grades = Enum.GetValues<Rank>();
        foreach (var suit in Enum.GetValues<TileType>())
        {
            for (int number = 1; number <= 9; number++)
            {
                if (Tile.TryCreate(suit, number, false, out var normal))
                    ranks.Add(normal, grades[ranks.Count % grades.Length]);
                if (Tile.TryCreate(suit, number, true, out var red))
                    ranks.Add(red, grades[ranks.Count % grades.Length]);
            }
        }
        Assert.That(ranks.Count, Is.EqualTo(37));
        string explanation = "\uFEFF" + new string('牌', 100) + "\0e\u0301🀄";
        byte[] buffer = new byte[8 + 2 * ranks.Count + Encoding.UTF8.GetByteCount(explanation)];
        int written = HandDiscardAnswer.Serialize(new HandDiscardAnswer(ranks, explanation), buffer);
        Assert.That(written, Is.EqualTo(buffer.Length));
        var decoded = HandDiscardAnswer.Deserialize(buffer, written);
        Assert.That(decoded.RanksByTile, Is.EqualTo(ranks));
        Assert.That(decoded.DetailedExplanation, Is.EqualTo(explanation));
    }

    [Test]
    public void TruncatedSpansCannotReadOrWritePartOfARecord()
    {
        var answer = Sample();
        byte[] record = Convert.FromHexString(SampleHex);
        byte[] output = Enumerable.Repeat((byte)0xCC, record.Length).ToArray();
        for (int length = 0; length < record.Length; length++)
        {
            Assert.Throws<FormatException>(() => HandDiscardAnswer.Deserialize(record, length));
            Assert.Throws<ArgumentException>(() => HandDiscardAnswer.Serialize(answer, output.AsSpan(0, length)));
        }
        Assert.That(output, Is.All.EqualTo(0xCC));
    }

    [TestCase(-1)]
    [TestCase(9)]
    [TestCase(int.MaxValue)]
    public void RejectsLengthOutsideTheSource(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HandDiscardAnswer.Deserialize(new byte[8], length));
    }

    [TestCase("FFFFFFFF00000000")]         // Negative rank table length.
    [TestCase("FEFFFF7F00000000")]         // Oversized positive rank table length.
    [TestCase("010000000000000000")]       // Partial tile/rank entry.
    [TestCase("00000000FFFFFFFF")]         // Negative explanation length.
    [TestCase("000000000200000041")]       // Truncated explanation.
    [TestCase("00000000010000004142")]     // Extra byte inside the declared record.
    [TestCase("02000000010300000000")]     // Invalid tile.
    [TestCase("02000000290500000000")]     // Undefined rank.
    [TestCase("040000002904290100000000")] // Duplicate tile.
    [TestCase("0000000002000000C0AF")]     // Overlong UTF-8 encoding.
    [TestCase("0000000002000000E4B8")]     // Incomplete UTF-8 character.
    public void RejectsMalformedPayloads(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        Assert.Throws<FormatException>(() => HandDiscardAnswer.Deserialize(bytes, bytes.Length));
    }

    [Test]
    public void RejectsInvalidAnswerValuesBeforeWriting()
    {
        byte[] output = Enumerable.Repeat((byte)0xCC, 64).ToArray();
        var invalidRank = new Dictionary<Tile, Rank> { [default] = Rank.A, [Tile.Parse("2m", null)] = (Rank)255 };
        Assert.Throws<ArgumentException>(() => HandDiscardAnswer.Serialize(new(invalidRank, ""), output));
        Assert.Throws<EncoderFallbackException>(() => HandDiscardAnswer.Serialize(Sample() with { DetailedExplanation = "\uD800" }, output));
        Assert.That(output, Is.All.EqualTo(0xCC));
    }
}
