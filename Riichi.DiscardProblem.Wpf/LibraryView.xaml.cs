using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Riichi.DiscardProblem.Wpf;

internal partial class LibraryView : UserControl
{
    private NotebookDocument? _document;
    private ProblemEntry[] _entries = [];
    private int _wheelRemainder;
    internal event Action<HandDiscardProblem?, HandDiscardProblem?>? NotebookEdited;

    public LibraryView() => InitializeComponent();

    internal void SetDocument(NotebookDocument document)
    {
        _document = document;
        Search.Clear();
        Filter.SelectedIndex = 0;
        Refresh();
    }

    internal void Refresh(HandDiscardProblem? preferred = null)
    {
        if (_document is null)
            return;
        _entries = _document.Entries();
        Totals.Text = $"共 {_entries.Length} 题     ·     可练习 {_entries.Count(q => q.CanPractice)} 题     ·     做错过 {_entries.Count(q => q.Metadata.MistakeCount > 0)} 题";
        ApplyFilter(preferred);
    }

    private void ApplyFilter(HandDiscardProblem? preferred = null)
    {
        preferred ??= (ProblemList.SelectedItem as ProblemEntry)?.Problem;
        string query = Search.Text.Replace(" ", "").Trim();
        var shown = _entries.Where(q =>
            (Filter.SelectedIndex switch { 1 => q.CanPractice, 2 => q.Problem.IsValid && !q.CanPractice, 3 => q.Metadata.MistakeCount > 0, _ => true })
            && (q.HandText.Replace(" ", "").Contains(query, StringComparison.OrdinalIgnoreCase)
                || q.Round.Contains(query) || (q.Problem.GlobalGameState.IsValid
                    && (Notation.Winds[(int)q.Problem.GlobalGameState.SeatWind] + "家").Contains(query)))).ToArray();
        _wheelRemainder = 0;
        ProblemList.ItemsSource = shown;
        ProblemList.SelectedItem = shown.FirstOrDefault(q => q.Problem == preferred) ?? shown.FirstOrDefault();
        if (ProblemList.SelectedItem is { } selected)
            ProblemList.ScrollIntoView(selected);
        EmptyList.Visibility = shown.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyListText.Text = _entries.Length == 0 ? "还没有题目。可录入手牌，或打开已有的错题本。" : "没有符合条件的题目。";
        ClearButton.Visibility = _entries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        DisplaySelected();
    }

    private void DisplaySelected()
    {
        var entry = ProblemList.SelectedItem as ProblemEntry;
        bool sample = entry is null && _entries.Length == 0;
        Details.Visibility = sample || entry is not null ? Visibility.Visible : Visibility.Collapsed;
        if (!sample && entry is null)
            return;
        ExampleActions.Visibility = sample ? Visibility.Visible : Visibility.Collapsed;
        EditProblem.Visibility = sample ? Visibility.Collapsed : Visibility.Visible;
        AnswerCard.Visibility = HistoryPanel.Visibility = sample ? Visibility.Collapsed : Visibility.Visible;
        var problem = entry?.Problem ?? Notation.Example;
        DetailTitle.Text = sample ? "示例牌姿" : "题目详情";
        Board.Display(problem);
        HandText.Text = problem.Hand.ToString();
        if (entry is null)
            return;
        EditAnswer.IsEnabled = problem.IsValid;
        RankText.Inlines.Clear();
        string ranks = RankText.AppendRanks(Notation.RankGroups(entry.Answer, problem.Hand));
        string note = ranks.Length == 0 ? "尚未设置切牌评级" : "";
        string hint = !problem.IsValid ? "此题的手牌或局况不满足何切条件，已从刷题中跳过。"
            : !entry.CanPractice ? "给至少一种可切牌评级后即可练习。" : "";
        if (hint.Length > 0)
            note += "  ·  " + hint;
        var unavailable = Notation.RankGroups(entry.Answer, problem.Hand, concealed: false).ToArray();
        if (unavailable.Length > 0)
            note += "\n不可切牌的评级（练习时忽略）  ";
        if (note.Length > 0)
            RankText.Inlines.Add(note);
        string unavailableRanks = RankText.AppendRanks(unavailable);
        AutomationProperties.SetName(RankText, ranks + note + unavailableRanks);

        string explanation = entry.Answer?.DetailedExplanation ?? "";
        Explanation.SetTileText(explanation);
        Explanation.Visibility = explanation.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        History.Text = $"{entry.History}     ·     录入 {entry.Metadata.CreateTimeUtc.ToLocalTime():yyyy-MM-dd}";
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (_document is not null)
            ApplyFilter();
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e) => DisplaySelected();

    private void ProblemList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var command = e.Delta < 0 ? ScrollBar.LineDownCommand : ScrollBar.LineUpCommand;
        if (e.OriginalSource is not IInputElement target || !command.CanExecute(null, target))
            return;

        e.Handled = true;
        // A partial turn in the previous direction should not consume the first notch after a reversal.
        if (Math.Sign(e.Delta) != Math.Sign(_wheelRemainder))
            _wheelRemainder = 0;
        _wheelRemainder += e.Delta;
        int steps = Math.Abs(_wheelRemainder / Mouse.MouseWheelDeltaForOneLine);
        _wheelRemainder %= Mouse.MouseWheelDeltaForOneLine;
        for (int i = 0; i < steps; i++)
            command.Execute(null, target);
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Filter.SelectedIndex = 0;
    }

    private void Add_Click(object sender, RoutedEventArgs e) => Add("");
    private void Example_Click(object sender, RoutedEventArgs e) => Add(Notation.ExampleHand);

    internal void Add(string initialHand) => ShowProblemEditor(initialHand);

    private void EditProblem_Click(object sender, RoutedEventArgs e)
    {
        if (ProblemList.SelectedItem is ProblemEntry entry)
            ShowProblemEditor(entry.HandText, entry);
    }

    private void ShowProblemEditor(string initialHand, ProblemEntry? entry = null)
    {
        if (_document is null)
            return;
        var editor = new ProblemEditor(_document, initialHand, entry) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() == true)
        {
            if (entry is null)
            {
                Search.Clear();
                Filter.SelectedIndex = 0;
            }
            Refresh(editor.Draft);
            NotebookEdited?.Invoke(entry?.Problem, editor.Draft);
        }
    }

    private void EditAnswer_Click(object sender, RoutedEventArgs e)
    {
        if (_document is not null && ProblemList.SelectedItem is ProblemEntry entry
            && new AnswerEditor(_document, entry) { Owner = Window.GetWindow(this) }.ShowDialog() == true)
        {
            Refresh(entry.Problem);
            NotebookEdited?.Invoke(entry.Problem, entry.Problem);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_document is null || ProblemList.SelectedItem is not ProblemEntry entry)
            return;
        if (MessageBox.Show(Window.GetWindow(this), $"删除这道题及其参考答案和练习记录？\n\n{entry.HandText}",
            "删除题目", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes
            && _document.Remove(entry.Problem))
        {
            Refresh();
            NotebookEdited?.Invoke(entry.Problem, null);
        }
    }
}
