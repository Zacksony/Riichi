using System.Buffers.Binary;
using NUnit.Framework;
using Riichi.Core;
using Riichi.DiscardProblem;

namespace Riichi.Tests;

[TestFixture]
internal sealed class HandDiscardNotebookTests
{
    private const string HandHex = "00020406080A0C0E1020222426280E07";
    private const string FirstKey = "0000000000000080" + HandHex;
    private const string SecondKey = "0000000000000280" + HandHex;
    private const string Metadata = "020100000000004005040300000000400403020102010000";
    private const string Answer = "040000002904280007000000E58887F09F8084";
    private const string Unanswered = FirstKey + "18000000" + Metadata;
    private const string Answered = SecondKey + "2B000000" + Metadata + Answer;
    private const string NotebookHex = "02000000" + Unanswered + Answered;

    private static HandDiscardProblem Problem(int turn) => new(
        GlobalGameState.Create([], Wind.East, Wind.East, 1, turn), Hand.Parse("123456789m1234p;5p"));

    private static byte[] Encode(HandDiscardNotebook notebook)
    {
        byte[] bytes = new byte[notebook.GetBinarySize()];
        Assert.That(HandDiscardNotebook.Serialize(notebook, bytes), Is.EqualTo(bytes.Length));
        return bytes;
    }

    [Test]
    public void AddsAnUnansweredProblemAndPreservesHistoryWhenSettingAnswers()
    {
        var notebook = new HandDiscardNotebook();
        var first = Problem(0);
        var second = Problem(1);
        Assert.That(Encode(notebook), Is.EqualTo(new byte[4]));
        Assert.That(notebook.TryGetMetaData(first, out var missing), Is.False);
        Assert.That(missing, Is.EqualTo(default(HandDiscardProblemMetaData)));
        Assert.That(notebook.HasAnswer(first), Is.False);
        Assert.That(notebook.TryAddAttemptCount(first, false), Is.False);
        Assert.That(notebook.Remove(first), Is.False);

        Assert.That(notebook.TryAddProblem(first), Is.True);
        Assert.That(notebook.HasAnswer(first), Is.False);
        Assert.That(notebook.TryGetAnswer(first, out var absent), Is.False);
        Assert.That(absent, Is.Null);
        Assert.That(notebook.TryGetMetaData(first, out var initial), Is.True);
        Assert.That(initial.CreateTimeUtc, Is.EqualTo(initial.UpdateTimeUtc));
        Assert.That(notebook.TryAddAttemptCount(first, true), Is.True);
        Assert.That(notebook.TryAddAttemptCount(first, false), Is.True);
        Assert.That(notebook.TryAddProblem(first), Is.False);

        var problems = notebook.EnumerateProblems();
        var tile = Tile.Parse("0p", null);
        var ranks = new Dictionary<Tile, DiscardRank> { [tile] = DiscardRank.S };
        notebook.SetAnswer(first, new(ranks, "first"));
        notebook.SetAnswer(first, new(ranks, "updated"));
        notebook.SetAnswer(second, new(new Dictionary<Tile, DiscardRank>(), ""));
        ranks.Clear();

        Assert.That(notebook.ProblemCount, Is.EqualTo(2));
        Assert.That(problems, Is.EqualTo(new[] { first }));
        Assert.That(notebook.HasAnswer(first), Is.True);
        Assert.That(notebook.TryGetAnswer(first, out var saved), Is.True);
        Assert.That(saved!.DetailedExplanation, Is.EqualTo("updated"));
        Assert.That(saved.RanksByTile[tile], Is.EqualTo(DiscardRank.S));
        Assert.That(notebook.TryGetMetaData(first, out var updated), Is.True);
        Assert.That(updated.CreateTimeUtc, Is.EqualTo(initial.CreateTimeUtc));
        Assert.That(updated.UpdateTimeUtc, Is.GreaterThanOrEqualTo(initial.UpdateTimeUtc));
        Assert.That(updated.AttemptCount, Is.EqualTo(2));
        Assert.That(updated.MistakeCount, Is.EqualTo(1));

        byte[] bytes = Encode(notebook);
        var restored = HandDiscardNotebook.Deserialize(bytes, bytes.Length);
        Assert.That(restored.HasAnswer(second), Is.True);
        Assert.That(restored.TryGetAnswer(second, out var empty), Is.True);
        Assert.That(empty!.RanksByTile, Is.Empty);
        Assert.That(empty.DetailedExplanation, Is.Empty);
        Assert.That(restored.TryGetMetaData(first, out var history), Is.True);
        Assert.That(history, Is.EqualTo(updated));
        Assert.That(notebook.Remove(first), Is.True);
        Assert.That(notebook.Remove(first), Is.False);
        Assert.That(notebook.TryAddProblem(first), Is.True);
        Assert.That(notebook.HasAnswer(first), Is.False);
        Assert.That(notebook.TryGetMetaData(first, out var fresh), Is.True);
        Assert.That(fresh.AttemptCount, Is.Zero);
    }

