using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Riichi.DiscardProblem;

namespace Riichi.Tests;

[TestFixture]
internal sealed class HandDiscardProblemMetaDataTests
{
    private static readonly HandDiscardProblemMetaData Sample = new(
        new DateTime(0x0102, DateTimeKind.Utc), new DateTime(0x030405, DateTimeKind.Utc), 0x01020304, 0x0102);
    private const string SampleHex = "020100000000004005040300000000400403020102010000";

    [Test]
    public void NewEntriesShareOneUtcTimestampAndHaveNoAttempts()
    {
        var metadata = HandDiscardProblemMetaData.New();
        Assert.That(metadata.CreateTimeUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(metadata.UpdateTimeUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(metadata.UpdateTimeUtc, Is.EqualTo(metadata.CreateTimeUtc));
        Assert.That(metadata.AttemptCount, Is.Zero);
        Assert.That(metadata.MistakeCount, Is.Zero);
    }

    [Test]
    public void FixedLayoutSupportsOverlappingOutputAndLongerBuffers()
    {
        byte[] expected = Convert.FromHexString(SampleHex);
        Assert.That(HandDiscardProblemMetaData.BinarySize, Is.EqualTo(expected.Length));
        HandDiscardProblemMetaData[] records = [default, Sample, default];
        Span<byte> storage = MemoryMarshal.AsBytes(records.AsSpan());
        for (int offset = 0; offset <= storage.Length - expected.Length; offset++)
        {
            storage.Fill(0xCC);
            records[1] = Sample;
            byte[] before = storage.ToArray();
            HandDiscardProblemMetaData.Serialize(in records[1], storage[offset..]);
            Assert.That(storage[..offset].ToArray(), Is.EqualTo(before[..offset]));
            Assert.That(storage.Slice(offset, expected.Length).ToArray(), Is.EqualTo(expected));
            Assert.That(storage[(offset + expected.Length)..].ToArray(), Is.EqualTo(before[(offset + expected.Length)..]));

            var decoded = HandDiscardProblemMetaData.Deserialize(storage[offset..]);
            Assert.That(decoded, Is.EqualTo(Sample));
            Assert.That(decoded.UpdateTimeUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
        }
    }

    [Test]
    public void DefaultAndUtcExtremesRoundTripWithTheirKinds()
    {
        DateTime min = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
        DateTime max = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);
        HandDiscardProblemMetaData[] cases = [default, new(min, min, 0, 0), new(min, max, uint.MaxValue, uint.MaxValue)];
        foreach (var metadata in cases)
        {
            byte[] bytes = new byte[HandDiscardProblemMetaData.BinarySize];
            HandDiscardProblemMetaData.Serialize(metadata, bytes);
            var decoded = HandDiscardProblemMetaData.Deserialize(bytes);
            Assert.That(decoded, Is.EqualTo(metadata));
            Assert.That(decoded.CreateTimeUtc.Kind, Is.EqualTo(metadata.CreateTimeUtc.Kind));
            Assert.That(decoded.UpdateTimeUtc.Kind, Is.EqualTo(metadata.UpdateTimeUtc.Kind));
        }
    }

    [Test]
    public void RejectsShortBuffersAndInvalidMetadataBeforeWriting()
    {
        byte[] buffer = Enumerable.Repeat((byte)0xCC, HandDiscardProblemMetaData.BinarySize).ToArray();
        for (int size = 0; size < buffer.Length; size++)
        {
            Assert.Throws<ArgumentException>(() => HandDiscardProblemMetaData.Serialize(Sample, buffer.AsSpan(0, size)));
            Assert.Throws<ArgumentException>(() => HandDiscardProblemMetaData.Deserialize(buffer.AsSpan(0, size)));
        }
        HandDiscardProblemMetaData[] invalid =
        [
            Sample with { CreateTimeUtc = DateTime.SpecifyKind(Sample.CreateTimeUtc, DateTimeKind.Local) },
            Sample with { UpdateTimeUtc = DateTime.SpecifyKind(Sample.UpdateTimeUtc, DateTimeKind.Unspecified) },
            Sample with { UpdateTimeUtc = Sample.CreateTimeUtc.AddTicks(-1) },
            Sample with { MistakeCount = Sample.AttemptCount + 1 }
        ];
        foreach (var metadata in invalid)
            Assert.Throws<ArgumentException>(() => HandDiscardProblemMetaData.Serialize(metadata, buffer));
        Assert.That(buffer, Is.All.EqualTo(0xCC));
    }

    [TestCase(0, 1L)]                       // Unspecified creation time.
    [TestCase(8, long.MinValue)]            // Local time encoding.
    [TestCase(8, long.MaxValue)]            // Ticks beyond DateTime.MaxValue.
    [TestCase(8, 0x4000000000000000L)]     // Update before creation.
    public void RejectsInvalidEncodedTimes(int offset, long encoded)
    {
        byte[] bytes = Convert.FromHexString(SampleHex);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(offset), encoded);
        Assert.Throws<FormatException>(() => HandDiscardProblemMetaData.Deserialize(bytes));
    }
}
