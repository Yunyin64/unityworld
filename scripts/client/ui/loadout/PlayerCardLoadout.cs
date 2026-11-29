using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>由宿主打开的角色配装窗口。</summary>
public partial class PlayerCardLoadout : Control
{
    internal const int ShelfWidth = 8;
    private static readonly PlayerLoadoutCategory[] LibraryFilters =
        [PlayerLoadoutCategory.All, PlayerLoadoutCategory.Technique, PlayerLoadoutCategory.Spell];
    private static readonly PlayerLoadoutCategory[] BagFilters =
        [PlayerLoadoutCategory.All, PlayerLoadoutCategory.Material, PlayerLoadoutCategory.SpiritStone,
            PlayerLoadoutCategory.Artifact, PlayerLoadoutCategory.Item];
    private const string Instructions = "悬停看详情 · 左键固定 · 拖动摆放 · 右键取下";
    // TODO：接正式存档时确定两侧排序与备战坐标的保存位置。目前只随本次会话中的角色保留。
    private static readonly ConditionalWeakTable<Npc, PlayerLoadoutPositions> PositionsByActor = new();

    private Npc? actor;
    private PlayerLoadoutView? snapshot;
    private PlayerLoadoutPositions positions = null!;
    private readonly HashSet<int> knownCards = new();
    private readonly HashSet<int> knownEquipment = new();
    private ObserverArtCatalog art = null!;
    private PlayerLoadoutGrid library = null!, board = null!, bag = null!;
    private ScrollContainer libraryScroll = null!, bagScroll = null!;
    private TabBar libraryTabs = null!, bagTabs = null!;
    private Label notice = null!;

    /// <summary>配装关闭后通知宿主。</summary>
    public event Action? Closed;

    internal PlayerLoadoutView? View => snapshot;

    /// <summary>载入一个已有的世界角色。</summary>
    public void Open(Npc character)
    {
        if (character == null) throw new ArgumentNullException(nameof(character));
        ClearDetails();
        actor = character;
        positions = PositionsByActor.GetValue(character, _ => new PlayerLoadoutPositions());
        if (!IsNodeReady()) return;
        Show();
        Refresh();
        notice.Text = Instructions;
    }

    /// <summary>关闭窗口并回收详情。</summary>
    public void Close()
    {
        if (actor == null) return;
        ClearDetails();
        actor = null;
        snapshot = null;
        Hide();
        Closed?.Invoke();
    }

    public override void _Ready()
    {
        art = new ObserverArtCatalog();
        library = GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        board = GetNode<PlayerLoadoutGrid>("%BoardGrid");
        bag = GetNode<PlayerLoadoutGrid>("%BagGrid");
        libraryScroll = (ScrollContainer)library.GetParent();
        bagScroll = (ScrollContainer)bag.GetParent();
        notice = GetNode<Label>("%Notice");
        libraryTabs = GetNode<TabBar>("%LibraryTabs");
        bagTabs = GetNode<TabBar>("%BagTabs");
        ConfigureTabs(libraryTabs, LibraryFilters);
        ConfigureTabs(bagTabs, BagFilters);
        library.Configure(this, "library");
        board.Configure(this, "board");
        bag.Configure(this, "bag");
        Resized += FitLayout;
        libraryScroll.Resized += FitLayout;
        bagScroll.Resized += FitLayout;
        FitLayout();
        GetNode<Button>("%CloseButton").Pressed += Close;
        if (actor != null) Refresh();
        else Hide();
    }

    private void FitLayout()
    {
        // 两侧卡栏按八列六行定可见高度，更多卡仍可滚动。
        float shelfCap = Math.Max(36, Size.Y * .93f - 250);
        foreach (var shelf in new[] { libraryScroll, bagScroll })
        {
            var minimum = new Vector2(0, Math.Min(shelf.Size.X * (6f / ShelfWidth), shelfCap));
            if (!shelf.CustomMinimumSize.IsEqualApprox(minimum)) shelf.CustomMinimumSize = minimum;
        }
        var stats = GetNode<VBoxContainer>("%StatsBlock");
        stats.AddThemeConstantOverride("separation", Mathf.Clamp(Mathf.RoundToInt(Size.Y * .015f), 7, 16));
        board.CustomMinimumSize = new(0, Mathf.Clamp(Size.Y - 480, 90, 230));
    }