    [Test]
    public void EditingAProblemPreservesHistoryAndCommitsItsAnswerAtomically()
    {
        var notebook = new HandDiscardNotebook();
        var original = Problem(1);
        var replacement = Problem(2);
        var occupied = Problem(3);
        var ranks = new Dictionary<Tile, DiscardRank> { [Tile.Parse("5p", null)] = DiscardRank.S };
        var answer = new HandDiscardReferenceAnswer(ranks, "first");
        var invalid = answer with { DetailedExplanation = "\uD800" };
        Assert.Catch<ArgumentException>(() => notebook.TryAddProblem(original, invalid));
        Assert.That(notebook.ProblemCount, Is.Zero);
        Assert.That(notebook.TryAddProblem(original, answer), Is.True);
        ranks.Clear();
        Assert.That(notebook.TryGetAnswer(original, out var stored), Is.True);
        Assert.That(stored!.RanksByTile.Count, Is.EqualTo(1));
        notebook.TryAddAttemptCount(original, false);
        notebook.TryGetMetaData(original, out var history);
        notebook.TryAddProblem(occupied);
        var bytes = Encode(notebook);
        Assert.That(notebook.TryAddProblem(original, null), Is.False);
        Assert.That(notebook.TryUpdateProblem(replacement, original, null), Is.False);
        Assert.That(notebook.TryUpdateProblem(original, occupied, null), Is.False);
        Assert.Catch<ArgumentException>(() => notebook.TryUpdateProblem(original, replacement, invalid));
        Assert.That(Encode(notebook), Is.EqualTo(bytes));

        Assert.That(notebook.TryUpdateProblem(original, replacement, stored with { DetailedExplanation = "edited" }), Is.True);
        Assert.That(notebook.TryGetMetaData(original, out _), Is.False);
        Assert.That(notebook.TryGetMetaData(replacement, out var updated), Is.True);
        Assert.That(updated, Is.EqualTo(history with { UpdateTimeUtc = updated.UpdateTimeUtc }));
        Assert.That(updated.UpdateTimeUtc, Is.GreaterThanOrEqualTo(history.UpdateTimeUtc));
        Assert.That(notebook.TryGetAnswer(replacement, out var saved), Is.True);
        Assert.That(saved!.DetailedExplanation, Is.EqualTo("edited"));
        Assert.That(notebook.TryUpdateProblem(replacement, replacement, null), Is.True);
        Assert.That(notebook.HasAnswer(replacement), Is.False);
        Assert.That(notebook.ProblemCount, Is.EqualTo(2));
    }

