using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI;

/// <summary>战前只读双方的正式摆位。打开紫府不更换对手，也不触发战斗入场。</summary>
public partial class CombatPreparation : Control
{
    private readonly ObserverArtCatalog art = new();
    private Button prepare = null!, start = null!;
    private Label message = null!;
    internal event Action? PrepareRequested;
    internal event Action? StartRequested;
    internal event Action? InvalidLoadoutClosed;

    /// <summary>共用紫府的格盘和卡牌详情，双方都不能在这里直接拖牌。</summary>
    public override void _Ready()
    {
        GetNode<TextureRect>("Body/Sides/Divider").Texture = GameBootstrap.Assets.UiImage("practice.field");
        Resized += FitText;
        FitText();
        prepare = GetNode<Button>("Body/Actions/PrepareButton");
        start = GetNode<Button>("Body/Actions/StartButton");
        message = GetNode<Label>("Body/Message");
        prepare.Pressed += () => PrepareRequested?.Invoke();
        start.Pressed += () => StartRequested?.Invoke();
    }

    internal void Open(Npc actor, Npc opponent)
    {
        ShowSide(GetNode<Control>("Body/Sides/Opponent"), opponent, false);
        Modulate = Colors.Transparent;
        CreateTween().TweenProperty(this, "modulate", Colors.White, .32).SetTrans(Tween.TransitionType.Sine);
        RefreshPlayer(actor);
    }

    internal void RefreshPlayer(Npc actor)
    {
        ShowSide(GetNode<Control>("Body/Sides/Player"), actor, true);
        var validation = actor.ValidateBackpackLayout();
        start.Disabled = !validation.Success;
        string issue = actor.GetMainGongFa() == null ? "请在整备中将功法放入丹田并保存。" : string.Join("、", validation.Issues);
        ShowMessage(validation.Success ? "战前基础属性　·　入场效果在开战后生效" : issue + "　Esc 返回");
        Show();
        (start.Disabled ? prepare : start).GrabFocus();
    }

    internal void ShowMessage(string text)
    {
        message.Text = message.TooltipText = text;
        message.Visible = text.Length > 0;
    }

    private void FitText()
    {
        bool compact = Size.Y < 850 || Size.X < 1500;
        void Fit(Label label, int smallSize)
        {
            if (label.HasThemeFontSizeOverride("font_size") == compact) return;
            if (compact) label.AddThemeFontSizeOverride("font_size", smallSize);
            else label.RemoveThemeFontSizeOverride("font_size");
        }

        int heading = UiPalette.FontSize("preparationTitleCompact");
        int body = UiPalette.FontSize("body");
        Fit(GetNode<Label>("Body/Title"), heading);
        Fit(GetNode<Label>("Body/Sides/Divider/Clash"), UiPalette.FontSize("clashCompact"));
        foreach (string path in new[] { "Body/Sides/Player", "Body/Sides/Opponent" })
        {
            var side = GetNode<Control>(path);
            Fit(side.GetNode<Label>("Name"), heading);
            foreach (var label in side.GetNode<HBoxContainer>("Resources").GetChildren().OfType<Label>())
                Fit(label, body);
            foreach (string part in new[] { "Method", "Traits", "Attributes", "Faction" })
                Fit(side.GetNode<Label>(part), body);
        }
    }

    // 开战后两块盘面由战斗舞台接手。先解除命中和固定提示，再移动原节点。
    internal BackpackView[] TakeBoards()
    {
        MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
        start.ReleaseFocus();
        var boards = new[] { GetNode<BackpackView>("Body/Sides/Player/Board"), GetNode<BackpackView>("Body/Sides/Opponent/Board") };
        foreach (var board in boards)
        {
            board.ClearHover();
            DetailTips.ClearPinnedCards(board);
        }
        return boards;
    }

