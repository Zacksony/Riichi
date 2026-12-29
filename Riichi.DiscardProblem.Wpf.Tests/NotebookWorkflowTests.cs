using System.IO;
using NUnit.Framework;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf.Tests;

internal sealed class NotebookWorkflowTests
{
    private static Tile TileOf(string text) => Tile.Parse(text, null);
    private static HandDiscardReferenceAnswer Answer(params (string Tile, DiscardRank Rank)[] ranks) =>
        new(ranks.ToDictionary(p => TileOf(p.Tile), p => p.Rank), "比较普通五与赤五。");

    [Test]
    public void DraftPreservesMeldDrawAndIndicatorOrder()
    {
        var (problem, error) = Notation.ReadDraft("123m789s1z [555p=0p][222z];5m", Wind.South, Wind.North,
            4, "31", "127", "6s 31m");
        Assert.That(error, Is.Empty);
        Assert.That(problem.Hand.DrawnTile, Is.EqualTo(TileOf("5m")));
        Assert.That(problem.Hand.ToString(), Does.Contain("[555p=0p]"));
        var state = problem.GlobalGameState;
        Assert.That((state.RoundWind, state.SeatWind, state.RoundNumber, state.TurnNumber, state.Honba),
            Is.EqualTo((Wind.South, Wind.North, 4, 31, 127)));
        Assert.That(Enumerable.Range(0, 3).Select(i => state.GetDoraIndicator(i).ToString()), Is.EqualTo(new[] { "6s", "3m", "1m" }));
    }

    [TestCase("12367m223p88899s", "0", "0", "")]
    [TestCase("12367m223p88899s;5m", "32", "0", "")]
    [TestCase("12367m223p88899s;5m", "0", "-1", "")]
    [TestCase("12367m223p88899s;5m", "0", "0", "88s")]
    [TestCase(Notation.ExampleHand, "0", "0", "0m")]
    [TestCase(Notation.ExampleHand, "0", "0", "0z")]
    [TestCase(Notation.ExampleHand, "0", "0", "123456s")]
    [TestCase(Notation.ExampleHand, "0", "0", "1s;2m")]
    public void InvalidDraftExplainsTheProblem(string hand, string turn, string honba, string indicators)
    {
        var (_, error) = Notation.ReadDraft(hand, Wind.East, Wind.South, 1, turn, honba, indicators);
        Assert.That(error, Is.Not.Empty);
    }

    [TestCase("5m", true)]
    [TestCase("7z", true)]
    [TestCase("0m", false)]
    [TestCase("2m", false)]
    public void GradesLegalTiesAndCountsEachQuestionOnce(string choice, bool correct)
    {
        var doc = new NotebookDocument();
        var problem = Notation.Example;
        doc.SetAnswer(problem, Answer(("5m", DiscardRank.A), ("7z", DiscardRank.A), ("0m", DiscardRank.B), ("1z", DiscardRank.S)));
        var session = new PracticeSession(doc, false);
        session.Advance();
        Assert.That(session.Submit(TileOf("1z")), Is.False);
        Assert.That(session.Submit(TileOf(choice)), Is.True);
        Assert.That(session.Submit(TileOf(choice)), Is.False);
        Assert.That(session.CorrectCount, Is.EqualTo(correct ? 1 : 0));
        session.Advance();
        Assert.That(session.Current, Is.Null);
        Assert.That(session.AnsweredCount, Is.EqualTo(1));
        Assert.That(new PracticeSession(doc, true).Total, Is.EqualTo(correct ? 0 : 1));
        Assert.That(doc.Notebook.TryGetMetaData(problem, out var meta), Is.True);
        Assert.That((meta.AttemptCount, meta.MistakeCount), Is.EqualTo((1u, correct ? 0u : 1u)));
    }