    [Test]
    public void FixedBytesPreserveAbsentAnswersUnicodeAndRecordBoundaries()
    {
        byte[] frame = Convert.FromHexString(NotebookHex);
        byte[] input = [.. frame, 0, 0, 0, 0];
        var notebook = HandDiscardNotebook.Deserialize(input, frame.Length);
        Assert.That(notebook.EnumerateProblems(), Is.EquivalentTo(new[] { Problem(0), Problem(1) }));
        Assert.That(notebook.HasAnswer(Problem(0)), Is.False);
        Assert.That(notebook.TryGetAnswer(Problem(1), out var answer), Is.True);
        Assert.That(answer!.DetailedExplanation, Is.EqualTo("切🀄"));
        Assert.That(answer.RanksByTile[Tile.Parse("0p", null)], Is.EqualTo(DiscardRank.S));
        Assert.That(notebook.TryGetMetaData(Problem(0), out var metadata), Is.True);
        Assert.That(metadata.CreateTimeUtc.ToBinary(), Is.EqualTo(0x4000000000000102L));
        Assert.That(metadata.AttemptCount, Is.EqualTo(0x01020304));
        Assert.That(metadata.MistakeCount, Is.EqualTo(0x0102));

        byte[] output = Enumerable.Repeat((byte)0xCC, frame.Length + 2).ToArray();
        int written = HandDiscardNotebook.Serialize(notebook, output.AsSpan(1));
        byte[] expected = [0xCC, .. frame, 0xCC];
        Assert.That(written, Is.EqualTo(frame.Length));
        Assert.That(output, Is.EqualTo(expected));
        Assert.That(HandDiscardNotebook.Deserialize(input.AsSpan(frame.Length), 4).ProblemCount, Is.Zero);
    }

    [Test]
    public void RejectedAnswersLeaveThePreviousEntryIntact()
    {
        byte[] frame = Convert.FromHexString(NotebookHex);
        var notebook = HandDiscardNotebook.Deserialize(frame, frame.Length);
        var ranks = new Dictionary<Tile, DiscardRank> { [default] = (DiscardRank)255 };
        foreach (var key in new[] { Problem(1), Problem(2) })
        {
            Assert.Throws<ArgumentException>(() => notebook.SetAnswer(key, new(ranks, "")));
            Assert.Throws<ArgumentNullException>(() => notebook.SetAnswer(key, null!));
        }
        Assert.That(Encode(notebook), Is.EqualTo(frame));
    }

    [Test]
    public void UpdatingLoadedEntriesRefreshesUtcTimesAndTheAnswerLength()
    {
        byte[] frame = Convert.FromHexString(NotebookHex);
        var notebook = HandDiscardNotebook.Deserialize(frame, frame.Length);
        var first = Problem(0);
        var second = Problem(1);
        Assert.That(notebook.TryGetMetaData(first, out var initial), Is.True);
        Assert.That(notebook.TryAddAttemptCount(first, false), Is.True);
        string explanation = new('牌', 200);
        notebook.SetAnswer(second, new(new Dictionary<Tile, DiscardRank>(), explanation));

        byte[] bytes = Encode(notebook);
        var restored = HandDiscardNotebook.Deserialize(bytes, bytes.Length);
        Assert.That(restored.TryGetMetaData(first, out var practiced), Is.True);
        Assert.That(practiced.CreateTimeUtc, Is.EqualTo(initial.CreateTimeUtc));
        Assert.That(practiced.UpdateTimeUtc, Is.GreaterThan(initial.UpdateTimeUtc));
        Assert.That(practiced.AttemptCount, Is.EqualTo(initial.AttemptCount + 1));
        Assert.That(practiced.MistakeCount, Is.EqualTo(initial.MistakeCount + 1));
        Assert.That(restored.TryGetMetaData(second, out var edited), Is.True);
        Assert.That(edited.CreateTimeUtc, Is.EqualTo(initial.CreateTimeUtc));
        Assert.That(edited.UpdateTimeUtc, Is.GreaterThan(initial.UpdateTimeUtc));
        Assert.That(edited.AttemptCount, Is.EqualTo(initial.AttemptCount));
        Assert.That(edited.MistakeCount, Is.EqualTo(initial.MistakeCount));
        Assert.That(restored.TryGetAnswer(second, out var answer), Is.True);
        Assert.That(answer!.DetailedExplanation, Is.EqualTo(explanation));
    }

