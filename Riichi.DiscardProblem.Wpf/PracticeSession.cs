using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal sealed class PracticeSession
{
    private readonly NotebookDocument _document;
    private readonly List<ProblemEntry> _questions;
    internal int Index { get; private set; }
    internal int Total => _questions.Count;
    internal int AnsweredCount => Index + (Submitted.HasValue ? 1 : 0);
    internal int CorrectCount { get; private set; }
    internal ProblemEntry? Current => Index < Total ? _questions[Index] : null;
    internal Tile? Submitted { get; private set; }

    internal PracticeSession(NotebookDocument document, bool mistakesOnly)
    {
        _document = document;
        _questions = document.Entries().Where(q => q.CanPractice && (!mistakesOnly || q.Metadata.MistakeCount > 0)).Shuffle().ToList();
    }

    internal void RefreshPending(ProblemEntry[] entries, HandDiscardProblem? original = null, HandDiscardProblem? replacement = null)
    {
        var available = entries.Where(q => q.CanPractice).ToDictionary(q => q.Problem);
        for (int i = Total - 1; i >= AnsweredCount; i--)
        {
            var key = _questions[i].Problem;
            if (key == original && replacement.HasValue)
                key = replacement.Value;
            if (available.TryGetValue(key, out var updated))
                _questions[i] = updated;
            else
                _questions.RemoveAt(i);
        }
    }

    internal bool Submit(Tile discard)
    {
        if (Submitted.HasValue || Current is not { } entry || !entry.Problem.Hand.ContainsConcealed(discard))
            return false;
        bool correct = entry.BestDiscards.Contains(discard);
        if (!_document.RecordAttempt(entry.Problem, correct))
            return false;
        Submitted = discard;
        if (correct)
            CorrectCount++;
        return true;
    }

    internal void Advance()
    {
        if (Submitted.HasValue)
        {
            Index++;
            Submitted = null;
        }
    }
}
