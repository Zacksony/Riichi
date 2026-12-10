using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal partial class AnswerEditor : Window
{
    private static readonly string[] Grades = ["未评级", "S", "A", "B", "C", "D"];
    private readonly NotebookDocument _document;
    private readonly ProblemEntry _entry;
    private readonly Dictionary<Tile, ComboBox> _choices = [];

    internal AnswerEditor(NotebookDocument document, ProblemEntry entry)
    {
        _document = document;
        _entry = entry;
        InitializeComponent();
        HandText.Text = entry.HandText;
        Explanation.Text = entry.Answer?.DetailedExplanation ?? "";
        foreach (Tile tile in Notation.Discards(entry.Problem.Hand))
        {
            var cell = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 8) };
            cell.Children.Add(new TileFace(tile, 27));
            var choice = new ComboBox { ItemsSource = Grades, SelectedIndex = 0, Width = 94,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            if (entry.Answer is { } answer && answer.RanksByTile.TryGetValue(tile, out var rank))
                choice.SelectedItem = rank.ToString();
            AutomationProperties.SetName(choice, $"{Notation.TileName(tile)}的评级");
            _choices.Add(tile, choice);
            cell.Children.Add(choice);
            Choices.Children.Add(cell);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        // Keep any ranks stored by another producer for tiles outside this hand.
        var ranks = _entry.Answer?.RanksByTile.ToDictionary() ?? [];
        foreach (var (tile, choice) in _choices)
        {
            if (Enum.TryParse<DiscardRank>(choice.SelectedItem as string, out var rank))
                ranks[tile] = rank;
            else
                ranks.Remove(tile);
        }
        try
        {
            _document.SetAnswer(_entry.Problem, new(ranks, Explanation.Text));
            DialogResult = true;
        }
        catch (ArgumentException)
        {
            ErrorText.Text = "答案包含无法保存的字符，请检查解题说明。";
        }
    }
}
