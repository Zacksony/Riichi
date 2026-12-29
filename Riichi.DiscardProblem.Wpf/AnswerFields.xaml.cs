using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal partial class AnswerFields : UserControl
{
    private static readonly string[] Grades = ["未评级", "S", "A", "B", "C", "D"];
    private Dictionary<Tile, DiscardRank> _ranks = [];
    private HashSet<Tile> _externalTiles = [];
    private Hand _hand;

    public AnswerFields() => InitializeComponent();

    internal void LoadAnswer(Hand hand, HandDiscardReferenceAnswer? answer)
    {
        _ranks = answer?.RanksByTile.ToDictionary() ?? [];
        // Imported notebooks may also rank tiles outside the original hand.
        _externalTiles = _ranks.Keys.Where(tile => !hand.ContainsConcealed(tile)).ToHashSet();
        Explanation.Text = answer?.DetailedExplanation ?? "";
        _hand = default;
        Choices.Children.Clear();
        ShowHand(hand);
    }

    internal void ShowHand(Hand hand)
    {
        if (_hand == hand)
            return;
        _hand = hand;
        Choices.Children.Clear();
        foreach (Tile tile in Notation.Discards(hand))
        {
            var cell = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 8) };
            cell.Children.Add(new TileFace(tile, 27));
            var choice = new ComboBox { ItemsSource = Grades, Width = 94, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0), SelectedItem = _ranks.TryGetValue(tile, out var rank) ? rank.ToString() : Grades[0] };
            AutomationProperties.SetName(choice, $"{Notation.TileName(tile)}的评级");
            choice.SelectionChanged += (_, _) =>
            {
                if (Enum.TryParse<DiscardRank>(choice.SelectedItem as string, out var selected))
                    _ranks[tile] = selected;
                else
                    _ranks.Remove(tile);
            };
            cell.Children.Add(choice);
            Choices.Children.Add(cell);
        }
    }

    internal HandDiscardReferenceAnswer ReadAnswer()
    {
        var ranks = _ranks.Where(pair => _hand.ContainsConcealed(pair.Key) || _externalTiles.Contains(pair.Key)).ToDictionary();
        return new(ranks, Explanation.Text);
    }
}