    public override void _ExitTree() => ClearDetails();

    public override void _Process(double delta)
    {
        if (actor == null || !IsVisibleInTree()) return;
        if (NpcMgr.Instance?.GetById(actor.Id) != actor)
        {
            Close();
            return;
        }
        // 外部获得或失去卡时，更新已打开的窗口与固定详情。
        if (!knownCards.SetEquals(actor.GetAllCardIds()) ||
            !knownEquipment.SetEquals(NpcMgr.Instance.CardSystem.GetData(actor.Id).EquippedFaBao)) Refresh();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (IsVisibleInTree() && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void ConfigureTabs(TabBar bar, IEnumerable<PlayerLoadoutCategory> filters)
    {
        foreach (var filter in filters) bar.AddTab(PlayerLoadoutView.CategoryLabel(filter));
        bar.TabChanged += _ =>
        {
            DetailTips.Hide(library);
            DetailTips.Hide(bag);
            Refresh();
        };
    }

    private void Refresh(IReadOnlySet<int>? returning = null)
    {
        if (actor == null || board == null) return;
        DetailTips.Hide(library);
        DetailTips.Hide(board);
        DetailTips.Hide(bag);
        snapshot = PlayerLoadoutView.Read(actor, positions, returning);
        var cards = snapshot.Cards;
        foreach (int missing in knownCards.Except(cards.Where(card => !card.IsEquipmentForm || card.HasEquippedParent)
                     .Select(card => card.Id)).ToArray())
            DetailTips.ClosePinnedCard(this, TipKey(missing));
        knownCards.Clear();
        knownEquipment.Clear();
        knownEquipment.UnionWith(NpcMgr.Instance.CardSystem.GetData(actor.Id).EquippedFaBao);
        foreach (var card in cards)
        {
            knownCards.Add(card.Id);
            if (card.IsEquipmentForm && !card.HasEquippedParent) continue;
            DetailTips.UpdatePinnedCard(this, TipKey(card.Id), card.Name, Describe(card), TextureFor(card));
        }

        var abstractCards = cards.Where(card => !card.IsPhysical && !card.IsEquipmentForm).ToArray();
        var physicalCards = cards.Where(card => card.IsPhysical && card.ShelfPosition.HasValue).ToArray();
        library.SetShelf(abstractCards, LibraryFilters[libraryTabs.CurrentTab]);
        bag.SetShelf(physicalCards, BagFilters[bagTabs.CurrentTab]);
        board.SetBoard(snapshot);
        GetNode<Label>("%LibrarySize").Text = $"{ShelfWidth}×{library.Rows}";
        GetNode<Label>("%BagSize").Text = $"{ShelfWidth}×{bag.Rows}";
        GetNode<Label>("%CharacterName").Text = actor.GetName();
        GetNode<Label>("%BoardLegend").Text = snapshot.MainCardId.HasValue
            ? $"实线  功法区    ·    虚线  备战区    ·    {snapshot.BoardWidth}×{snapshot.BoardHeight}"
            : "将一门功法拖入丹田";
        GetNode<PlayerLoadoutAttributes>("%Attributes").ShowCharacter(actor, snapshot);
    }

    internal Texture2D? TextureFor(PlayerLoadoutCardView card) => art.Card(card.DefineId);

    internal bool CanUsePayload(int actorId, int cardId, string zone)
    {
        if (actor?.Id != actorId || snapshot == null) return false;
        var card = snapshot.Cards.FirstOrDefault(value => value.Id == cardId);
        if (card == null || card.IsEquipmentForm) return false;
        return zone == "board" || card.ShelfPosition.HasValue && (zone == "bag") == card.IsPhysical;
    }

    internal void Place(int cardId, BackpackPosition position, string zone)
    {
        if (actor == null) return;
        try
        {
            Refresh(ApplyPlacement(cardId, position, zone));
            notice.Text = Instructions;
        }
        catch (InvalidOperationException error) { notice.Text = error.Message; }
    }

    internal void TakeOff(PlayerLoadoutCardView card)
    {
        if (actor == null || card.BoardPosition == null) return;
        try
        {
            Refresh(RemovePlacement(card.Id));
            notice.Text = $"已收回 {card.Name}";
        }
        catch (InvalidOperationException error) { notice.Text = error.Message; }
    }

    internal int? ActorId => actor?.Id;
    internal PlayerLoadoutCardView? FindCard(int id) => snapshot?.Cards.FirstOrDefault(card => card.Id == id);

    internal void ShowDetails(Control source, PlayerLoadoutCardView card, bool pin)
    {
        if (actor == null) return;
        if (pin) DetailTips.PinCard(this, TipKey(card.Id), card.Name, Describe(card), TextureFor(card));
        else DetailTips.ShowCard(source, TipKey(card.Id), card.Name, Describe(card), TextureFor(card));
    }

    private string TipKey(int cardId) => $"{actor?.Id}/{cardId}";

    private string Describe(PlayerLoadoutCardView card)
    {
        var lines = new List<string> { $"{PlayerLoadoutView.CategoryLabel(card.Category)}  ·  {card.Shape.Count} 格" };
        int width = card.Shape.Select(cell => cell.X + 1).DefaultIfEmpty().Max();
        int height = card.Shape.Select(cell => cell.Y + 1).DefaultIfEmpty().Max();
        for (int y = 0; y < height; y++)
            lines.Add(string.Join(" ", Enumerable.Range(0, width)
                .Select(x => card.Shape.Contains(new BackpackCell(x, y)) ? "■" : "□")));
        var manaCost = card.Card.GetManaCost();
        if (manaCost.Count > 0)
            lines.Add("灵元  " + string.Join(" / ", manaCost.Select(cost => $"{ObserverArtCatalog.CostName(cost.Key.ToString())} ×{cost.Value}")));
        if (card.Stack > 0) lines.Add($"堆叠  ×{card.Stack}");
        string? description = CardDefineMgr.Instance?.Get(card.DefineId)?.Desc;
        if (card.IsGongFa && GongFaMgr.Instance?.GetById(card.Id) is { } method &&
            CultivationDefineMgr.Instance?.Get(method.DefineId) is { } define)
        {
            if (string.IsNullOrWhiteSpace(description)) description = define.Desc;
            if (!string.IsNullOrWhiteSpace(description)) lines.Add(description);
            lines.Add($"修行  {method.CurrentPoint}/{define.MaxPoint}");
            lines.Add(string.Join("  ", define.Points.Select(node => $"{node.Threshold} · {PlayerLoadoutAttributes.RewardName(node)}")));
        }
        else if (!string.IsNullOrWhiteSpace(description)) lines.Add(description);
        if (card.ParentCardId is int sourceId && snapshot?.Cards.FirstOrDefault(value => value.Id == sourceId) is { } parent)
            lines.Add($"来源  {parent.Name}");
        if (card.IsPhysical && snapshot != null)
        {
            var forms = snapshot.Cards.Where(form => form.HasEquippedParent && form.ParentCardId == card.Id)
                .Select(form => form.Name).ToArray();
            if (forms.Length > 0) lines.Add($"装备招式  {string.Join("、", forms)}");
        }
        lines.Add(card.Id == snapshot?.MainCardId ? "丹田 · 主功法"
            : card.IsField ? card.IsGongFa ? "功法区 · 副功法" : "功法区"
            : card.BoardPosition.HasValue ? "备战区"
            : card.IsReserve ? "候补 · 待摆放"
            : card.IsPhysical ? "储物袋" : "功法与法术");
        return string.Join("\n", lines);
    }

    private void ClearDetails()
    {
        if (!IsInsideTree()) return;
        if (library != null) DetailTips.Hide(library);
        if (board != null) DetailTips.Hide(board);
        if (bag != null) DetailTips.Hide(bag);
        DetailTips.ClearPinnedCards(this);
        knownCards.Clear();
        knownEquipment.Clear();
    }
}