    [Test]
    public void RestoredCountsSaturateAndTheUpdateTimeDoesNotGoBackwards()
    {
        byte[] frame = Convert.FromHexString("01000000" + Unanswered);
        int offset = sizeof(int) + HandDiscardProblem.BinarySize + sizeof(int);
        var future = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);
        var metadata = new HandDiscardProblemMetaData(future, future, uint.MaxValue - 1, uint.MaxValue - 2);
        HandDiscardProblemMetaData.Serialize(metadata, frame.AsSpan(offset));
        var notebook = HandDiscardNotebook.Deserialize(frame, frame.Length);
        var key = Problem(0);
        Assert.That(notebook.TryAddAttemptCount(key, true), Is.True);
        for (int i = 0; i < 3; i++)
            Assert.That(notebook.TryAddAttemptCount(key, false), Is.True);
        Assert.That(notebook.TryGetMetaData(key, out var result), Is.True);
        Assert.That(result.AttemptCount, Is.EqualTo(uint.MaxValue));
        Assert.That(result.MistakeCount, Is.EqualTo(uint.MaxValue));
        Assert.That(result.UpdateTimeUtc, Is.EqualTo(future));
        Assert.That(Encode(notebook), Has.Length.EqualTo(frame.Length));
    }

    [Test]
    public void ConcurrentAttemptsAreAllCounted()
    {
        var notebook = new HandDiscardNotebook();
        var key = Problem(0);
        notebook.TryAddProblem(key);
        Parallel.For(0, 1024, i => notebook.TryAddAttemptCount(key, (i & 1) == 0));
        Assert.That(notebook.TryGetMetaData(key, out var result), Is.True);
        Assert.That(result.AttemptCount, Is.EqualTo(1024));
        Assert.That(result.MistakeCount, Is.EqualTo(512));
    }

    [Test]
    public void RejectsTruncationWithoutPartiallyWritingTheDestination()
    {
        byte[] frame = Convert.FromHexString(NotebookHex);
        var notebook = HandDiscardNotebook.Deserialize(frame, frame.Length);
        byte[] output = Enumerable.Repeat((byte)0xCC, frame.Length).ToArray();
        for (int size = 0; size < frame.Length; size++)
        {
            Assert.Throws<FormatException>(() => HandDiscardNotebook.Deserialize(frame, size));
            Assert.Throws<ArgumentException>(() => HandDiscardNotebook.Serialize(notebook, output.AsSpan(0, size)));
        }
        Assert.That(output, Is.All.EqualTo(0xCC));
        Assert.Throws<ArgumentOutOfRangeException>(() => HandDiscardNotebook.Deserialize(frame, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => HandDiscardNotebook.Deserialize(frame, frame.Length + 1));
    }

    [TestCase("FFFFFFFF")]
    [TestCase("FFFFFF7F")]
    [TestCase("0000000000")]
    [TestCase("02000000" + Unanswered + Unanswered)]
    [TestCase("01000000" + FirstKey + "FFFFFFFF" + Metadata)]
    [TestCase("01000000" + FirstKey + "FFFFFF7F" + Metadata)]
    [TestCase("01000000" + FirstKey + "17000000" + Metadata)]
    [TestCase("01000000" + FirstKey + "19000000" + Metadata + "00")]
    [TestCase("01000000" + FirstKey + "18000000" + "000000000000000000000000000000000000000000000000")]
    [TestCase("01000000" + FirstKey + "21000000" + Metadata + "0000000001000000FF")]
    public void RejectsMalformedNotebookRecords(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        Assert.Throws<FormatException>(() => HandDiscardNotebook.Deserialize(bytes, bytes.Length));
    }

    [Test]
    public void RejectsMalformedProblemKeysAndImpossibleCounts()
    {
        byte[] frame = Convert.FromHexString("01000000" + Unanswered);
        frame[sizeof(int) + 5] = 6; // More than five dora indicators.
        Assert.Throws<FormatException>(() => HandDiscardNotebook.Deserialize(frame, frame.Length));
        frame[sizeof(int) + 5] = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(frame.Length - sizeof(uint)), uint.MaxValue);
        Assert.Throws<FormatException>(() => HandDiscardNotebook.Deserialize(frame, frame.Length));
    }
}
