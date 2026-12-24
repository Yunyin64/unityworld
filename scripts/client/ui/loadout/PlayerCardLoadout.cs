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
        [PlayerLoadoutCategory.Technique, PlayerLoadoutCategory.Spell, PlayerLoadoutCategory.Other];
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
            DetailTips.UpdatePinnedCard(this, TipKey(card.Id),
                Describe(!card.BoardPosition.HasValue && card.ShelfPosition.HasValue
                    ? card with { Rotation = card.ShelfRotation } : card),
                PracticeAction(card), actor.PracticeData.NowGongFaCardIds.Contains(card.Id),
                card.IsGongFa ? RewardMethod(card.Id) : null, OpenRewardNode);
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

    internal bool TransposeArt(PlayerLoadoutCardView card) => art.CardTranspose(card.DefineId);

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
                PracticeAction(card), actor.PracticeData.NowGongFaCardIds.Contains(card.Id),
                card.IsGongFa ? RewardMethod(card.Id) : null, OpenRewardNode);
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

    private void OpenRewardNode(int gongFaId, int nodeIndex)
    {
        if (rewardPicker.Visible) return;
        var rewards = RewardMethod(gongFaId)?.GetRewards();
        if (rewards == null || rewards.GetSelected(nodeIndex) != null) return;
        var candidates = rewards.GetCandidates(nodeIndex);
        if (candidates.Count == 1) ClaimRewardCard(gongFaId, nodeIndex, candidates[0]);
        else if (candidates.Count == 2)
        {
            try { rewardPicker.OpenChoices(gongFaId, nodeIndex, candidates, art); }
            catch (InvalidOperationException error) { notice.Text = error.Message; }
        }
    }

    private void ClaimRewardCard(int gongFaId, int nodeIndex, string cardId)
    {
        var origin = GetLocalMousePosition();
        var method = RewardMethod(gongFaId);
        string? errorMessage = null;
        try
        {
            if (method != null && actor != null && method.TryClaimReward(actor, nodeIndex, cardId))
            {
                // 先把已到账的卡补进当前草稿，保留尚未保存的功法和落点。
                SyncWorldLoadout();
                Refresh();
                var granted = method.GetRewards()?.GetGrantedCardId(nodeIndex);
                bool revealed = granted is int id && RevealRewardSpell(id);
                if (rewardPicker.Visible) rewardPicker.ConfirmChoice(cardId);
                var reward = granted is int key ? FindCard(key) : null;
                var title = reward?.Name ?? CardDefineMgr.Instance?.Get(cardId)?.DisplayName ?? cardId;
                if (claimEffect == null)
                {
                    claimEffect = GD.Load<PackedScene>("res://scenes/loadout/reward_claim_effect.tscn").Instantiate<RewardClaimEffect>();
                    AddChild(claimEffect);
                }
                claimEffect.Play(origin, () =>
                {
                    // RevealCard 延迟滚动，飞行期间按当前容器变换读取卡格。
                    var area = libraryScroll.GetGlobalRect();
                    var target = area.GetCenter();
                    if (revealed && reward?.ShelfPosition is { } cell && LibraryFilters[libraryTabs.CurrentTab] == PlayerLoadoutCategory.Spell)
                    {
                        var point = library.GetGlobalTransform() * library.GetCellCenter(cell);
                        if (area.HasPoint(point)) target = point;
                    }
                    return GetGlobalTransform().AffineInverse() * target;
                }, title);
                return;
            }
        }
        catch (InvalidOperationException error) { errorMessage = error.Message; }
        rewardPicker.Dismiss();
        Refresh();
        if (errorMessage != null) notice.Text = errorMessage;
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

    private CardTipData Describe(PlayerLoadoutCardView card)
    {
        var definition = card.Preview?.Definition ?? CardDefineMgr.Instance?.Get(card.DefineId);
        var method = card.IsGongFa ? GongFaMgr.Instance?.GetById(card.Id) : null;
        var cultivation = method == null ? null : CultivationDefineMgr.Instance?.Get(method.DefineId);
        var tip = definition == null ? new CardTipData(card.Name, "", TextureFor(card))
            : CardTipData.Definition(definition, TextureFor(card), art, card.Shape, cultivation, PlayerLoadoutAttributes.RewardName,
                card.Id == draftCards.MainGongFaCardId ? draftCards.MainGongFaLevel : 1, method?.CurrentPoint);
        bool main = card.Id == draftCards.MainGongFaCardId;
        if (main && cultivation != null)
            tip = tip with { Layout = draftLayout.ToLevelDefinition(draftCards.MainGongFaLevel, cultivation),
                MainRow = draftLayout.MainOrigin.Y };
        var lines = new List<string>();
        if (tip.State.Length > 0) lines.Add(tip.State);
        if (card.Card?.IsResident == true) lines.Add("常驻 · 必须随身出战");
        if (card.Card?.IsFixed == true) lines.Add("固定 · 落位后无法移动");
        if (card.Stack > 0) lines.Add($"堆叠  ×{card.Stack}");
        if (card.Card?.CanSplitStack == true) lines.Add("Shift + 右键拆分");
        lines.AddRange(CardMgr.Instance.GetTraitDefinitions(card.Id)
            .Select(trait => trait.Description).Where(text => !string.IsNullOrWhiteSpace(text)));
        if (card.ParentCardId is int sourceId && sourceId != card.Id &&
            snapshot?.Cards.FirstOrDefault(value => value.Id == sourceId) is { } parent)
            lines.Add($"来源  {parent.Name}");
        if (card.IsPhysical && snapshot != null)
        {
            var forms = snapshot.Cards.Where(form => form.HasEquippedParent && form.ParentCardId == card.Id)
                .Select(form => form.Name).ToArray();
            if (forms.Length > 0) lines.Add($"装备招式  {string.Join("、", forms)}");
        }
        if (card.IsVital) lines.Add("本命物");
        if (card.LastCell is { } last && snapshot?.Scan is { } scan) lines.Add(scan.Describe(last));
        lines.Add(card.Id == snapshot?.MainCardId ? "丹田 · 主功法"
            : card.IsField ? card.IsGongFa ? "功法区 · 副功法" : "功法区"
            : card.BoardPosition.HasValue ? "备战区"
            : card.IsReserve ? "候补 · 待摆放"
            : card.IsPhysical ? "储物袋" : "功法与法术");
        var equip = EquipMgr.Instance?.GetById(card.Id);
        return tip with
        {
            Title = card.Name, Shape = card.Shape, Assets = art, Rotation = card.Rotation,
            IsMain = main, CurrentMode = snapshot?.Scan?.Batches[0].Mode,
            Keywords = card.Card?.GetKeywords() ?? tip.Keywords,
            Mana = card.ManaCost.Select(cost => new KeyValuePair<string, int>(cost.Key.ToString(), cost.Value)).ToArray(),
            State = string.Join("\n", lines),
            Equipment = equip == null ? card.IsEquipped ? "装备中" : "" :
                $"{(card.IsEquipped ? "装备中　" : "")}攻击 {equip.Attack}　防御 {equip.Defend}　速度 {equip.Speed:g}"
        };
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

