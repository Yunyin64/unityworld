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
    internal const int ShelfWidth = 4;
    private static readonly PlayerLoadoutCategory[] LibraryFilters =
        [PlayerLoadoutCategory.Technique, PlayerLoadoutCategory.Spell, PlayerLoadoutCategory.Behavior,
            PlayerLoadoutCategory.Wound, PlayerLoadoutCategory.Other];
    private static readonly PlayerLoadoutCategory[] BagFilters =
        [PlayerLoadoutCategory.All, PlayerLoadoutCategory.Material, PlayerLoadoutCategory.SpiritStone,
            PlayerLoadoutCategory.Artifact, PlayerLoadoutCategory.Item, PlayerLoadoutCategory.Pill, PlayerLoadoutCategory.Accessory];
    // 栏位排序是界面偏好，盘面摆放统一随领域配装保存。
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
    private CultivationRewardPicker rewardPicker = null!;
    private RewardClaimEffect? claimEffect;

    /// <summary>配装关闭后通知宿主。</summary>
    public event Action? Closed;

    internal PlayerLoadoutView? View => snapshot;

    /// <summary>载入一个已有的世界角色。</summary>
    public void Open(Npc character)
    {
        if (character == null) throw new ArgumentNullException(nameof(character));
        rewardPicker?.Dismiss();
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
        rewardPicker?.Dismiss();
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
        board.ClipContents = true;
        board.MouseForcePassScrollEvents = false;
        bag.Configure(this, "bag");
        Resized += FitLayout;
        libraryScroll.Resized += FitLayout;
        bagScroll.Resized += FitLayout;
        FitLayout();
        GetNode<Button>("%CloseButton").Pressed += Close;
        saveButton = GetNode<Button>("%SaveButton");
        saveButton.Pressed += Save;
        rewardPicker = GetNode<CultivationRewardPicker>("%RewardPicker");
        rewardPicker.CardChosen += ClaimRewardCard;
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
            {
                rewardPicker.Dismiss();
                claimEffect?.Stop();
            }
        };
        GetNode<CultivationRewardMilestones>("%Milestones").RewardNodePressed += OpenRewardNode;
        WorldMgr.WeekCompleted += RefreshAfterWeek;
        if (actor != null) Refresh();
        else Hide();
    }

    // 侧栏只跟随窗口尺寸，不跟随备战布局或滚轮倍率。
    internal float ShelfCellWidth => board.FitCellWidth(BackpackHexGrid.Extent(8, 8));

    internal void RefreshShelfSizes()
    {
        library.ResizeGrid();
        bag.ResizeGrid();
    }

    private void FitLayout()
    {
        // 侧栏视口高度独立于格宽，避免容器排版反过来影响丹田尺寸。
        float shelfCap = Math.Max(36, Size.Y * .93f - 250);
        foreach (var shelf in new[] { libraryScroll, bagScroll })
        {
            var minimum = new Vector2(0, Math.Min(Size.Y * .48f, shelfCap));
            if (!shelf.CustomMinimumSize.IsEqualApprox(minimum)) shelf.CustomMinimumSize = minimum;
        }
        var stats = GetNode<VBoxContainer>("%StatsBlock");
        stats.AddThemeConstantOverride("separation", Mathf.Clamp(Mathf.RoundToInt(Size.Y * .015f), 7, 16));
        board.CustomMinimumSize = new(0, Mathf.Clamp(Size.Y - 480, 90, 230));
    }

    public override void _ExitTree()
    {
        WorldMgr.WeekCompleted -= RefreshAfterWeek;
        rewardPicker?.Dismiss();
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
            if (rewardPicker.Visible) rewardPicker.Dismiss();
            else Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void ConfigureTabs(TabBar bar, IEnumerable<PlayerLoadoutCategory> filters)
    {
        foreach (var filter in filters) bar.AddTab(PlayerLoadoutView.CategoryLabel(filter));
        bar.TabChanged += _ =>
        {
            library.HideDetails();
            bag.HideDetails();
            Refresh();
        };
    }

    private void Refresh(IReadOnlySet<int>? returning = null)
    {
        if (actor == null || board == null) return;
        library.HideDetails();
        board.HideDetails();
        bag.HideDetails();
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
            DetailTips.UpdatePinnedCard(this, TipKey(card.Id),
                Describe(!card.BoardPosition.HasValue && card.ShelfPosition.HasValue
                    ? card with { Rotation = card.ShelfRotation } : card),
                rewardMethod: card.IsGongFa ? RewardMethod(card.Id) : null, onRewardNode: OpenRewardNode);
        }

        var abstractCards = cards.Where(card => !card.IsPhysical && !card.IsEquipmentForm).ToArray();
        var physicalCards = cards.Where(card => card.IsPhysical && card.ShelfPosition.HasValue).ToArray();
        library.SetShelf(abstractCards, LibraryFilters[libraryTabs.CurrentTab]);
        bag.SetShelf(physicalCards, BagFilters[bagTabs.CurrentTab]);
        board.SetBoard(snapshot);
        GetNode<Label>("%CharacterName").Text = actor.GetName();
        GetNode<PlayerLoadoutAttributes>("%Attributes").ShowCharacter(actor, snapshot);
    }

    internal ObserverArtCatalog Art => art;

    internal bool CanUsePayload(int actorId, int cardId, string zone)
    {
        if (actor?.Id != actorId || snapshot == null) return false;
        var card = snapshot.Cards.FirstOrDefault(value => value.Id == cardId);
        if (card == null) return false;
        if (card.IsEquipmentForm) return zone == "board" && card.IsField && card.HasEquippedParent;
        return zone == "board" || card.ShelfPosition.HasValue && (zone == "bag") == card.IsPhysical;
    }

    internal void ShowPlacementConflict(bool needsEdge = false, bool onMain = false)
    {
        string reason = onMain ? "与主功法重叠，请拖到空格。"
            : needsEdge ? "备战卡须整张在背包外，且至少一格与背包共边。"
            : "卡牌占格重叠或超出有效范围。";
        notice.Text = reason;
    }

    internal void Place(int cardId, BackpackPosition position, string zone, BackpackRotation? rotation = null, bool main = false)
    {
        if (actor == null) return;
        try
        {
            bool firstBook = main && zone == "board" && snapshot?.MainCardId == null;
            var returning = ApplyPlacement(cardId, position, zone, rotation, main, out var issues);
            if (issues.Count > 0)
            {
                notice.Text = string.Join(System.Environment.NewLine, issues);
                return;
            }
            dirty = true;
            Refresh(returning);
            if (firstBook && snapshot?.MainCardId == cardId) RevealClaimedStartSpell(cardId);
            notice.Text = PendingWoundNotice();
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
            if (returning == null) return;
            dirty = true;
            Refresh(returning);
            notice.Text = PendingWoundNotice();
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
            DetailTips.PinCard(this, TipKey(card.Id), Describe(card),
                rewardMethod: card.IsGongFa ? RewardMethod(card.Id) : null, onRewardNode: OpenRewardNode);
        else DetailTips.ShowCard(source, TipKey(card.Id), Describe(card));
    }

    private GongFa? RewardMethod(int gongFaId)
    {
        var manager = NpcMgr.Instance;
        if (actor == null || manager?.GetById(actor.Id) != actor ||
            manager.CultivationSystem.GetCultivation(actor) is not { ChoosesCultivationRewards: true } cultivation ||
            !cultivation.GongFaData.AllSlotCardIds.Contains(gongFaId) || !actor.GetAllCardIds().Contains(gongFaId))
            return null;
        return GongFaMgr.Instance?.GetById(gongFaId);
    }

    private void OpenRewardNode(int gongFaId, int[] entries)
    {
        if (rewardPicker.Visible || actor == null || RewardMethod(gongFaId) is not { } method ||
            method.GetRewards() is not { } rewards) return;

        var points = CultivationDefineMgr.Instance.Get(method.DefineId).Points;
        var received = new List<int>();
        int? choice = null;
        string? issue = null;
        // 只合并这次点击。各项独立入账，遇到失败保留已领结果，下次只补剩余项。
        foreach (int index in entries.Where(rewards.IsPending))
        {
            var point = points[index];
            if (point.Type == CultivationPointType.CardDraw)
            {
                choice ??= index;
                continue;
            }

            try
            {
                bool granted = point.Type == CultivationPointType.Modifier
                    ? method.TryClaimModifier(actor, index)
                    : method.TryClaimReward(actor, index, point.RefId);
                if (granted) received.Add(index);
                else issue = $"未能领取{PlayerLoadoutAttributes.RewardName(point)}。";
            }
            catch (InvalidOperationException error) { issue = error.Message; }
        }

        if (received.Count > 0) ShowReceivedRewards(method, received);
        if (issue != null) notice.Text = issue;
        if (choice is int node)
        {
            try { rewardPicker.OpenChoices(gongFaId, node, rewards.GetCandidates(node), art); }
            catch (InvalidOperationException error) { notice.Text = error.Message; }
        }
    }

    private void ClaimRewardCard(int gongFaId, int nodeIndex, string cardId)
    {
        try
        {
            if (actor != null && RewardMethod(gongFaId) is { } method &&
                method.TryClaimReward(actor, nodeIndex, cardId))
            {
                ShowReceivedRewards(method, [nodeIndex]);
                rewardPicker.ConfirmChoice(cardId);
                return;
            }
        }
        catch (InvalidOperationException error) { notice.Text = error.Message; }
        rewardPicker.Dismiss();
        Refresh();
    }

    private void ShowReceivedRewards(GongFa method, IReadOnlyList<int> entries)
    {
        // 持卡增量补进原草稿，不重新载入已保存的摆位。多张一起到账时只定位一次。
        var origin = GetLocalMousePosition();
        SyncWorldLoadout();
        Refresh();
        var points = CultivationDefineMgr.Instance.Get(method.DefineId).Points;
        var rewards = method.GetRewards()!;
        var titles = new List<string>();
        PlayerLoadoutCardView? revealed = null;
        foreach (int index in entries)
        {
            if (rewards.GetGrantedCardId(index) is int id && FindCard(id) is { } card)
            {
                titles.Add(card.Name);
                if (revealed == null && RevealRewardSpell(id)) revealed = card;
            }
            else titles.Add(PlayerLoadoutAttributes.RewardName(points[index], rewards.GetSelected(index)));
        }

        string title = string.Join("、", titles);
        notice.Text = $"已领取{title}";
        if (revealed == null) return;
        if (claimEffect == null)
        {
            claimEffect = GD.Load<PackedScene>("res://scenes/loadout/reward_claim_effect.tscn").Instantiate<RewardClaimEffect>();
            AddChild(claimEffect);
        }
        claimEffect.Play(origin, () =>
        {
            var area = libraryScroll.GetGlobalRect();
            var target = area.GetCenter();
            if (revealed.ShelfPosition is { } cell && LibraryFilters[libraryTabs.CurrentTab] == PlayerLoadoutCategory.Spell)
            {
                var point = library.GetGlobalTransform() * library.GetCellCenter(cell);
                if (area.HasPoint(point)) target = point;
            }
            return GetGlobalTransform().AffineInverse() * target;
        }, title);
    }

    // 详情中提前领过，或放弃摆位后重装时，只定位这一册已发的 0 点法术。
    private void RevealClaimedStartSpell(int bookId)
    {
        var book = RewardMethod(bookId);
        if (book?.GetRewards() is not { } rewards ||
            CultivationDefineMgr.Instance.Get(book.DefineId)?.Points is not { } nodes) return;
        for (int i = 0; i < nodes.Length; i++)
            if (nodes[i].Threshold == 0 && rewards.GetGrantedCardId(i) is int id && RevealRewardSpell(id)) return;
    }

    private bool RevealRewardSpell(int id)
    {
        if (FindCard(id) is not { Category: PlayerLoadoutCategory.Spell, ShelfPosition: not null }) return false;
        libraryTabs.CurrentTab = Array.IndexOf(LibraryFilters, PlayerLoadoutCategory.Spell);
        library.RevealCard(id);
        return true;
    }

    internal string TipKey(int cardId) => $"{actor?.Id}/{cardId}";

    internal CardTipData Describe(PlayerLoadoutCardView card) =>
        snapshot!.Describe(card, draftLayout, draftCards.MainGongFaLevel, art, editable: true);

    private void ClearDetails()
    {
        if (!IsInsideTree()) return;
        if (library != null) library.HideDetails();
        if (board != null) board.HideDetails();
        if (bag != null) bag.HideDetails();
        DetailTips.ClearPinnedCards(this);
        knownCards.Clear();
    }
}