    [Test]
    public void UnansweredAndUnusableEntriesStayBrowsableAndDoNotEnterPractice()
    {
        var doc = new NotebookDocument();
        var problem = Notation.Example;
        Assert.That(doc.TryAdd(problem), Is.True);
        Assert.That(doc.TryAdd(problem), Is.False);
        Assert.That(doc.TryAdd(default), Is.False);
        var onlyText = new HandDiscardProblem(GlobalGameState.Create([], Wind.South, Wind.East, 1, 2), problem.Hand);
        doc.SetAnswer(onlyText, Answer());
        var unrelated = new HandDiscardProblem(GlobalGameState.Create([], Wind.West, Wind.South, 1, 2), problem.Hand);
        doc.SetAnswer(unrelated, Answer(("1z", DiscardRank.S)));
        doc.Notebook.SetAnswer(default, Answer(("2m", DiscardRank.S)));
        Assert.That(doc.Entries(), Has.Length.EqualTo(4));
        Assert.That(new PracticeSession(doc, false).Total, Is.Zero);
    }

    [Test]
    public void LibraryChangesRefreshPendingQuestionsAndKeepSubmittedResults()
    {
        var doc = new NotebookDocument();
        var other = new HandDiscardProblem(GlobalGameState.Create([], Wind.West, Wind.East, 1, 2), Notation.Example.Hand);
        doc.SetAnswer(Notation.Example, Answer(("0m", DiscardRank.S)));
        doc.SetAnswer(other, Answer(("0m", DiscardRank.S)));
        var session = new PracticeSession(doc, false);
        var first = session.Current!.Problem;
        doc.SetAnswer(first, Answer(("5m", DiscardRank.S)));
        session.RefreshPending(doc.Entries());
        Assert.That(session.Submit(TileOf("5m")), Is.True);
        doc.Remove(first == other ? Notation.Example : other);
        session.RefreshPending(doc.Entries());
        Assert.That(session.CorrectCount, Is.EqualTo(1));
        Assert.That(session.Total, Is.EqualTo(1));
        session.Advance();
        Assert.That(session.Current, Is.Null);
    }

    [Test]
    public void EditingTheHandPreservesCallDetailsOfMatchingMelds()
    {
        var called = Meld.CreateChi(TileOf("3s"), TileOf("4s"), TileOf("5s"), TileOf("4s"), MeldSource.Kamicha);
        var original = Hand.Parse("123456m789p2z[345s];2z").WithMelds([called]);
        var (updated, error) = Notation.ReadDraft("123456m789p3z[345s];2z", Wind.East, Wind.North, 4, "5", "2", "", original);
        Assert.That(error, Is.Empty);
        Assert.That(updated.Hand.GetMeld(0), Is.EqualTo(called));
        Assert.That(updated.Hand.DrawnTile, Is.EqualTo(TileOf("2z")));
    }

    [Test]
    public void EditingAPendingProblemRefreshesItsKeyAndGrading()
    {
        var doc = new NotebookDocument();
        var original = Notation.Example;
        var updated = new HandDiscardProblem(GlobalGameState.Create([], Wind.West, Wind.East, 3, 7), original.Hand);
        doc.TryAdd(original, Answer(("0m", DiscardRank.S)));
        var session = new PracticeSession(doc, false);
        Assert.That(doc.TryUpdate(original, updated, Answer(("5m", DiscardRank.S))), Is.True);
        session.RefreshPending(doc.Entries(), original, updated);
        Assert.That(session.Current!.Problem, Is.EqualTo(updated));
        Assert.That(session.Submit(TileOf("5m")), Is.True);
        Assert.That(session.CorrectCount, Is.EqualTo(1));
        Assert.That(doc.Entries().Single().Metadata.AttemptCount, Is.EqualTo(1));
    }

