using System.Buffers.Binary;
using NUnit.Framework;
using Riichi.Core;

namespace Riichi.Tests;

[TestFixture]
internal sealed class MeldBinaryTests
{
    [Test]
    public void EveryTwoByteEncodingMatchesTheMeldsProducedByThePublicApi()
    {
        var canonical = new HashSet<Meld> { default };
        foreach (var meld in UncalledMelds().SelectMany(WithCallDetails))
        {
            canonical.Add(meld);
            if (meld.Type != MeldType.Pon)
                continue;

            Tile face = meld.BaseTile;
            canonical.Add(Meld.CreateKakan(meld, face));
            if (!meld.HasRedDora && Tile.TryCreate(face.Type, face.Value, true, out Tile red))
                canonical.Add(Meld.CreateKakan(meld, red));
        }

        var expected = canonical.ToDictionary(EncodingOf);
        var bytes = new byte[Meld.BinarySize];
        for (int code = 0; code <= ushort.MaxValue; code++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)code);
            if (expected.TryGetValue((ushort)code, out var meld))
                Assert.That(Meld.Deserialize(bytes), Is.EqualTo(meld), $"Meld 0x{code:X4}");
            else
                Assert.Throws<FormatException>(() => Meld.Deserialize(bytes), $"Meld 0x{code:X4}");
        }
    }

    private static ushort EncodingOf(Meld meld)
    {
        Span<byte> bytes = stackalloc byte[Meld.BinarySize];
        Meld.Serialize(in meld, bytes);
        return BinaryPrimitives.ReadUInt16LittleEndian(bytes);
    }

    private static IEnumerable<Meld> UncalledMelds()
    {
        foreach (char suit in "mpsz")
        {
            int maxRank = suit == 'z' ? 7 : 9;
            for (int rank = 1; rank <= maxRank; rank++)
            {
                string four = new((char)('0' + rank), 4);
                yield return Meld.Parse($"[{four[..3]}{suit}]");
                yield return Meld.Parse($"[{four}{suit}]");
                yield return Meld.Parse($"[{four}{suit}-]");
                if (suit != 'z' && rank <= 7)
                {
                    string sequence = "123456789".Substring(rank - 1, 3);
                    yield return Meld.Parse($"[{sequence}{suit}]");
                    if (sequence.Contains('5'))
                        yield return Meld.Parse($"[{sequence.Replace('5', '0')}{suit}]");
                }
            }
            if (suit != 'z')
            {
                yield return Meld.Parse($"[550{suit}]");
                yield return Meld.Parse($"[5550{suit}]");
                yield return Meld.Parse($"[5550{suit}-]");
                yield return Meld.Parse($"[5550{suit}=]");
            }
        }
    }

    private static IEnumerable<Meld> WithCallDetails(Meld meld)
    {
        yield return meld;
        if (meld.Type == MeldType.Chi)
        {
            for (int i = 0; i < meld.TileCount; i++)
                yield return Meld.CreateChi(meld[0], meld[1], meld[2], meld[i], MeldSource.Kamicha);
        }
        else if (meld.Type is MeldType.Pon or MeldType.Daiminkan)
        {
            foreach (var source in new[] { MeldSource.Shimocha, MeldSource.Toimen, MeldSource.Kamicha })
            {
                for (int i = 0; i < meld.TileCount; i++)
                {
                    yield return meld.Type == MeldType.Pon
                        ? Meld.CreatePon(meld[0], meld[1], meld[2], meld[i], source)
                        : Meld.CreateDaiminkan(meld[0], meld[1], meld[2], meld[3], meld[i], source);
                }
            }
        }
    }
}
