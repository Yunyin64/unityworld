using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using Xianxia.Client.Battle;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI;

/// <summary>用表现夹具既有的冻结快照和真实 GUI 命中检查卡牌、Buff 详情；检查结束恢复显示绑定。</summary>
internal static class ObserverDetailFixture
{
    // 此目录只交给本次详情验证。专图经真实解码与缓存入口加载，通用图始终来自当前正式资源包。
    private sealed class BuffExamples : IDisposable
    {
        internal ClientAssets Assets { get; } = new();

        internal BuffExamples()
        {
            using var regen = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
            using var poison = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
            regen.FillRect(new Rect2I(12, 3, 8, 26), Colors.PaleGreen);
            regen.FillRect(new Rect2I(3, 12, 26, 8), Colors.PaleGreen);
            for (int i = 4; i < 24; i++)
            {
                poison.FillRect(new Rect2I(i, i, 5, 5), Colors.Plum);
                poison.FillRect(new Rect2I(27 - i, i, 5, 5), Colors.Plum);
            }
            var images = new Dictionary<string, byte[]>
            {
                ["buffs/Element_Buff_Mu.png"] = regen.SavePngToBuffer(),
                ["buffs/Element_Debuff_Mu.png"] = poison.SavePngToBuffer()
            };
            Assets.Catalog.Preload([new UnityWorld.Core.AssetMgr.Source("buff-examples", () => images.Keys, key => images[key])], [".png"]);
        }

        public void Dispose() => Assets.End();
    }

