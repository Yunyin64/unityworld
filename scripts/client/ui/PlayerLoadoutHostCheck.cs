using Godot;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>通过首页和另一个宿主验证配装窗口的角色、输入和世界边界。</summary>
internal static partial class PlayerLoadoutHostCheck
{
    internal static async Task Run(TestHome home, bool cardTipOnly = false, bool rewardPickerOnly = false)
    {
        var tree = home.GetTree();
        try
        {
            if (DisplayServer.GetName() == "headless") tree.Root.Size = new Vector2I(1920, 1080);
            await Frames(tree, 2);
            Check(tree.Root.GetVisibleRect().Size == new Vector2(1920, 1080), "配装检查需要 1920×1080 的视口。");
            Check(WorldMgr._domains.Count == 0, "首页空闲时已有世界。");
            if (rewardPickerOnly)
            {
                if (DisplayServer.GetName() == "headless") tree.Root.NotifyMouseEntered();
                await CheckRewardPicker(home);
                tree.Quit();
                return;
            }
            string source = Path.Combine(GameBootstrap.ResolveDataRoot(), "Data", "Npc", "Test.json");
            byte[] before = SHA256.HashData(File.ReadAllBytes(source));
            var entry = home.GetNode<Button>("%CardLoadout");
            Press(entry);
            await Frames(tree, 2);
            var overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
            var actor = overlay.ActorId is int id ? NpcMgr.Instance.GetById(id) : null;
            if (actor == null) throw new InvalidOperationException("背包没有关联到实际角色。");
            int actorId = actor.Id, held = actor.GetAllCards().Count;
            Check(held > 5 && overlay.IsVisibleInTree(), "未打开真实角色配装。");
            if (DisplayServer.GetName() == "headless") tree.Root.NotifyMouseEntered();
            if (cardTipOnly)
            {
                await CheckCardTip(overlay);
                tree.Quit();
                return;
            }
            // 后续检查沿用这里保存的配装，并验证未保存的拖放在重开时丢弃。
            await Capture(tree, "empty-dantian.png");
            var sword = await CheckGrid(overlay, actor);
            held++; // 主功法进度条领取了一张金斩。

            Press(overlay.GetNode<Button>("%CloseButton"));
            await Frames(tree, 2);
            Check(!home.GetChildren().OfType<PlayerCardLoadout>().Any(), "首页子窗口未释放。");
            Press(entry);
            await Frames(tree, 2);
            overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
            Check(ReferenceEquals(NpcMgr.Instance.GetById(actorId), actor) &&
                actor.GetAllCards().Count == held, "重开后更换了角色或重复发卡。");
            Check(ReadView(overlay).Cards.Single(card => card.Id == sword).BoardPosition == new BackpackPosition(4, 3),
                "重开后备战长剑的位置丢失。");
            CheckCombat(actor, sword);
            await CheckMainRemoval(overlay, actor);
            await CheckEquipmentForms(overlay, actor, sword);
            await CheckPathDrops(overlay, actor, sword);
            Press(overlay.GetNode<Button>("%CloseButton"));
            await Frames(tree, 2);

            await CheckWidePreparation(home);
            await CheckShelfShapes(home, entry, actor);
            await CheckEmbeddedHost(home, actor);
            Press(home.GetNode<Button>("%LeaveLoadoutSession"));
            Check(WorldMgr._domains.Count == 0, "结束配装测试后世界仍存活。");
            Check(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))), "配装编辑写入了源模板。");
            GD.Print($"PLAYER_LOADOUT_HOME_OK actor={actorId} cards={held} world=disposed");
            await CheckTemplateRotation(home);
            await CheckRewardPicker(home);
            Press(home.GetNode<Button>("%MapTest"));
            for (int frame = 0; frame < 12 && tree.CurrentScene?.SceneFilePath != GameBootstrap.ExplorationScene; frame++)
                await Frames(tree, 1);
            Check(tree.CurrentScene?.SceneFilePath == GameBootstrap.ExplorationScene && WorldMgr._domains.Count > 0,
                "既有地图工具没有正常打开。");
            GD.Print("PLAYER_LOADOUT_HOME_MAP_REGRESSION_OK");
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"PLAYER_LOADOUT_HOST_FAILED {error}");
            tree.Quit(1);
        }
    }

    private static async Task CheckEmbeddedHost(Control home, Npc actor)
    {
        var game = home.GetTree();
        var host = new Control { Name = "LoadoutOverlayCheckHost" };
        home.AddChild(host);
        host.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var bottom = new Button { Text = "宿主动作", Position = new Vector2(4, 4), Size = new Vector2(120, 45) };
        host.AddChild(bottom);
        int pressed = 0;
        bottom.Pressed += () => pressed++;
        var scene = GD.Load<PackedScene>("res://scenes/loadout/player_card_loadout.tscn");
        var overlay = scene.Instantiate<PlayerCardLoadout>();
        overlay.Closed += overlay.QueueFree;
        host.AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        overlay.Open(actor);
        await Frames(game, 2);
        Check(bottom.IsVisibleInTree(), "打开配装后宿主画面消失。");
        var eventPosition = bottom.GetGlobalRect().GetCenter();
        Click(game.Root, eventPosition);
        await Frames(game, 1);
        Check(pressed == 0, "配装打开时点击穿透到宿主。");
        // 过周用独立修士，不让前面装备和伤势场景的最终配装决定能否过线。
        var birth = NpcDefineMgr.ToBirthContext(new NpcDefine
        {
            ID = "test_week_main", InitRealmId = "ling_qi_refining",
            InitGongFa = [new() { DefineId = "Ling_XuanRui", CurrentPoint = 95 }]
        });
        birth.AssemblySource = NpcAssemblySource.Player;
        var student = NpcMgr.Instance.Birth(birth);
        try
        {
            Check(student.SelectMainGongFa(student.GetAllSlots().Single().Id).Success, "装上 95 点玄锐诀");
            overlay.Open(student);
            await CheckCultivationWeek(overlay, student);
        }
        finally
        {
            overlay.Open(actor);
            NpcMgr.Instance.Remove(student.Id);
        }
        await CheckPinnedRewardNodes(overlay, actor);
        overlay.Close();
        await Frames(game, 2);
        Click(game.Root, eventPosition);
        await Frames(game, 1);
        Check(pressed == 1, $"关闭配装后宿主未恢复点击，触发次数 {pressed}。");
        Check(ReferenceEquals(NpcMgr.Instance.GetById(actor.Id), actor), "共享宿主丢失当前角色。");

        var second = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
        Check(NpcMgr.Instance.Add(second.Id, second), "第二名角色未成功登记。");
        var other = scene.Instantiate<PlayerCardLoadout>();
        other.Closed += other.QueueFree;
        host.AddChild(other);
        other.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        other.Open(second);
        await Frames(game, 2);
        var firstIds = actor.GetAllCardIds().ToHashSet();
        var secondIds = second.GetAllCardIds().ToHashSet();
        var cards = ReadView(other).Cards;
        Check(cards.Count > 0 && cards.All(card => secondIds.Contains(card.Id) && !firstIds.Contains(card.Id)),
            "从同一宿主打开另一个角色时沿用了上一位角色的卡。");
        CheckResidentWounds(other, second);
        other.Close();
        await Frames(game, 2);
        host.QueueFree();
        GD.Print($"PLAYER_LOADOUT_EMBEDDED_OK actor={actor.Id} other={second.Id} input=blocked_then_restored isolated=true");
    }

    private static void Click(Viewport viewport, Vector2 position, MouseButton button = MouseButton.Left, bool shift = false)
    {
        Move(viewport, position, Vector2.Zero);
        Mouse(viewport, position, button, true, shift);
        Mouse(viewport, position, button, false, shift);
    }

    private static async Task HoverUntil(SceneTree scene, Func<Vector2> target, Func<bool> reached)
    {
        // 实窗的原生鼠标事件可能晚于布局更新，等实际命中后再断言。
        for (int frame = 0; frame < 8 && !reached(); frame++)
        {
            var position = target();
            Move(scene.Root, position - Vector2.One, -Vector2.One);
            Move(scene.Root, position, Vector2.One);
            await Frames(scene, 1);
        }
    }

    // 独立图形验收在等大的子视口内分发输入，避免系统指针在无人桌面返回无效坐标。
    private static Viewport InputSurface(Viewport viewport) =>
        viewport.GetNodeOrNull<SubViewport>("LoadoutCheckSurface") ?? viewport;

    private static void Move(Viewport viewport, Vector2 position, Vector2 delta, MouseButtonMask buttons = 0)
    {
        var surface = InputSurface(viewport);
        var motion = new InputEventMouseMotion
        {
            Position = position, GlobalPosition = position, Relative = delta, ButtonMask = buttons
        };
        if (surface is SubViewport)
        {
            // 固定详情仍挂在根窗口，优先按窗口命中处理。拖动期间由起拖视口独占输入。
            if (surface != viewport && !surface.GuiIsDragging())
            {
                viewport.PushInput(motion, true);
                if (viewport.GuiGetHoveredControl() != null) return;
            }
            surface.PushInput(motion, true);
            return;
        }
        viewport.WarpMouse(position);
        if (DisplayServer.GetName() == "headless")
        {
            // Godot 拖放使用全局鼠标位置。无头时由 Input 注入移动事件更新该坐标。
            Input.ParseInputEvent(motion);
            Input.FlushBufferedEvents();
        }
        else viewport.PushInput(motion, true);
    }

    private static void Mouse(Viewport viewport, Vector2 position, MouseButton button, bool down, bool shift = false)
    {
        var surface = InputSurface(viewport);
        var receiver = surface.GuiIsDragging() || viewport.GuiGetHoveredControl() == null ? surface : viewport;
        receiver.PushInput(new InputEventMouseButton
        {
            Position = position, GlobalPosition = position, ButtonIndex = button, Pressed = down, ShiftPressed = shift,
            ButtonMask = down ? (button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right) : 0
        }, true);
    }

    private static void SaveLoadout(PlayerCardLoadout overlay)
    {
        var button = overlay.GetNode<Button>("%SaveButton");
        Check(!button.Disabled, "有未保存的草稿时保存按钮应可用。");
        Click(button.GetViewport(), button.GetGlobalRect().GetCenter());
    }

    private static void Press(Button button) => button.EmitSignal(Button.SignalName.Pressed);

    private static PlayerLoadoutView ReadView(PlayerCardLoadout overlay) => overlay.View ??
        throw new InvalidOperationException("配装窗口尚未生成视图。");

    private static async Task Frames(SceneTree tree, int count)
    {
        for (int i = 0; i < count; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task Capture(SceneTree tree, string name)
    {
        if (DisplayServer.GetName() == "headless" ||
            ObserverSessionOutput.Argument("--player-loadout-captures=") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        await tree.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = tree.Root.GetTexture().GetImage();
        Check(image.SavePng(Path.Combine(directory, name)) == Error.Ok, $"无法保存截图 {name}。");
    }

    private static void Check(bool passed, string message, [CallerMemberName] string scenario = "")
    {
        if (!passed) throw new InvalidOperationException($"[{scenario}] {message}");
    }
}
