using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal partial class PracticeView : UserControl
{
    private NotebookDocument? _document;
    private PracticeSession? _session;
    private Tile? _selected;
    private int _available, _mistakes;
    internal event Action? AttemptRecorded;
    internal event Action? LibraryRequested;

    public PracticeView()
    {
        InitializeComponent();
        Board.TileChosen += SelectDiscard;
    }

    internal void SetDocument(NotebookDocument document)
    {
        _document = document;
        _session = null;
        _selected = null;
        Setup.Visibility = Visibility.Visible;
        Summary.Visibility = Question.Visibility = Visibility.Collapsed;
        AllMode.IsChecked = true;
        Subtitle.Text = "每轮随机出题，每题出现一次。";
        RefreshLibrary();
    }

    internal void RefreshLibrary(HandDiscardProblem? original = null, HandDiscardProblem? replacement = null)
    {
        if (_document is null)
            return;
        var entries = _document.Entries();
        _available = entries.Count(q => q.CanPractice);
        _mistakes = entries.Count(q => q.CanPractice && q.Metadata.MistakeCount > 0);
        AllMode.Content = $"全部可练题目（{_available}）";
        MistakesMode.Content = $"只练做错过的题（{_mistakes}）";
        UpdateScope();
        if (Question.Visibility == Visibility.Visible && _session is not null)
        {
            _session.RefreshPending(entries, original, replacement);
            if (_session.Current is null)
                ShowSummary();
            else if (!_session.Submitted.HasValue)
                ShowQuestion();
            else
                UpdatePosition();
        }
    }

    private void Scope_Changed(object sender, RoutedEventArgs e)
    {
        if (_document is not null)
            UpdateScope();
    }

    private void UpdateScope()
    {
        bool mistakesOnly = MistakesMode.IsChecked == true;
        Start.IsEnabled = (mistakesOnly ? _mistakes : _available) > 0;
        ScopeHint.Text = _available == 0 ? "当前没有可练题目。请在题库中录入手牌，并为至少一种可切牌设置评级。"
            : mistakesOnly && _mistakes == 0 ? "当前没有做错过的可练题目。"
            : "选择门内牌或摸牌作答。切出参考答案中评级最高的可切牌即为正确，并列均可。";
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_document is null || !Start.IsEnabled)
            return;
        _session = new(_document, MistakesMode.IsChecked == true);
        ShowQuestion();
    }

    private void ShowQuestion()
    {
        if (_session?.Current is not { } entry)
            return;
        _selected = null;
        Setup.Visibility = Summary.Visibility = Feedback.Visibility = Next.Visibility = Visibility.Collapsed;
        Question.Visibility = Submit.Visibility = Visibility.Visible;
        UpdatePosition();
        Board.Display(entry.Problem, interactive: true);
        Prompt.Text = "这一手切哪张？";
        Prompt.Foreground = (Brush)FindResource("Ink");
        ChoiceText.SetTileText("点击手牌选择要切的牌，再确认作答。");
        Submit.IsEnabled = false;
    }

    private void SelectDiscard(Tile tile)
    {
        if (_session?.Current is null || _session.Submitted.HasValue)
            return;
        _selected = tile;
        ChoiceText.SetTileText($"已选  {tile}");
        Submit.IsEnabled = true;
    }

    private void Submit_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } tile || _session?.Current is not { } entry || !_session.Submit(tile))
            return;
        bool correct = entry.BestDiscards.Contains(tile);
        Board.Display(entry.Problem);
        Prompt.Text = correct ? "回答正确" : "回答错误";
        Prompt.Foreground = (Brush)FindResource(correct ? "Green" : "Alert");
        ChoiceText.SetTileText($"你的切牌  {tile}");
        Ranks.Inlines.Clear();
        string ranks = Ranks.AppendRanks(Notation.RankGroups(entry.Answer, entry.Problem.Hand));
        AutomationProperties.SetName(Ranks, ranks);
        string explanation = entry.Answer!.DetailedExplanation;
        Explanation.SetTileText(explanation);
        Explanation.Visibility = explanation.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Feedback.Visibility = Next.Visibility = Visibility.Visible;
        Submit.Visibility = Visibility.Collapsed;
        Next.Focus();
        AttemptRecorded?.Invoke();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_session?.Submitted is null)
            return;
        _session.Advance();
        if (_session.Current is not null)
            ShowQuestion();
        else
            ShowSummary();
    }

    private void UpdatePosition()
    {
        if (_session is null)
            return;
        Subtitle.Text = $"第 {_session.Index + 1} / {_session.Total} 题";
        Next.Content = _session.Index + 1 == _session.Total ? "查看结果" : "下一题";
    }

    private void Finish_Click(object sender, RoutedEventArgs e) => ShowSummary();

    private void ShowSummary()
    {
        if (_session is null)
            return;
        Question.Visibility = Visibility.Collapsed;
        Summary.Visibility = Visibility.Visible;
        Subtitle.Text = $"已答 {_session.AnsweredCount} / {_session.Total} 题";
        Result.Text = $"答对 {_session.CorrectCount} 题     ·     答错 {_session.AnsweredCount - _session.CorrectCount} 题";
    }

    private void Again_Click(object sender, RoutedEventArgs e)
    {
        if (_document is not null)
            SetDocument(_document);
    }

    private void Library_Click(object sender, RoutedEventArgs e) => LibraryRequested?.Invoke();
}