    private void ShowSide(Control side, Npc actor, bool player)
    {
        var layout = actor.GetBackpackSnapshot();
        var cards = actor.GetStageCardSnapshot();
        var view = PlayerLoadoutView.Read(actor, cards, layout, [], null, null);
        var board = side.GetNode<BackpackView>("Board");
        var field = view.BoardField();
        var pieces = view.BoardPieces(actor.Id,
            card => view.Describe(card, layout, cards.MainGongFaLevel, art, editable: false));
        var cells = field.Concat(pieces.SelectMany(piece => piece.Cells)).ToArray();
        board.Configure(art, () => cells.Length == 0 || Math.Min(board.Size.X, board.Size.Y) <= 20
            ? new BackpackHexGrid(Vector2.Zero, 1)
            : BackpackHexGrid.FitCells(new Rect2(Vector2.Zero, board.Size).Grow(-10), cells, 136, view.MainOrigin.Y));
        board.ResetBoard();
        board.Present(field, pieces);
        board.GetNode<Label>("Empty").Visible = cards.MainGongFaCardId == null;

        var portrait = side.GetNode<TemplateSpinePreview>("Portrait");
        var creature = side.GetNode<TextureRect>("Creature");
        bool monster = actor.GetNpcType() == NpcTypes.NpcType.Monster;
        portrait.SetLook(monster ? null : BattleActorLook.FromData(actor.AppearanceData));
        creature.Visible = monster;
        if (monster) creature.Texture = GameBootstrap.Assets.UiImage("creature.ready");
        if (!player)
        {
            creature.FlipH = true;
            foreach (string part in new[] { "Portrait", "Creature", "Faction", "Name", "Method" })
            {
                var node = side.GetNode<Control>(part);
                (node.AnchorLeft, node.AnchorRight) = (1 - node.AnchorRight, 1 - node.AnchorLeft);
            }
        }
        var faction = side.GetNode<Label>("Faction");
        string realm = actor.PracticeData.CurrentRealm?.DisplayName ?? (monster ? "妖兽" : "未入境");
        faction.Text = (player ? "我方" : "敌方") + "　·　" + realm;
        faction.AddThemeColorOverride("font_color", UiPalette.Get(player ? "status.success" : "status.error"));
        var title = side.GetNode<Label>("Name");
        title.Text = title.TooltipText = actor.GetName();
        var book = actor.GetMainGongFa();
        var method = side.GetNode<Label>("Method");
        method.Text = method.TooltipText = book == null ? "未装配主功法" :
            $"{CultivationDefineMgr.Instance.Get(book.DefineId).DisplayName}　·　{view.Scan!.Summary}";
        side.GetNode<Label>("Resources/Hp").Text = $"气血 {actor.GetHpMax()}";
        side.GetNode<Label>("Resources/Mp").Text = $"灵力 {actor.GetMpMax()}";
        side.GetNode<Label>("Resources/Sp").Text = $"SP {view.UsedSp}/{view.SpMax}";
        side.GetNode<Label>("Resources/Draw").Text = $"补灵 {actor.GetBaseManaDraw()}";
        var traits = TraitMgr.Instance!.GetDefinitions(nameof(Npc), actor.Id).Select(t => t.DisplayName);
        var summary = side.GetNode<Label>("Traits");
        string traitNames = string.Join("、", traits);
        summary.Text = summary.TooltipText = $"出战 {cards.Field.Count} 张　·　候补 {cards.Reserve.Count} 张" +
            (traitNames.Length > 0 ? $"　·　{traitNames}" : "");
        var stats = side.GetNode<Label>("Attributes");
        stats.Text = $"气血 {actor.GetQiXue()}　体魄 {actor.GetTiPo()}　气感 {actor.GetQiGan()}　灵机 {actor.GetLingJi()}\n" +
            $"神识 {actor.GetShenShi()}　悟性 {actor.GetWuXing()}　机缘 {actor.GetJiYuan()}　魅力 {actor.GetMeiLi()}";
        stats.TooltipText = "基础属性";
        var affinity = actor.GetAffinity();
        side.GetNode<Label>("Affinity").Text =
            $"金 {affinity.Jin}　木 {affinity.Mu}　水 {affinity.Shui}　火 {affinity.Huo}　土 {affinity.Tu}";
    }

    /// <summary>无法开战时允许回到来源页，避免空丹田或无法安置的伤势让玩家困在准备页。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        if (start.Disabled) InvalidLoadoutClosed?.Invoke();
    }
}
