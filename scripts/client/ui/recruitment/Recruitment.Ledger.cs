using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace Xianxia.Client.UI;

public partial class Recruitment
{
    private IReadOnlyList<TalentStock> inventory = [];
    private Dictionary<TraitDefine, TalentBonusStock> bonuses = [];
    private string[] categories = [];

    private static string CategoryName(string key) => key switch
    {
        "single_stat" => "单项资质", "negative_stat" => "先天不足", "multi_stat" => "兼长",
        "trade_off" => "偏才", "element_affinity" => "五行禀赋", "extra_stat" => "独门本事",
        "destiny" => "命格", "quirk" => "奇人异事", "common_card" => "自通招式",
        "spirit_root" => "灵根", "physique" => "体质",
        "special_card" => "独门秘术", "stat_card" => "身法兼修", _ => key
    };

    private void SetupLedger()
    {
        GetNode<Button>("%OpenLedger").Pressed += OpenLedger;
        GetNode<Button>("%CloseLedger").Pressed += CloseLedger;
        var filter = GetNode<OptionButton>("%Rarity");
        filter.AddItem("全部颜色");
        foreach (string color in Ranks.Skip(1)) filter.AddItem(color + "色");
        filter.AddItem(Ranks[0]);
        filter.ItemSelected += _ => FilterLedger();
        GetNode<OptionButton>("%Category").ItemSelected += _ => FilterLedger();
        var school = GetNode<OptionButton>("%School");
        foreach (string title in new[] { "全部倾向", "水行", "剑道" }) school.AddItem(title);
        school.ItemSelected += _ => FilterLedger();
        var titles = GetNode<GridContainer>("%ColumnTitles");
        foreach (string header in new[] { "先天禀赋", "大池总量", "大池可用", "本代初领", "仙苗待选", "修士持有" })
            Write(titles, header, Subtle, 16).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        GetNode<LineEdit>("%Search").TextChanged += _ => FilterLedger();
        GetNode<Button>("%NextEra").Pressed += () => Ask("ConfirmEra",
            "推进至下一代？\n未入门的仙苗将离榜，门下弟子继续留在世间。", "推进年代", AdvanceEra);
        GetNode<Button>("%ResetWorld").Pressed += () =>
        {
            string seedText = GetNode<LineEdit>("%Seed").Text;
            if (!int.TryParse(seedText, out int seed))
            {
                GetNode<Label>("%Heading").Text = "世界种子须为 32 位整数";
                return;
            }
            Ask("ConfirmReset", $"以种子 {seed} 重建测试世界？\n当前地图、弟子和名册将被替换。",
                "重置世界", () => ResetRequested?.Invoke(seed));
        };
    }

    private void OpenLedger()
    {
        DetailTips.ClearPinnedCards(this);
        GetNode<Control>("Bounds").ProcessMode = ProcessModeEnum.Disabled;
        GetNode<Control>("%Overlay").Show();
        GetNode<Control>("%Ledger").Show();
        GetNode<Label>("%Heading").Text = $"天道簿   ·   {Pool.EraName}   {WorldTime.CurrentDate.Year} 年";
        // 同一 ID 合为一行。时代专属词条也要入簿，它的大池各项均为零。
        bonuses = Pool.BonusStock.ToDictionary(row => row.Trait);
        var exclusive = bonuses.Keys.Where(t => t.WorldCount == 0).Select(t => new TalentStock(t, 0, 0, 0, 0, 0));
        inventory = Pool.Stock.Concat(exclusive).OrderByDescending(row => bonuses.ContainsKey(row.Trait))
            .ThenByDescending(row => Rarity(row.Trait)).ThenBy(row => row.Trait.ID).ToArray();
        string legend = bonuses.Count > 0 ? "    后三列按「大池 + 时代加赠」分列，持有含历代修士。" : "";
        GetNode<Label>("%LedgerSummary").Text = $"{Pool.EraDescription}    当前待选 {Pool.Candidates.Count} 人。{legend}";
        var types = GetNode<OptionButton>("%Category");
        types.Clear();
        types.AddItem("全部类型");
        categories = inventory.Select(x => x.Trait.Category).Distinct().OrderBy(id => id).ToArray();
        foreach (var category in categories)
            types.AddItem($"{CategoryName(category)}   {inventory.Where(x => x.Trait.Category == category).Sum(Allocated)} 份");
        types.Select(0);
        GetNode<LineEdit>("%Seed").Text = Pool.Seed.ToString();
        GetNode<Button>("%CloseLedger").GrabFocus();
        FilterLedger();
    }

