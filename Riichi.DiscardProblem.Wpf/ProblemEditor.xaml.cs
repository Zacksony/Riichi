using System.Windows;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal partial class ProblemEditor : Window
{
    private readonly NotebookDocument _document;
    private readonly ProblemEntry? _entry;
    private bool _ready;
    internal HandDiscardProblem Draft { get; private set; }

    internal ProblemEditor(NotebookDocument document, string initialHand, ProblemEntry? entry = null)
    {
        _document = document;
        _entry = entry;
        InitializeComponent();
        RoundWind.ItemsSource = SeatWind.ItemsSource = Notation.Winds;
        RoundNumber.ItemsSource = new[] { 1, 2, 3, 4 };
        var state = entry?.Problem.GlobalGameState ?? Notation.Example.GlobalGameState;
        RoundWind.SelectedIndex = (int)state.RoundWind;
        SeatWind.SelectedIndex = (int)state.SeatWind;
        RoundNumber.SelectedIndex = state.RoundNumber - 1;
        Turn.Text = state.TurnNumber.ToString();
        Honba.Text = state.Honba.ToString();
        DoraInput.Text = string.Join(" ", Enumerable.Range(0, state.DoraIndicatorCount).Select(state.GetDoraIndicator));
        HandInput.Text = initialHand;
        Answer.LoadAnswer(entry?.Problem.Hand ?? default, entry?.Answer);
        if (entry is not null)
        {
            Title = "编辑题目";
            AddButton.Content = "保存修改";
        }
        _ready = true;
        ValidateDraft();
    }

    private void Input_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready)
            ValidateDraft();
    }

    private void Example_Click(object sender, RoutedEventArgs e) => HandInput.Text = Notation.ExampleHand;

    private void ValidateDraft()
    {
        var (draft, error) = Notation.ReadDraft(HandInput.Text, (Wind)RoundWind.SelectedIndex, (Wind)SeatWind.SelectedIndex,
            RoundNumber.SelectedIndex + 1, Turn.Text, Honba.Text, DoraInput.Text, _entry?.Problem.Hand ?? default);
        Draft = draft;
        bool empty = string.IsNullOrWhiteSpace(HandInput.Text);
        if (empty || !draft.Hand.IsEmpty)
        {
            Preview.Display(empty ? default : draft);
            Answer.ShowHand(draft.Hand);
            Preview.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            EmptyPreview.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (Preview.Visibility == Visibility.Visible)
        {
            error += " 当前显示上一次可解析的牌姿。";
        }
        if (error.Length == 0 && draft != _entry?.Problem && _document.Notebook.TryGetMetaData(draft, out _))
            error = "题库中已有相同手牌与局况。";
        AddButton.IsEnabled = error.Length == 0;
        PreviewHint.Text = empty ? $"输入手牌即可预览，例如 {Notation.ExampleHand}" : "等待完整的手牌记法";
        Feedback.Text = empty ? "" : error;
        Feedback.Visibility = Feedback.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!AddButton.IsEnabled)
            return;
        try
        {
            HandDiscardReferenceAnswer? answer = Answer.ReadAnswer();
            if (_entry?.Answer is null && answer.RanksByTile.Count == 0 && answer.DetailedExplanation.Length == 0)
                answer = null;
            bool saved = _entry is not null
                ? _document.TryUpdate(_entry.Problem, Draft, answer)
                : _document.TryAdd(Draft, answer);
            if (saved)
            {
                DialogResult = true;
                return;
            }
            Feedback.Text = "题目已不存在，或题库中已有相同手牌与局况。";
        }
        catch (ArgumentException)
        {
            Feedback.Text = "答案包含无法保存的字符，请检查解题说明。";
        }
        Feedback.Visibility = Visibility.Visible;
    }
}
