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
        Preview.Visibility = draft.Hand.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        EmptyPreview.Visibility = draft.Hand.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (!draft.Hand.IsEmpty)
            Preview.Display(draft);
        if (error.Length == 0 && _document.Notebook.TryGetMetaData(draft, out _))
            error = "题库中已有相同手牌与局况。";
        AddButton.IsEnabled = error.Length == 0;
        bool empty = string.IsNullOrWhiteSpace(HandInput.Text);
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