    private int Allocated(TalentStock row) => row.Allocated + (bonuses.GetValueOrDefault(row.Trait)?.Allocated ?? 0);

    private void FilterLedger()
    {
        var grid = GetNode<GridContainer>("%StockTable");
        ClearList(grid);
        var filter = GetNode<OptionButton>("%Rarity").Selected;
        int category = GetNode<OptionButton>("%Category").Selected;
        string? tag = GetNode<OptionButton>("%School").Selected switch { 1 => "Water", 2 => "Sword", _ => null };
        var query = GetNode<LineEdit>("%Search").Text.Trim();
        int[] allocations = new int[Ranks.Length];
        int pendingCount = 0;
        void Amount(int normal, int? bonus = null)
        {
            string text = bonus.HasValue ? $"{normal} + {bonus}" : normal.ToString();
            var color = bonus > 0 ? new Color("965023") : normal > 0 ? Ink : Subtle;
            Write(grid, text, color, 16).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        }
        foreach (var row in inventory)
        {
            int rank = Rarity(row.Trait);
            if (filter > 0 && (filter == Ranks.Length ? 0 : filter) != rank) continue;
            if (tag != null && !row.Trait.Tags.Contains(tag)) continue;
            if (category > 0 && row.Trait.Category != categories[category - 1]) continue;
            if (!row.Trait.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !row.Trait.ID.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            var bonus = bonuses.GetValueOrDefault(row.Trait);
            allocations[rank] += Allocated(row);
            pendingCount += row.Pending + (bonus?.Pending ?? 0);
            var name = Write(grid, $"{Ranks[rank]}  {row.Trait.DisplayName}", new Color(DarkInks[rank]), 16, true);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.MouseFilter = MouseFilterEnum.Pass;
            DetailTips.BindTrait(name, row.Trait);
            Amount(row.Total);
            Amount(row.Available);
            Amount(row.Allocated, bonus?.Allocated);
            Amount(row.Pending, bonus?.Pending);
            Amount(row.Recruited, bonus?.Recruited);
        }
        var colors = Enumerable.Range(0, Ranks.Length).Where(rank => rank > 0 || allocations[rank] > 0)
            .Select(rank => $"{Ranks[rank]} {allocations[rank]}");
        string scope = filter > 0 || category > 0 || tag != null || query.Length > 0
            ? $"筛选命中 {allocations.Sum()} 份    " : "";
        int requested = bonuses.Values.Sum(row => row.Requested);
        string extra = requested > 0 ? $"（含时代加赠 {bonuses.Values.Sum(row => row.Allocated)}/{requested} 份）" : "";
        GetNode<Label>("%Allocation").Text = $"本代小池共领 {inventory.Sum(Allocated)} 份{extra}    {scope}现余 {pendingCount} 份      " +
            string.Join("    ", colors);
        if (grid.GetChildCount() == 0) Write(grid, "没有匹配的词条", Subtle, 16, true);
        GetNode<ScrollContainer>("%StockScroll").ScrollVertical = 0;
    }

    private void CloseLedger()
    {
        GetNode<Control>("%Overlay").Hide();
        GetNode<Control>("Bounds").ProcessMode = ProcessModeEnum.Inherit;
    }

    private void AdvanceEra()
    {
        // 走同一个世界的逐周结算，故障时保留已提交的周数，绝不直接改年号。
        int remaining = EraMgr.Instance.WeeksUntilNextEra;
        try
        {
            for (long week = 0; week < remaining; week++)
            {
                var result = WorldMgr.AdvanceWeek();
                if (!result.Complete) throw new InvalidOperationException(result.Error);
            }
            Open(reset: true);
        }
        catch (Exception error)
        {
            GetNode<Label>("%LedgerSummary").Text = $"推进停在 {WorldTime.CurrentDate}。{error.Message.Split('\n')[0]}";
        }
    }
}