    public static async Task Check(BattleObserverView view, ObserverBattleLayout layout, BattlePresentationPlayer player, string directory)
    {
        var snapshot = player.DisplaySnapshot;
        string before = BattleJson.SerializeSnapshot(snapshot);
        var actor = layout.Actors[0];
        using var examples = new BuffExamples();
        void Submit(NpcSnapshot value) => actor.Submit(value, buffIcons: examples.Assets);
        var pack = layout.Packs[0];
        var npc = snapshot.Participants[0];
        // 用正式定义和投影入口取文案，在独立快照里布置层数和剩余时间。
        long instance = 0;
        BuffSnapshot Buff(string id, int stacks)
        {
            var modifier = StageNpcModifier.CreateModifier(StageNpcModifierDefineMgr.Instance.Get(id));
            modifier.CurrentStack = stacks;
            return BattleSnapshotProjector.CopyBuff(modifier) with { ObservationId = ++instance };
        }
        var first = Buff("Element_Buff_Mu", 1) with { Id = "first-instance", RemainingRounds = 2 };
        var second = Buff("Element_Debuff_Mu", 3) with
        {
            Id = "second-instance", Duration = 10, RemainingTime = 3.5f, ExpirePolicy = "TimeBased"
        };
        var cards = npc.Cards.Select(c => c.Id == 103 ? c with
        {
            Name = "两格水卡", IsFrozen = true, Phase = "Active", AmmoRemaining = 0, AmmoCapacity = 3
        } : c).ToArray();
        var fixture = npc with { Buffs = new[] { first, second }, Cards = cards };
        Submit(fixture);
        pack.Submit(fixture, snapshot.TicksPerBatch, false);
        var viewport = view.GetViewport();
        var scroll = layout.Field.GetNode<ScrollContainer>("Duel/LeftActor/BuffScroll");
        var list = scroll.GetNode<HBoxContainer>("Buffs");
        if (viewport.GuiGetHoveredControl() == null) viewport.NotifyMouseEntered();
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        void Hover(Vector2 point) => viewport.PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point }, true);
        void HoverCell(int x, int y) => Hover(pack.GetGlobalTransformWithCanvas() * pack.CellCenter(x, y));
        Control? Tip() => view.GetWindow().GetNodeOrNull<DetailTips>("ClientDetailTips")?.GetChildren()
            .OfType<Control>().SingleOrDefault(control => control.IsVisibleInTree());
        void Expect(string title, params string[] fields)
        {
            var tip = Tip() ?? throw new InvalidOperationException($"详情未命中：{title}");
            string actual = tip is CardTip
                ? string.Join(" ", tip.FindChildren("*", "Label", true, false).OfType<Label>()
                    .Where(label => label.IsVisibleInTree()).Select(label => label.Text))
                : tip.GetNode<Label>("%Description").Text;
            if (tip.GetNode<Label>("%Title").Text != title || fields.Any(field => !actual.Contains(field, StringComparison.Ordinal)))
                throw new InvalidOperationException($"详情绑定不符：{title} / {actual}");
            if (tip.SceneFilePath == "res://scenes/ui/BuffTip.tscn" &&
                new[] { "定义", "实例", "过期规则", "StackBased", "TimeBased", "Tick", "{", "}" }.Any(actual.Contains))
                throw new InvalidOperationException($"状态详情出现了内部字段或未替换的数值：{actual}");
        }

        layout.FieldScroll.EnsureControlVisible(list);
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var regenIcon = list.GetChild<TextureRect>(0);
        var poisonIcon = list.GetChild<TextureRect>(1);
        var poisonStacks = poisonIcon.GetChild<Label>(0);
        var fallback = ObserverArtCatalog.Buff("unknown-status", examples.Assets);
        if (regenIcon.Texture == null || poisonIcon.Texture == null || fallback == null ||
            regenIcon.Texture == poisonIcon.Texture || regenIcon.Texture == fallback || poisonIcon.Texture == fallback ||
            fallback != GameBootstrap.Assets.Texture("buffs/default.png") || fallback != ObserverArtCatalog.Buff("unknown-status") ||
            regenIcon.Texture != examples.Assets.Texture("buffs/Element_Buff_Mu.png") ||
            poisonIcon.Texture != examples.Assets.Texture("buffs/Element_Debuff_Mu.png"))
            throw new InvalidOperationException("再生、中毒和未知状态未取得各自的图标。");
        if (regenIcon.GetChild<Label>(0).Visible || poisonStacks.Text != "3" ||
            layout.Field.GetNode<ScrollContainer>("Duel/RightActor/BuffScroll").Visible)
            throw new InvalidOperationException("单层、多层或空状态的显示不符。");
        Hover(regenIcon.GetGlobalRect().GetCenter());
        Expect("再生 ×1", "回复 1 点气血", "剩余 2 轮");
        if (Tip()!.SceneFilePath != "res://scenes/ui/BuffTip.tscn" ||
            Tip()!.GetNode<TextureRect>("%Image").Texture != regenIcon.Texture)
            throw new InvalidOperationException("Buff 提示未使用对应场景和图标。");
        Submit(fixture with { Buffs = new[] { first with { RemainingRounds = 1 }, second } });
        Expect("再生 ×1", "本轮结束时消失");
        Hover(poisonStacks.GetGlobalRect().End - new Vector2(6, 6));
        Expect("中毒 ×3", "获得 3 层五行减益", "剩余 0.35 秒");
        if (Tip()!.GetNode<TextureRect>("%Image").Texture != poisonIcon.Texture)
            throw new InvalidOperationException("切换悬停对象后仍使用旧状态图标。");
        await Screenshot(view, directory, "detail-buff");
        Submit(fixture with { Buffs = new[] { first, second with { Stacks = 2 } } });
        Expect("中毒 ×2", "获得 2 层五行减益");
        if (poisonStacks.Text != "2") throw new InvalidOperationException("指针静止时角标没有更新。");
        Hover(scroll.GetGlobalRect().Position - new Vector2(4, 4));
        if (Tip() != null) throw new InvalidOperationException("鼠标移出后仍显示 Buff 详情。");

        layout.FieldScroll.EnsureControlVisible(pack);
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        // 第二格仍命中同一卡，换到同名卡才显示这张卡的冻结和余弹。
        HoverCell(0, 1); Expect("两格水卡", "水 0/2");
        if (Tip()!.HasNode("%Counts/Ammo"))
            throw new InvalidOperationException("无弹药机制的卡出现弹药行。");
        var page = pack.GetParent<Control>();
        var originalPosition = page.Position;
        var oldPoint = pack.GetGlobalTransformWithCanvas() * pack.CellCenter(0, 1);
        page.Position += new Vector2(40, 0);
        Hover(oldPoint);
        if (Tip() != null) throw new InvalidOperationException("背包移位 40 像素后仍残留旧热区。");
        HoverCell(0, 1); Expect("两格水卡", "水 0/2");
        page.Position = originalPosition;
        HoverCell(1, 1); Expect("两格水卡", "水 0/2");
        HoverCell(0, 3); Expect("两格水卡", "水 1/3", "弹药 0/3", "已激活", "冻结");
        if (!Tip()!.HasNode("%Heading/Active") || !Tip()!.HasNode("%Heading/Frozen"))
            throw new InvalidOperationException("激活和冻结须在卡名旁独立显示。");
        await Screenshot(view, directory, "detail-card");
        pack.Submit(fixture with
        {
            Cards = cards.Select(c => c.Id == 103 ? c with { AmmoRemaining = 1, AmmoCapacity = null } : c).ToArray()
        }, snapshot.TicksPerBatch, false);
        Expect("两格水卡", "弹药 1");
        foreach (bool frozen in new[] { true, false })
        {
            pack.Submit(fixture with
            {
                Cards = cards.Select(c => c.Id == 103 ? c with
                {
                    Keywords = ["Response", "FaShu"], Phase = "Fulling", IsFrozen = frozen,
                    AssignedElements = ["Shui", "Shui", "Shui"], AmmoRemaining = null, AmmoCapacity = null
                } : c).ToArray()
            }, snapshot.TicksPerBatch, false);
            Expect("两格水卡", "水 3/3", frozen ? "冻结期间错过事件" : "等待新事件");
            if (Tip()!.HasNode("%Heading/Active") || Tip()!.HasNode("%Heading/Frozen") != frozen ||
                Tip()!.HasNode("%Heading/Waiting") == frozen || Tip()!.HasNode("%Counts/Ammo"))
                throw new InvalidOperationException("满灵待命、冻结状态或旧余弹残留。");
        }
        pack.Submit(fixture with { Cards = cards.Where(c => c.Id != 103).ToArray() }, snapshot.TicksPerBatch, false);
        if (Tip() != null) throw new InvalidOperationException("鼠标静止时，离场卡的提示未回收。");
        pack.Submit(fixture, snapshot.TicksPerBatch, false);
        HoverCell(4, 0);
        if (Tip() != null || !pack.Board.TooltipText.Contains("格 (5, 1)")) throw new InvalidOperationException("空格残留卡牌详情或丢失坐标说明。");

        layout.FieldScroll.EnsureControlVisible(list);
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Hover(poisonIcon.GetGlobalRect().GetCenter());
        Submit(fixture with { Buffs = new[] { first } });
        if (Tip() != null || list.GetChildCount() != 1) throw new InvalidOperationException("被移除的 Buff 仍可命中。");
        // 狼妖等真实修正可能没有实例 ID；相同定义和重复 ID 也要保留各自可悬停的行。
        var unnamed = Buff("Element_Debuff_Jin", 2) with { Id = null! };
        var duplicate = second with { Id = "duplicate", DefineId = "same" };
        var other = duplicate with { ObservationId = ++instance, Stacks = 19 };
        Submit(fixture with { Buffs = new[] { unnamed, duplicate, other } });
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Hover(list.GetChild<TextureRect>(0).GetGlobalRect().GetCenter());
        Expect("出血 ×2", "每轮基础补灵前", "受到 2 点伤害", "持续至战斗结束");
        var duplicateIcon = list.GetChild<TextureRect>(1);
        var lastDuplicate = list.GetChild<TextureRect>(2);
        if (duplicateIcon.Texture != fallback || lastDuplicate.Texture != fallback || lastDuplicate.GetChild<Label>(0).Text != "19")
            throw new InvalidOperationException("缺图状态没有共用通用图，或两位数角标不符。");
        Hover(duplicateIcon.GetGlobalRect().GetCenter()); Expect("中毒 ×3", "获得 3 层五行减益");
        if (Tip()!.GetNode<TextureRect>("%Image").Texture != fallback)
            throw new InvalidOperationException("悬停无专图状态时，详情没有切回正式通用图。");
        Submit(fixture with { Buffs = new[] { unnamed, duplicate with { Stacks = 2 }, other } });
        Expect("中毒 ×2", "获得 2 层五行减益");
        Submit(fixture with { Buffs = new[] { unnamed, other } });
        if (Tip() != null || list.GetChild<TextureRect>(1) != lastDuplicate || lastDuplicate.GetChild<Label>(0).Text != "19")
            throw new InvalidOperationException("移除悬停实例时影响了另一份同名状态。");
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Hover(lastDuplicate.GetGlobalRect().GetCenter()); Expect("中毒 ×19", "获得 19 层五行减益");
        Submit(fixture with { Buffs = new[] { unnamed, duplicate } });
        if (Tip() != null || list.GetChildCount() != 2) throw new InvalidOperationException("重复标识的旧命中仍存在。");

        var damage = Buff("All_DamageIn_Changed", 5);
        Submit(fixture with { Buffs = new[] { damage } });
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var damageIcon = list.GetChild<TextureRect>(0);
        Hover(damageIcon.GetGlobalRect().GetCenter());
        Expect(damage.Name, "受到的伤害 +5");
        Submit(fixture with { Buffs = new[] { damage with { Stacks = -5 } } });
        Expect(damage.Name, "受到的伤害 -5");
        if (!damageIcon.GetChild<Label>(0).Visible || damageIcon.GetChild<Label>(0).Text != "-5")
            throw new InvalidOperationException("负层数角标未跟随提示更新。");

        var overflow = Enumerable.Range(1, 12).Select(index => second with
        {
            ObservationId = ++instance, Id = $"overflow-{index}", Name = $"中毒 {index}", Stacks = index
        }).ToArray();
        Submit(fixture with { Buffs = overflow });
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var scrollBar = scroll.GetHScrollBar();
        if (!scrollBar.Visible || scrollBar.MaxValue <= scrollBar.Page) throw new InvalidOperationException("状态溢出时无法横向滚动。");
        scrollBar.Value = scrollBar.MaxValue;
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var lastIcon = list.GetChild<TextureRect>(overflow.Length - 1);
        var lastStacks = lastIcon.GetChild<Label>(0);
        if (!scroll.GetGlobalRect().Encloses(lastIcon.GetGlobalRect()) ||
            !lastIcon.GetGlobalRect().Encloses(lastStacks.GetGlobalRect()) || lastStacks.Text != "12")
            throw new InvalidOperationException($"滚动到末尾后，最后一个图标或角标显示不全。状态栏 {scroll.GetGlobalRect()}，图标 {lastIcon.GetGlobalRect()}，角标 {lastStacks.GetGlobalRect()}。");
        Hover(lastStacks.GetGlobalRect().End - new Vector2(6, 6));
        Expect($"{overflow[^1].Name} ×12", "获得 12 层五行减益");
        if (lastIcon.Texture != examples.Assets.Texture("buffs/Element_Debuff_Mu.png") ||
            Tip()!.GetNode<TextureRect>("%Image").Texture != lastIcon.Texture)
            throw new InvalidOperationException("滚动后中毒状态未继续使用对应专图。");
        await Screenshot(view, directory, "detail-buff-overflow");
        actor.Submit(npc);
        pack.Submit(npc, snapshot.TicksPerBatch, false);
        if (list.GetChildCount() != 0 || before != BattleJson.SerializeSnapshot(player.DisplaySnapshot))
            throw new InvalidOperationException("空状态或暂停时的快照发生意外变化。");
        layout.FieldScroll.ScrollVertical = 0;
        await CheckPinned(view, directory);
        await CheckTemplateTile(view);
        await CheckTemplateBackpack(view);
        await CheckSmallWindow(view);
        GD.Print($"OBSERVER_DETAIL_TARGETS_OK tick={snapshot.Tick} cards=2 buffs=2");
    }

    private static async Task CheckTemplateBackpack(BattleObserverView view)
    {
        var catalog = Xianxia.Client.Templates.TemplateCatalog.Load(GameBootstrap.ResolveDataRoot());
        var template = catalog.GetNpc("test_npc_a")!;
        var draft = Xianxia.Client.Templates.TemplateDocumentConverter.FromDefinition(template);
        // 使用真实模板界面，避免只在夹具里给空控件补一份背包。
        var panel = GD.Load<PackedScene>("res://scenes/templates/template_loadout.tscn").Instantiate<TemplateLoadoutPanel>();
        panel.Position = new Vector2(345, 40);
        view.AddChild(panel);
        var backpack = panel.Backpack;
        if (backpack.GetNode<BackpackView>("BoardSurface").SceneFilePath != "res://scenes/ui/Backpack.tscn")
            throw new InvalidOperationException("模板编辑器没有使用公共背包场景。");
        backpack.Configure(catalog, draft, true, null);
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var blade = draft.Entries.Single(entry => entry.CardDefineId == "card_fabao_jian");
        var at = backpack.GetGlobalTransformWithCanvas() * backpack.GetCellCenter(blade.Position!.Value);
        view.GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        var layer = view.GetWindow().GetNode<DetailTips>("ClientDetailTips");
        var tip = layer.GetChildren().OfType<CardTip>().Single(panel => panel.IsVisibleInTree());
        if (tip.GetNode<Label>("%Title").Text != "长剑" || tip.GetNode<Control>("%Shape").GetChildCount() != 2 ||
            !tip.GetNode<Label>("%Description").Text.Contains("己方斩击"))
            throw new InvalidOperationException("模板背包没有按草稿的实际占格和定义绑定共享详情。");
        panel.QueueFree();
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (layer.GetChildren().OfType<CardTip>().Any(panel => panel.IsVisibleInTree()))
            throw new InvalidOperationException("模板背包销毁后仍显示卡牌详情。");
        GD.Print("TEMPLATE_BACKPACK_DETAIL_OK sword=2 effect=configured");
    }

    internal static async Task CheckNumberProbe(BattleObserverView view, string directory)
    {
        // 只在明确启动的验证入口启用，正式详情走配置文案。
        var a = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
        var b = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("test_npc_b"));
        a.GetAllCards().Single(card => card.DefineId == "card_fabao_jian").GetEquip().Attack = 8;
        var scene = new CombatStage();
        scene.Init(48031, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 100);
        try
        {
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            var card = owner.GetField().Single(candidate => candidate.DefineId == "card_form_zhan");
            var projector = new BattleSnapshotProjector();
            int ReadAttack() => projector.CopyNpc(owner).Cards.Single(candidate => candidate.Id == card.ParentCardId).Equipment!.Attack;
            string key = $"{owner.Id}/{card.Id}";
            var layer = view.GetWindow().GetNode<DetailTips>("ClientDetailTips");
            var viewport = view.GetViewport();
            var at = new Vector2(340, 140);
            viewport.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            var text = new CardTipData("斩 · 数值验证", $"以 {ReadAttack()} 点发起斩击拼点。");
            DetailTips.ShowCard(view, key, text);
            var tip = layer.GetChildren().OfType<CardTip>().Single(tip => tip.IsVisibleInTree());
            if (tip.GetNode<Label>("%Description").Text != "以 8 点发起斩击拼点。")
                throw new InvalidOperationException("斩击样例未读取 8 点装备攻击力。");

            var change = new APIContext { Caster = owner, SourceCard = card, Scene = scene };
            change.Set("Domain", "Self");
            change.Set("Stat", "Attack");
            change.Set("Delta", 4f);
            change.Set("Rounds", 1);
            StageBaseFunc.ChangeEquipmentStat(change);
            DetailTips.ShowCard(view, key, text with { Description = $"以 {ReadAttack()} 点发起斩击拼点。" });
            if (layer.GetChildren().OfType<CardTip>().Single(tip => tip.IsVisibleInTree()) != tip ||
                tip.GetNode<Label>("%Description").Text != "以 12 点发起斩击拼点。" || scene.CurrentTick != 0)
                throw new InvalidOperationException("新快照未在鼠标静止时更新同一张详情。");
            await Screenshot(view, directory, "detail-number-probe");
            GD.Print("CARD_TIP_NUMBER_VIEW_OK equipment=8->12 same_instance=true mouse_static=true");
        }
        finally
        {
            DetailTips.Hide(view);
            scene.Cleanup();
        }
    }

    private static async Task CheckSmallWindow(BattleObserverView view)
    {
        var window = new Window { Size = new Vector2I(320, 242), Position = new Vector2I(80, 80), Visible = false };
        view.GetWindow().AddChild(window);
        var source = new Control();
        window.AddChild(source);
        source.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        window.Show();
        DetailTips.ShowCard(source, "small-window", new CardTipData(new string('卡', 30), new string('效', 260)));
        var layer = window.GetNode<DetailTips>("ClientDetailTips");
        var hostLayer = view.GetWindow().GetNode<DetailTips>("ClientDetailTips");
        if (hostLayer.GetChildren().OfType<CardTip>().Any(panel => panel.IsVisibleInTree()))
            throw new InvalidOperationException("独立窗口的详情出现在主窗口。");
        foreach (var at in new[] { new Vector2(4, 4), new Vector2(314, 4), new Vector2(4, 236), new Vector2(314, 236) })
        {
            window.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            for (int frame = 0; frame < 3; frame++)
                await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var panel = layer.GetChildren().OfType<CardTip>().Single();
            var bounds = new Rect2(panel.Position, panel.Size * panel.Scale);
            if (!window.GetVisibleRect().Encloses(bounds) || !panel.GetNode<Label>("%Description").Visible)
                throw new InvalidOperationException($"小窗口详情超出边界或正文未显示：{bounds}。");
        }
        window.QueueFree();
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GD.Print("SMALL_WINDOW_CARD_TIP_OK long_effect four_corners separate_window");
    }

    private static async Task CheckTemplateTile(BattleObserverView view)
    {
        var viewport = view.GetViewport();
        var tile = new TemplateCardTile { Position = new Vector2(370, 20), Size = new Vector2(110, 115) };
        var catalog = Xianxia.Client.Templates.TemplateCatalog.Load(GameBootstrap.ResolveDataRoot());
        tile.Configure(new CardDefine
        {
            ID = "detail-fixture-tile", DisplayName = "模板验证卡", SizeShape = "L3", Desc = new string('效', 240),
            ManaCost = new() { ["Huo"] = 2 }, Keywords = ["Passive"]
        }, null, false, true, definitions: catalog, assets: new ObserverArtCatalog());
        string? selected = null;
        tile.Selected += id => selected = id;
        view.AddChild(tile);
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var at = tile.GetGlobalRect().GetCenter();
        var layer = view.GetWindow().GetNode<DetailTips>("ClientDetailTips");
        void Click(Vector2 point, bool pressed) => viewport.PushInput(new InputEventMouseButton
        {
            Position = point, GlobalPosition = point, Pressed = pressed, ButtonIndex = MouseButton.Left
        }, true);
        viewport.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        var hover = layer.GetChildren().OfType<Control>().SingleOrDefault(control => control.IsVisibleInTree());
        if (hover?.GetNode<Label>("%Title").Text != "模板验证卡")
            throw new InvalidOperationException("模板卡片悬停丢失共享详情。");
        if (hover.GetNode<Control>("%Shape").GetChildCount() != 3 ||
            hover.GetNode<Control>("%Shape").GetChildren().OfType<Polygon2D>().Any(tile => tile.Polygon.Length != 6) ||
            hover.GetNode<Label>("%Description") is not { Visible: true } body || body.Text != new string('效', 240) ||
            hover.FindChildren("Description", "Label", true, false).Count != 1)
            throw new InvalidOperationException("模板卡片的三格 L 形或效果正文显示错误。");
        Click(at, true);
        var delta = new Vector2(36, 10);
        var target = at + delta;
        viewport.PushInput(new InputEventMouseMotion
        {
            Position = target, GlobalPosition = target, Relative = delta, ButtonMask = MouseButtonMask.Left
        }, true);
        if (selected != "detail-fixture-tile" || !viewport.GuiIsDragging() || hover.IsVisibleInTree())
            throw new InvalidOperationException("模板卡片悬停影响了原有点击或拖动。");
        Click(target, false);
        tile.Hide();
        tile.QueueFree();
        GD.Print("TEMPLATE_TILE_DETAIL_OK hover selection drag");
    }

    private static async Task CheckPinned(BattleObserverView view, string directory)
    {
        var viewport = view.GetViewport();
        void Move(Vector2 point, bool pressed = false) => viewport.PushInput(new InputEventMouseMotion
        {
            Position = point, GlobalPosition = point, ButtonMask = pressed ? MouseButtonMask.Left : 0
        }, true);
        void Click(Vector2 point, bool pressed) => viewport.PushInput(new InputEventMouseButton
        {
            Position = point, GlobalPosition = point, Pressed = pressed, ButtonIndex = MouseButton.Left
        }, true);
        var layer = view.GetWindow().GetNode<DetailTips>("ClientDetailTips");
        Control[] Panels() => layer.GetChildren().OfType<Control>().Where(panel => panel.IsVisibleInTree()).ToArray();
        async Task Frame() => await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        Move(new Vector2(220, 175));
        DetailTips.PinCard(view, "comparison/1", "同名法术", "第一张卡 · 备战区");
        await Frame();
        await Frame();
        Move(new Vector2(575, 175));
        DetailTips.PinCard(view, "comparison/2", "同名法术", "第二张卡 · 功法区");
        await Frame();
        await Frame();
        var panels = Panels();
        if (panels.Length != 2 || panels.Any(panel => panel.GetNode<Label>("%Title").Text != "同名法术"))
            throw new InvalidOperationException("同名卡的独立固定窗口未同时显示。");
        var first = panels[0];
        var second = panels[1];
        var firstAt = first.Position;
        var secondAt = second.Position;
        DetailTips.PinCard(view, "comparison/1", "同名法术", "第一张卡 · 备战区");
        DetailTips.UpdatePinnedCard(view, "comparison/2", "同名法术", "第二张卡 · 储物袋");
        if (Panels().Length != 2 || Panels()[1] != first ||
            second.FindChildren("Description", "Label", true, false).OfType<Label>().Single().Text != "第二张卡 · 储物袋")
            throw new InvalidOperationException("固定窗口未复用，或移动卡后仍显示旧区域。");

        var grip = first.GetNode<Label>("%Title").GetGlobalRect().GetCenter();
        var area = viewport.GetVisibleRect();
        var rect = first.GetGlobalRect();
        var offset = new Vector2(rect.End.X + 42 < area.End.X ? 35 : -35,
            rect.End.Y + 62 < area.End.Y ? 55 : -55);
        Move(grip);
        Click(grip, true);
        Move(grip + offset, true);
        Click(grip + offset, false);
        if (first.Position.DistanceTo(firstAt + offset) > 2 || second.Position != secondAt)
            throw new InvalidOperationException($"固定窗口拖动位置错误：{first.Position} 原位置 {firstAt}。");
        await Screenshot(view, directory, "detail-pinned");

        DetailTips.PinCard(view, "comparison/2", "同名法术", "第二张卡 · 储物袋");
        var close = second.FindChildren("*", "Button", true, false).OfType<Button>().Single(button => button.Text == "×");
        var closeAt = close.GetGlobalRect().GetCenter();
        Move(closeAt);
        Click(closeAt, true);
        Click(closeAt, false);
        if (Panels().Length != 1 || Panels()[0] != first)
            throw new InvalidOperationException("固定窗口的关闭操作影响了其他详情。");
        DetailTips.ClearPinnedCards(view);
        if (Panels().Length != 0) throw new InvalidOperationException("宿主清理后仍有固定详情。");
        var temporaryOwner = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        view.AddChild(temporaryOwner);
        DetailTips.PinCard(temporaryOwner, "comparison/3", "宿主详情", "检查宿主隐藏后的回收。");
        temporaryOwner.Hide();
        await Frame();
        if (Panels().Length != 0) throw new InvalidOperationException("宿主隐藏后仍有固定详情。");
        temporaryOwner.QueueFree();
        GD.Print("OBSERVER_PINNED_DETAIL_OK two-instance drag close clear owner-hidden");
    }

    private static async Task Screenshot(BattleObserverView view, string directory, string name)
    {
        // 首两帧让容器完成换行和避边定位。
        for (int frame = 0; frame < 3; frame++)
            await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = view.GetViewport().GetTexture().GetImage();
        if (image.SavePng(Path.Combine(directory, name + ".png")) != Error.Ok)
            throw new IOException("无法保存详情截图：" + name);
    }
}
