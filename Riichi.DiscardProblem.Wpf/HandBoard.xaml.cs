using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal partial class HandBoard : UserControl
{
    private readonly List<(Tile Tile, Button Button)> _choices = [];
    internal event Action<Tile>? TileChosen;

    public HandBoard() => InitializeComponent();

    private void UpdateTileScale(object sender, SizeChangedEventArgs e)
    {
        var transform = ConcealedTiles.TransformToAncestor(ConcealedStrip);
        double scale = transform.TransformBounds(new Rect(0, 0, 1, 1)).Width;
        if (scale > 0)
            ConcealedTiles.SetValue(TileFace.ViewScaleProperty, scale);
    }

    internal void Display(HandDiscardProblem problem, bool interactive = false)
    {
        _choices.Clear();
        ConcealedTiles.Children.Clear();
        HandGroups.Children.Clear();
        HandGroups.Children.Add(ConcealedStrip);
        DoraTiles.Children.Clear();
        var state = problem.GlobalGameState;
        RoundText.Text = Notation.Round(state);
        StateText.Text = state.IsValid ? $"{Notation.Winds[(int)state.SeatWind]}家   ·   第 {state.TurnNumber} 巡   ·   {state.Honba} 本场" : "";
        var hand = problem.Hand;
        for (int i = 0; i < hand.ConcealedCount; i++)
        {
            if (i != hand.DrawnTileIndex)
                ConcealedTiles.Children.Add(Concealed(hand[i], interactive));
        }
        if (hand.DrawnTile is { } drawn)
        {
            var draw = new StackPanel { Orientation = Orientation.Horizontal };
            draw.Children.Add(Label("摸"));
            draw.Children.Add(Concealed(drawn, interactive));
            ConcealedTiles.Children.Add(draw);
        }
        for (int i = 0; i < hand.MeldCount; i++)
        {
            var meld = hand.GetMeld(i);
            string type = meld.Type switch
            {
                MeldType.Chi => "吃", MeldType.Pon => "碰", MeldType.Ankan => "暗杠",
                MeldType.Daiminkan => "大明杠", MeldType.Kakan => "加杠", _ => ""
            };
            var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 2, 0, 2), ToolTip = meld.ToString() };
            group.Children.Add(Label(type));
            for (int j = 0; j < meld.TileCount; j++)
            {
                if (j != meld.AddedTileIndex)
                    group.Children.Add(new TileFace(meld[j], 27));
            }
            if (meld.HasAddedTile)
            {
                group.Children.Add(Label("＋"));
                group.Children.Add(new TileFace(meld.AddedTile, 27));
            }
            HandGroups.Children.Add(group);
        }
        DoraTiles.Children.Add(Label("宝牌指示"));
        if (state.DoraIndicatorCount == 0)
            DoraTiles.Children.Add(Label("未记录"));
        for (int i = 0; i < state.DoraIndicatorCount; i++)
            DoraTiles.Children.Add(new TileFace(state.GetDoraIndicator(i), 22));
    }

    private TextBlock Label(string text) => new()
    {
        Text = text, FontSize = 12, Foreground = (Brush)FindResource("FeltText"),
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
    };

    private FrameworkElement Concealed(Tile tile, bool interactive)
    {
        var face = new TileFace(tile);
        if (!interactive)
        {
            face.Margin = new Thickness(0, 2, 0, 2);
            return face;
        }
        var button = new Button
        {
            Content = face, Padding = new Thickness(0, 1, 0, 1), BorderThickness = new Thickness(0, 2, 0, 2),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, ToolTip = face.ToolTip
        };
        AutomationProperties.SetName(button, $"切{Notation.TileName(tile)}（{tile}）");
        button.Click += (_, _) => TileChosen?.Invoke(tile);
        _choices.Add((tile, button));
        return button;
    }

    internal void MarkSelection(Tile selected)
    {
        var highlight = (Brush)FindResource("Focus");
        foreach (var (tile, button) in _choices)
            button.BorderBrush = tile == selected ? highlight : Brushes.Transparent;
    }
}
