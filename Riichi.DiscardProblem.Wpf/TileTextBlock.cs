using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal sealed partial class TileTextBlock : TextBlock
{
    // Match complete MPSZ tokens in prose, including adjacent groups such as 23m05p.
    [GeneratedRegex(@"(?<![A-Za-z0-9_])(?<group>[0-9]+[mps]|[1-7]+z)+(?![A-Za-z0-9_])")]
    private static partial Regex TileGroups();

    internal void SetTileText(string text)
    {
        AutomationProperties.SetName(this, text);
        Inlines.Clear();
        int start = 0;
        foreach (Match match in TileGroups().Matches(text))
        {
            if (match.Index > start)
                Inlines.Add(new Run(text[start..match.Index]));
            foreach (Capture group in match.Groups["group"].Captures)
            {
                var notation = group.ValueSpan;
                foreach (char digit in notation[..^1])
                {
                    var tile = Tile.Parse([digit, notation[^1]], null);
                    AddTile(tile);
                }
            }
            start = match.Index + match.Length;
        }
        if (start < text.Length)
            Inlines.Add(new Run(text[start..]));
    }

    internal string AppendRanks(IEnumerable<IGrouping<DiscardRank, Tile>> groups)
    {
        var descriptions = new List<string>();
        foreach (var group in groups)
        {
            if (descriptions.Count > 0)
                Inlines.Add("     ");
            var label = new Run(group.Key.ToString());
            label.SetResourceReference(TextElement.ForegroundProperty, group.Key == DiscardRank.S ? "Green" : $"Rank{group.Key}");
            Inlines.Add(label);

            string codes = string.Join("  ", group);
            descriptions.Add($"{group.Key}  {codes}");
            foreach (Tile tile in group)
            {
                Inlines.Add("  ");
                AddTile(tile);
            }
        }
        return string.Join("     ", descriptions);
    }

    private void AddTile(Tile tile) =>
        Inlines.Add(new InlineUIContainer(new TileFace(tile, 24)) { BaselineAlignment = BaselineAlignment.Center });
}