    [Test]
    public void RemembersOnlySuccessfulOpensAndSavesAcrossRestarts()
    {
        var directory = Directory.CreateTempSubdirectory("riichi-notebook-history-");
        string settings = Path.Combine(directory.FullName, "riichi-notebook", "last-notebook.txt");
        string first = Path.Combine(directory.FullName, "南场 练习.bin");
        string copy = Path.Combine(directory.CreateSubdirectory("另存").FullName, "副本.bin");
        try
        {
            var files = new NotebookFiles(directory.FullName);
            var document = files.Restore();
            Assert.That(document.FilePath, Is.Null);
            document.TryAdd(Notation.Example);
            files.Save(document, first);
            Assert.That(File.ReadAllText(settings), Is.EqualTo(first));
            files.Save(document, copy);
            var restarted = new NotebookFiles(directory.FullName);
            Assert.That(restarted.Restore().FilePath, Is.EqualTo(copy));
            Assert.That(restarted.InitialDirectory, Is.EqualTo(Path.GetDirectoryName(copy)));

            var opened = restarted.Open(first);
            Assert.That(restarted.InitialDirectory, Is.EqualTo(directory.FullName));
            File.WriteAllBytes(copy, [1, 2]);
            Assert.Throws<FormatException>(() => restarted.Open(copy));
            Assert.Throws<DirectoryNotFoundException>(() => restarted.Save(opened, Path.Combine(copy, "fail.bin")));
            var restored = new NotebookFiles(directory.FullName).Restore();
            Assert.That(restored.FilePath, Is.EqualTo(first));
            Assert.That(restored.Entries().Single().Problem, Is.EqualTo(Notation.Example));
            Assert.That(restored.IsDirty, Is.False);

            File.WriteAllBytes(first, [1, 2]);
            Assert.That(new NotebookFiles(directory.FullName).Restore().FilePath, Is.Null);
            Assert.That(File.ReadAllBytes(first), Is.EqualTo(new byte[] { 1, 2 }));
            File.WriteAllText(settings, "invalid\0path");
            Assert.That(new NotebookFiles(directory.FullName).Restore().FilePath, Is.Null);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void UnwritablePreferencesDoNotBlockNotebookUse()
    {
        var directory = Directory.CreateTempSubdirectory("riichi-notebook-history-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "riichi-notebook"), "occupied");
            var files = new NotebookFiles(directory.FullName);
            var document = files.Restore();
            document.TryAdd(Notation.Example);
            string path = Path.Combine(directory.FullName, "题库.bin");
            files.Save(document, path);
            Assert.That(document.IsDirty, Is.False);
            Assert.That(files.Open(path).Entries().Single().Problem, Is.EqualTo(Notation.Example));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void BinRoundTripsWithTheModelAndFailedOverwritePreservesTheOriginal()
    {
        var directory = Directory.CreateTempSubdirectory("riichi-notebook-");
        string path = Path.Combine(directory.FullName, "答题.bin");
        string copy = Path.Combine(directory.FullName, "另存.bin");
        try
        {
            var doc = new NotebookDocument();
            doc.Save(path);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[4]));
            var problem = Notation.Example;
            doc.SetAnswer(problem, Answer(("0m", DiscardRank.S)));
            doc.RecordAttempt(problem, false);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.That(Assert.Catch(() => doc.Save(path)), Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(doc.IsDirty, Is.True);
            Assert.That(Directory.GetFiles(directory.FullName), Has.Length.EqualTo(1));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[4]));
            doc.Save(path);
            doc.Save(copy);
            Assert.That(doc.IsDirty, Is.False);
            Assert.That(doc.FilePath, Is.EqualTo(copy));
            byte[] data = File.ReadAllBytes(copy);
            var model = HandDiscardNotebook.Deserialize(data, data.Length);
            Assert.That(model.TryGetAnswer(problem, out var answer), Is.True);
            Assert.That(answer!.DetailedExplanation, Is.EqualTo("比较普通五与赤五。"));
            var reopened = NotebookDocument.Open(copy);
            Assert.That(reopened.IsDirty, Is.False);
            Assert.That(new PracticeSession(reopened, true).Total, Is.EqualTo(1));
            File.WriteAllBytes(path, data[..^1]);
            Assert.That(() => NotebookDocument.Open(path), Throws.TypeOf<FormatException>());
            Assert.That(reopened.Entries().Single().Metadata.MistakeCount, Is.EqualTo(1u));
        }
        finally
        {
            File.Delete(path);
            File.Delete(copy);
            directory.Delete();
        }
    }
}
