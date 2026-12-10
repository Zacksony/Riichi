using System.Windows;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal partial class ProblemEditor : Window
{
    private readonly NotebookDocument _document;
    private bool _ready;
    internal HandDiscardProblem Draft { get; private set; }

    internal ProblemEditor(NotebookDocument document, string initialHand)
    {
        _document = document;
        InitializeComponent();
        RoundWind.ItemsSource = SeatWind.ItemsSource = Notation.Winds;
        RoundNumber.ItemsSource = new[] { 1, 2, 3, 4 };
        RoundWind.SelectedIndex = SeatWind.SelectedIndex = RoundNumber.SelectedIndex = 0;
        HandInput.Text = initialHand;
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
            RoundNumber.SelectedIndex + 1, Turn.Text, Honba.Text, DoraInput.Text);
        Draft = draft;
        bool empty = string.IsNullOrWhiteSpace(HandInput.Text);
        if (empty || !draft.Hand.IsEmpty)
        {
            Preview.Display(empty ? default : draft);
            Preview.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            EmptyPreview.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (Preview.Visibility == Visibility.Visible)
        {
            error += " 当前显示上一次可解析的牌姿。";
        }
        if (error.Length == 0 && _document.Notebook.TryGetMetaData(draft, out _))
            error = "题库中已有相同手牌与局况。";
        AddButton.IsEnabled = error.Length == 0;
        PreviewHint.Text = empty ? $"输入手牌即可预览，例如 {Notation.ExampleHand}" : "等待完整的手牌记法";
        Feedback.Text = empty ? "" : error;
        Feedback.Visibility = Feedback.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (AddButton.IsEnabled && _document.TryAdd(Draft))
            DialogResult = true;
        else
            ValidateDraft();
    }
}
