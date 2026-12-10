using System.IO;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal sealed class NotebookDocument
{
    internal HandDiscardNotebook Notebook { get; private init; } = new();
    internal string? FilePath { get; private set; }
    internal bool IsDirty { get; private set; }
    internal string Name => FilePath is null ? "未命名错题本" : Path.GetFileName(FilePath);

    internal static NotebookDocument Open(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        return new() { Notebook = HandDiscardNotebook.Deserialize(data, data.Length), FilePath = Path.GetFullPath(path) };
    }

    internal void Save(string path)
    {
        string target = Path.GetFullPath(path);
        byte[] buffer = new byte[Notebook.GetBinarySize()];
        int written = HandDiscardNotebook.Serialize(Notebook, buffer);
        string temporary = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                stream.Write(buffer.AsSpan(0, written));
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
        FilePath = target;
        IsDirty = false;
    }

    internal bool TryAdd(HandDiscardProblem problem)
    {
        if (!problem.IsValid || !Notebook.TryAddProblem(problem))
            return false;
        IsDirty = true;
        return true;
    }

    internal void SetAnswer(HandDiscardProblem problem, HandDiscardReferenceAnswer answer)
    {
        Notebook.SetAnswer(problem, answer);
        IsDirty = true;
    }

    internal bool Remove(HandDiscardProblem problem)
    {
        if (!Notebook.Remove(problem))
            return false;
        IsDirty = true;
        return true;
    }

    internal bool RecordAttempt(HandDiscardProblem problem, bool correct)
    {
        if (!Notebook.TryAddAttemptCount(problem, correct))
            return false;
        IsDirty = true;
        return true;
    }

    internal ProblemEntry[] Entries() => Notebook.EnumerateProblems().Select(problem =>
    {
        Notebook.TryGetAnswer(problem, out var answer);
        Notebook.TryGetMetaData(problem, out var metadata);
        return new ProblemEntry(problem, answer, metadata);
    }).OrderByDescending(entry => entry.Metadata.CreateTimeUtc).ToArray();
}

internal sealed class ProblemEntry(HandDiscardProblem problem, HandDiscardReferenceAnswer? answer, HandDiscardProblemMetaData metadata)
{
    internal HandDiscardProblem Problem { get; } = problem;
    internal HandDiscardReferenceAnswer? Answer { get; } = answer;
    internal HandDiscardProblemMetaData Metadata { get; } = metadata;
    internal Tile[] BestDiscards { get; } = GetBestDiscards(problem, answer);
    internal bool CanPractice => BestDiscards.Length > 0;

    // These properties are read by the WPF item template.
    public string Round => Notation.Round(Problem.GlobalGameState);
    public string HandText { get; } = problem.Hand.ToString();
    public string Status => !Problem.IsValid ? "牌况无效" : CanPractice ? "可练习" : "待补答案";
    public string History => $"练习 {Metadata.AttemptCount} 次  ·  错 {Metadata.MistakeCount} 次";

    private static Tile[] GetBestDiscards(HandDiscardProblem problem, HandDiscardReferenceAnswer? answer)
    {
        if (!problem.IsValid || answer is null)
            return [];
        var ranked = Notation.Discards(problem.Hand).Where(answer.RanksByTile.ContainsKey).ToArray();
        if (ranked.Length == 0)
            return [];
        var best = ranked.Max(tile => answer.RanksByTile[tile]);
        return ranked.Where(tile => answer.RanksByTile[tile] == best).ToArray();
    }
}
