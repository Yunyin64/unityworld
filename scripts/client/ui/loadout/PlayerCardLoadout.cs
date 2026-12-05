using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace Xianxia.Client.UI;

/// <summary>由宿主打开的角色配装窗口。</summary>
public partial class PlayerCardLoadout : Control
{
    internal const int ShelfWidth = 8;
    private static readonly PlayerLoadoutCategory[] LibraryFilters =
        [PlayerLoadoutCategory.Technique, PlayerLoadoutCategory.Spell, PlayerLoadoutCategory.Other];
    private static readonly PlayerLoadoutCategory[] BagFilters =
        [PlayerLoadoutCategory.All, PlayerLoadoutCategory.Material, PlayerLoadoutCategory.SpiritStone,
            PlayerLoadoutCategory.Artifact, PlayerLoadoutCategory.Item, PlayerLoadoutCategory.Pill, PlayerLoadoutCategory.Accessory];
    // 栏位排序是界面偏好。外围备战位置随领域配装保存。
    private static readonly ConditionalWeakTable<Npc, PlayerLoadoutPositions> PositionsByActor = new();

    private Npc? actor;
    private PlayerLoadoutView? snapshot;
    private PlayerLoadoutPositions positions = null!;
    private NpcCardData sourceCards = null!, draftCards = null!;
    private NpcBackpackData sourceLayout = null!, draftLayout = null!;
    private readonly List<PlayerLoadoutForm> previewForms = new();
    private readonly Dictionary<int, int> splitSources = new();
    private ConfirmationDialog? splitDialog;
    private bool dirty;
    private Button saveButton = null!;
    private readonly HashSet<int> knownCards = new();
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
        BeginDraft(character);
        if (!IsNodeReady()) return;
        libraryTabs.CurrentTab = 0;
        Show();
        Refresh();
        notice.Text = PendingWoundNotice();
    }

    private void BeginDraft(Npc character)
    {
        var manager = NpcMgr.Instance;
        sourceCards = manager.CardSystem.GetData(character.Id);
        sourceLayout = manager.BackpackSystem.GetData(character.Id);
        draftCards = sourceCards.CloneSelection();
        draftLayout = sourceLayout.Clone();
        previewForms.Clear();
        splitSources.Clear();
        positions = new PlayerLoadoutPositions();
        positions.CopyFrom(PositionsByActor.GetValue(character, _ => new PlayerLoadoutPositions()));
        positions.Preparation.Clear();
        foreach (var (id, position) in sourceLayout.Preparation) positions.Preparation.Add(id, position);
        dirty = false;
    }

    private string PendingWoundNotice()
    {
        var wounds = draftCards.AllCards.Where(card => draftLayout.PendingWounds.ContainsKey(card.Id))
            .Select(card => card.DisplayName);
        return draftLayout.PendingWounds.Count == 0 ? "" : $"等待腾位：{string.Join("、", wounds)}";
    }

    /// <summary>关闭窗口并回收详情。未保存的摆放草稿随窗口关闭丢弃。</summary>
    public void Close()
    {
        if (actor == null) return;
        ClearDetails();
        splitDialog?.Hide();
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
        saveButton = GetNode<Button>("%SaveButton");
        saveButton.Pressed += Save;
        WorldMgr.WeekCompleted += RefreshAfterWeek;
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

    public override void _ExitTree()
    {
        WorldMgr.WeekCompleted -= RefreshAfterWeek;
        ClearDetails();
    }

    private void RefreshAfterWeek(WorldWeekResult week)
    {
        if (actor == null || !IsVisibleInTree()) return;
        SyncWorldLoadout();
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (actor == null || !IsVisibleInTree()) return;
        if (NpcMgr.Instance?.GetById(actor.Id) != actor)
        {
            Close();
            return;
        }
        if (SyncWorldLoadout()) Refresh();
        GetNode<Label>("%BaseManaDraw").Text = $"基础补灵 {actor.GetBaseManaDraw()}";
    }

    private bool SyncWorldLoadout()
    {
        var manager = NpcMgr.Instance;
        var currentCards = manager.CardSystem.GetData(actor!.Id);
        bool changed = !ReferenceEquals(sourceLayout, manager.BackpackSystem.GetData(actor.Id)) ||
            !ReferenceEquals(sourceCards, currentCards);
        bool lostCards = draftCards.AllCardIds.Except(splitSources.Keys).Except(currentCards.AllCardIds).Any();
        if ((!dirty && changed) || lostCards)
        {
            bool discarded = dirty && lostCards;
            BeginDraft(actor);
            notice.Text = discarded ? "角色已失去持有卡，已重新读取当前配装。" : PendingWoundNotice();
            return true;
        }
        return !changed && SyncOwnedCards();
    }

    // 同一次编辑期间新获得的卡可直接使用，窗口里的招式预览继续保留。
    private bool SyncOwnedCards()
    {
        var added = sourceCards.AllCards.Where(card => !draftCards.AllCardIds.Contains(card.Id)).ToArray();
        if (added.Length == 0) return false;
        draftCards.AllCards.AddRange(added);
        draftCards.AllCardIds.AddRange(added.Select(card => card.Id));
        return true;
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
        snapshot = PlayerLoadoutView.Read(actor, draftCards, draftLayout, previewForms, positions, returning);
        saveButton.Disabled = !dirty;
        var cards = snapshot.Cards;
        foreach (int missing in knownCards.Except(cards.Where(card => !card.IsEquipmentForm || card.HasEquippedParent)
                     .Select(card => card.Id)).ToArray())
            DetailTips.ClosePinnedCard(this, TipKey(missing));
        knownCards.Clear();
        foreach (var card in cards)
        {
            knownCards.Add(card.Id);
            if (card.IsEquipmentForm && !card.HasEquippedParent) continue;
            DetailTips.UpdatePinnedCard(this, TipKey(card.Id), card.Name, Describe(card), TextureFor(card),
                PracticeAction(card), actor.PracticeData.NowGongFaCardIds.Contains(card.Id));
        }

        var abstractCards = cards.Where(card => !card.IsPhysical && !card.IsEquipmentForm).ToArray();
        var physicalCards = cards.Where(card => card.IsPhysical && card.ShelfPosition.HasValue).ToArray();
        library.SetShelf(abstractCards, LibraryFilters[libraryTabs.CurrentTab]);
        bag.SetShelf(physicalCards, BagFilters[bagTabs.CurrentTab]);
        board.SetBoard(snapshot);
        GetNode<Label>("%CharacterName").Text = actor.GetName();
        GetNode<PlayerLoadoutAttributes>("%Attributes").ShowCharacter(actor, snapshot);
    }

    internal Texture2D? TextureFor(PlayerLoadoutCardView card) => art.Card(card.DefineId);

    internal bool CanUsePayload(int actorId, int cardId, string zone)
    {
        if (actor?.Id != actorId || snapshot == null) return false;
        var card = snapshot.Cards.FirstOrDefault(value => value.Id == cardId);
        if (card == null) return false;
        if (card.IsEquipmentForm) return zone == "board" && card.IsField && card.HasEquippedParent;
        return zone == "board" || card.ShelfPosition.HasValue && (zone == "bag") == card.IsPhysical;
    }

    internal void Place(int cardId, BackpackPosition position, string zone)
    {
        if (actor == null) return;
        try
        {
            var returning = ApplyPlacement(cardId, position, zone);
            dirty = true;
            Refresh(returning);
            notice.Text = draftLayout.PendingWounds.Count > 0 ? PendingWoundNotice() : "未保存";
            if (zone == "board" && draftLayout.PendingWounds.Count > 0) Save(replenishWounds: true);
        }
        catch (InvalidOperationException error) { notice.Text = error.Message; }
    }

    internal void TakeOff(PlayerLoadoutCardView card)
    {
        if (actor == null || card.BoardPosition == null) return;
        try
        {
            var returning = RemovePlacement(card.Id);
            dirty = true;
            Refresh(returning);
            notice.Text = draftLayout.PendingWounds.Count > 0 ? PendingWoundNotice() : "未保存";
            if (draftLayout.PendingWounds.Count > 0) Save(replenishWounds: true);
        }
        catch (InvalidOperationException error) { notice.Text = error.Message; }
    }

    internal int? ActorId => actor?.Id;
    internal PlayerLoadoutCardView? FindCard(int id) => snapshot?.Cards.FirstOrDefault(card => card.Id == id);

    internal void ShowDetails(Control source, PlayerLoadoutCardView card, bool pin)
    {
        if (actor == null) return;
        if (pin)
            DetailTips.PinCard(this, TipKey(card.Id), card.Name, Describe(card), TextureFor(card),
                PracticeAction(card), actor.PracticeData.NowGongFaCardIds.Contains(card.Id));
        else DetailTips.ShowCard(source, TipKey(card.Id), card.Name, Describe(card), TextureFor(card));
    }

    private Action? PracticeAction(PlayerLoadoutCardView card)
    {
        if (!card.IsGongFa) return null;
        return () =>
        {
            if (actor == null) return;
            bool selected = actor.PracticeData.NowGongFaCardIds.Contains(card.Id);
            if (!actor.TrySetPracticeGongFa(selected ? null : card.Id))
                notice.Text = "这本功法已不在持有列表中。";
            Refresh();
        };
    }

    private string TipKey(int cardId) => $"{actor?.Id}/{cardId}";

    private string Describe(PlayerLoadoutCardView card)
    {
        var lines = new List<string> { $"{PlayerLoadoutView.CategoryLabel(card.Category)}  ·  {card.Shape.Count} 格" };
        if (card.Card?.IsResident == true) lines.Add("常驻 · 必须随身出战");
        if (card.Card?.IsFixed == true) lines.Add("固定 · 落位后无法移动");
        int width = card.Shape.Select(cell => cell.X + 1).DefaultIfEmpty().Max();
        int height = card.Shape.Select(cell => cell.Y + 1).DefaultIfEmpty().Max();
        for (int y = 0; y < height; y++)
            lines.Add(string.Join(" ", Enumerable.Range(0, width)
                .Select(x => card.Shape.Contains(new BackpackCell(x, y)) ? "■" : "□")));
        var manaCost = card.ManaCost;
        if (manaCost.Count > 0)
            lines.Add("灵元  " + string.Join(" / ", manaCost.Select(cost => $"{ObserverArtCatalog.CostName(cost.Key.ToString())} ×{cost.Value}")));
        if (card.Stack > 0) lines.Add($"堆叠  ×{card.Stack}");
        if (card.Card?.CanSplitStack == true) lines.Add("Shift + 右键拆分");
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
        lines.AddRange(CardMgr.Instance.GetTraitDefinitions(card.Id)
            .Select(trait => trait.Description).Where(text => !string.IsNullOrWhiteSpace(text)));
        if (card.ParentCardId is int sourceId && snapshot?.Cards.FirstOrDefault(value => value.Id == sourceId) is { } parent)
            lines.Add($"来源  {parent.Name}");
        if (card.IsPhysical && snapshot != null)
        {
            var forms = snapshot.Cards.Where(form => form.HasEquippedParent && form.ParentCardId == card.Id)
                .Select(form => form.Name).ToArray();
            if (forms.Length > 0) lines.Add($"装备招式  {string.Join("、", forms)}");
        }
        if (card.IsEquipped) lines.Add("已装备");
        if (card.IsVital) lines.Add("本命物");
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
    }
}

