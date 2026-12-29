using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal static class Notation
{
    internal const string ExampleHand = "23456m345p678s77z;0m";
    internal static readonly HandDiscardProblem Example = new(
        GlobalGameState.Create([], Wind.East, Wind.East, 1, 1), Hand.Parse(ExampleHand, null));
    internal static readonly string[] Winds = ["东", "南", "西", "北"];

    internal static string Round(GlobalGameState state) => state.IsValid
        ? $"{Winds[(int)state.RoundWind]}{"一二三四"[state.RoundNumber - 1]}局"
        : "局况未记录";

    internal static string TileName(Tile tile)
    {
        if (tile.Type == TileType.Honor)
            return "东南西北白发中"[tile.Value - 1].ToString();
        string suit = tile.Type switch { TileType.Characters => "万", TileType.Circles => "筒", _ => "索" };
        return $"{(tile.IsRedDora ? "赤" : "")}{"一二三四五六七八九"[tile.Value - 1]}{suit}";
    }

    internal static IEnumerable<Tile> Discards(Hand hand) =>
        Enumerable.Range(0, hand.ConcealedCount).Select(i => hand[i]).Distinct();

    internal static IEnumerable<IGrouping<DiscardRank, Tile>> RankGroups(HandDiscardReferenceAnswer? answer, Hand hand, bool concealed = true) =>
        answer is null ? [] : answer.RanksByTile.Where(p => hand.ContainsConcealed(p.Key) == concealed)
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key).GroupBy(p => p.Value, p => p.Key);

    internal static (HandDiscardProblem Problem, string Error) ReadDraft(string handText, Wind round, Wind seat,
        int number, string turnText, string honbaText, string doraText, Hand originalHand = default)
    {
        if (!Hand.TryParse(handText, null, out var hand))
            return (default, "手牌记法无效。请检查花色、副露括号和摸牌分隔符。");
        if (hand.MeldCount > 0 && originalHand.MeldCount > 0)
            hand = PreserveMeldDetails(hand, originalHand);
        var draft = new HandDiscardProblem(default, hand);
        if (!int.TryParse(turnText, out int turn) || turn is < 0 or > 31)
            return (draft, "巡目须为 0 至 31 的整数。");
        if (!int.TryParse(honbaText, out int honba) || honba is < 0 or > 127)
            return (draft, "本场数须为 0 至 127 的整数。");
        Span<Tile> indicators = stackalloc Tile[GlobalGameState.MaxDoraIndicatorCount];
        if (!TryReadIndicators(doraText, indicators, out int count))
            return (draft, "请按翻开顺序输入最多 5 张宝牌指示牌，例如 3s 1m。");
        if (!GlobalGameState.TryCreate(indicators[..count], round, seat, number, turn, honba, out var state))
            return (draft, "局况或指示牌无效。请检查同牌张数与赤五数量。");
        draft = new(state, hand);
        if (!hand.IsCompleteSize)
            return (draft, $"当前为 {hand.EffectiveCount} 张有效牌，还差 {Hand.MaxEffectiveCount - hand.EffectiveCount} 张。每组副露计 3 张。");
        return (draft, draft.IsValid ? "" : "手牌与指示牌合计超出牌数上限。同种牌最多四张，每门最多一张赤五。");
    }

    private static Hand PreserveMeldDetails(Hand hand, Hand original)
    {
        // MPSZ omits the discarder and the called tile. Keep those details on surviving melds.
        Span<Meld> oldMelds = stackalloc Meld[original.MeldCount];
        Span<Meld> melds = stackalloc Meld[hand.MeldCount];
        original.CopyMeldsTo(oldMelds);
        hand.CopyMeldsTo(melds);
        foreach (ref var meld in melds)
        {
            string notation = meld.ToString();
            for (int i = 0; i < oldMelds.Length; i++)
            {
                if (oldMelds[i].ToString() == notation)
                {
                    meld = oldMelds[i];
                    oldMelds[i] = default;
                    break;
                }
            }
        }
        return hand.WithMelds(melds);
    }

    private static bool TryReadIndicators(string text, Span<Tile> tiles, out int count)
    {
        string compact = text.Replace(" ", "");
        count = 0;
        int start = 0;
        while (start < compact.Length)
        {
            int end = start;
            while (end < compact.Length && char.IsAsciiDigit(compact[end]))
                end++;
            if (end == start || end == compact.Length || end - start > tiles.Length - count
                || !TileType.TryParse(compact[end], out var suit))
                return false;
            foreach (char digit in compact.AsSpan(start, end - start))
            {
                bool red = digit == '0';
                if (!Tile.TryCreate(suit, red ? 5 : digit - '0', red, out tiles[count]))
                    return false;
                count++;
            }
            start = end + 1;
        }
        return true;
    }
}
