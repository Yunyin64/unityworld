using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Exploration;
using Xianxia.Client.UI.Exploration;

namespace Xianxia.Client.UI;

internal static partial class PlayerLoadoutHostCheck
{
    // 一次只开一局。分别走人物格正常收场与地图跳过，避免第二场受到上一场伤势干扰。
    internal static async Task CheckTutorialCombat(TestHome home)
    {
        var tree = home.GetTree();
        try
        {
            bool skip = OS.GetCmdlineUserArgs().Contains("--skip-replay");
            if (DisplayServer.GetName() == "headless") tree.Root.Size = new Vector2I(1920, 1080);
            await Frames(tree, 2);
            Check(tree.Root.GetVisibleRect().Size == new Vector2(1920, 1080), "教程探索检查需要 1920×1080 视口");
            if (DisplayServer.GetName() != "headless")
                Check(tree.Root.GetTexture().GetSize() == new Vector2(1920, 1080), "核对实际渲染区域为 1920×1080");
            Press(home.GetNode<Button>("%NewGame"));
            await tree.ToSignal(tree, SceneTree.SignalName.SceneChanged);
            await Frames(tree, 4);
            if (DisplayServer.GetName() == "headless") tree.Root.NotifyMouseEntered();
            var view = (ExplorationView)tree.CurrentScene;
            var map = view.GetNode<ExplorationMap>("%LocalMap");
            if (skip)
            {
                var cell = view.GetNode<CharacterCell>("%CharacterCell");
                Press(view.GetNode<Button>("%ZoomOut"));
                var timeout = Godot.Time.GetTicksMsec() + 4000;
                while (cell.Visible && Godot.Time.GetTicksMsec() < timeout) await Frames(tree, 1);
                Check(!cell.Visible && map.IsVisibleInTree(), "地图分支需要先离开人物格");
                await Frames(tree, 2);
            }
            var group = view.GetNode<BehaviorCardGroup>("%BehaviorCardGroup");
            var card = group.GetNode<Control>("%Row").GetChildren().OfType<BehaviorCardView>()
                .Single(v => v.Card.DefineId == "Behavior_explore");
            var actor = NpcMgr.Instance.GetById(card.Card.OwnerId);
            var world = WorldTime.CurrentDate;
            var train = TrainMgr.Instance.GetByNpcId(actor.Id)!;
            Check(train.NpcId == actor.Id && train.CurrentDate == new WorldDate(0) && train.ElapsedWeeks == 0,
                "新局角色拥有自己的培养日期");
            var date = new WorldDate(train.CurrentDate.ElapsedWeeks + 4);
            bool SameTrain() => ReferenceEquals(TrainMgr.Instance.GetByNpcId(actor.Id), train) &&
                train.CurrentDate == date && train.ElapsedWeeks == 4;
            var position = NpcMgr.Instance.PositionSystem.GetPosition(actor.Id)!.TileId;
            Check(card.GetNode<Label>("%Duration").Text == "4 周" && card.Card.UsageCount == 0 &&
                StoryMgr.Instance!.GetPending(actor) == null, "新局与视角切换都不提前触发探索");
            Click(tree.Root, card.GetGlobalRect().GetCenter());
            await Frames(tree, 3);
            var prompt = StoryMgr.Instance!.GetPending(actor) ?? throw new InvalidOperationException("探索未发布待答");
            var dialog = view.GetChildren().OfType<StoryDialog>().Single();
            var fight = dialog.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().Single();
            Check(fight.Text == "迎战" && dialog.GetNode<Label>("%StoryTitle").Text == "遭遇狼妖" &&
                dialog.GetNode<Label>("%StoryText").Text == prompt.Text && dialog.GetNode<Label>("%StoryDate").Text == date.ToString() &&
                dialog.GetNode<PanelContainer>("%Paper").GetGlobalRect().Encloses(fight.GetGlobalRect()) &&
                card.Card.UsageCount == 1 && SameTrain() && WorldTime.CurrentDate == world &&
                actor.GetMainGongFa() == null && !view.GetChildren().OfType<CombatPreparation>().Any(),
                "空丹田先过 4 周，唯一按钮仍需玩家确认");
            await Capture(tree, "tutorial-wolf-story.png");
            float zoom = map.Zoom;
            var center = map.GetReachedTileCenter();
            var outside = new Vector2(152, 180);
            Click(tree.Root, outside, MouseButton.WheelDown);
            Mouse(tree.Root, outside, MouseButton.Right, true);
            Move(tree.Root, outside + new Vector2(60, 40), new Vector2(60, 40), MouseButtonMask.Right);
            Mouse(tree.Root, outside + new Vector2(60, 40), MouseButton.Right, false);
            tree.Root.PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true }, true);
            tree.Root.PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = false }, true);
            EventMgr.Instance.TriggerEvent("story.show", prompt);
            await Frames(tree, 3);
            Check(ReferenceEquals(dialog, view.GetChildren().OfType<StoryDialog>().Single()) && dialog.IsVisibleInTree() &&
                map.Zoom == zoom && map.GetReachedTileCenter() == center && map.InCharacterCell == !skip &&
                !view.GetChildren().OfType<CombatPreparation>().Any() && card.Card.UsageCount == 1,
                "重复通知、滚轮、拖动和 Esc 不穿透窗口或自动提交");
            dialog.QueueFree();
            await Frames(tree, 4);
            dialog = view.GetChildren().OfType<StoryDialog>().Single();
            fight = dialog.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().Single();
            Check(ReferenceEquals(dialog.Prompt, prompt) && fight.Text == "迎战" && card.Card.UsageCount == 1 &&
                SameTrain() && WorldTime.CurrentDate == world,
                "重建弹窗仅恢复待答，不重新抽取或计时");
            Click(tree.Root, fight.GetGlobalRect().GetCenter());
            EventMgr.Instance.TriggerEvent("story.show", prompt);
            await Frames(tree, 3);
            var prep = view.GetChildren().OfType<CombatPreparation>().Single();
            var start = prep.GetNode<Button>("Body/Actions/StartButton");
            var prepare = prep.GetNode<Button>("Body/Actions/PrepareButton");
            var enemy = prep.GetNode<Label>("Body/Sides/Opponent/Name").Text;
            var prepared = train.Opponent;
            Check(prepared != null && start.Disabled && prepare.IsVisibleInTree() && enemy.Length > 0 && card.Card.UsageCount == 1 &&
                StoryMgr.Instance.GetPending(actor) == null && !view.GetChildren().OfType<StoryDialog>().Any() &&
                !view.GetChildren().OfType<CombatReplayView>().Any(), "空丹田可以查看敌人和整备，准备时不进战斗舞台");

            // 首次直接关掉紫府，第二次拖入开局书并保存。
            for (int pass = 0; pass < 2; pass++)
            {
                Press(prepare);
                await Frames(tree, 3);
                var loadout = view.GetChildren().OfType<PlayerCardLoadout>().Single();
                if (pass == 1)
                {
                    var selection = ReadView(loadout);
                    var book = selection.Cards.Single(c => c.DefineId == "Ling_WuXinLunZhuan");
                    var shelf = loadout.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
                    var board = loadout.GetNode<PlayerLoadoutGrid>("%BoardGrid");
                    await Drag(tree, shelf.GetGlobalTransformWithCanvas() * shelf.GetCellCenter(book.ShelfPosition!.Value),
                        board.GetGlobalTransformWithCanvas() * board.GetCellCenter(selection.Dantian));
                    SaveLoadout(loadout);
                }
                Press(loadout.GetNode<Button>("%CloseButton"));
                await Frames(tree, 3);
                Check(prep.IsVisibleInTree() && prep.GetNode<Label>("Body/Sides/Opponent/Name").Text == enemy &&
                    start.Disabled == (pass == 0) && card.Card.UsageCount == 1 &&
                    SameTrain() && ReferenceEquals(train.Opponent, prepared), "整备返回同一准备页和原对手，只使用正式构筑");
            }
            await Capture(tree, "tutorial-combat-ready.png");
            var method = actor.GetMainGongFa()!;
            int progress = method.CurrentPoint, realm = actor.PracticeData.RealmProgress;
            Press(start);
            var stage = view.GetChildren().OfType<CombatReplayView>().Single();
            var run = stage.Replay ?? throw new InvalidOperationException("新游戏未取得正式回放");
            var opponent = run.Snapshot.Participants.Single(n => n.Id != actor.Id);
            Check(run.Snapshot.Tick == 0 && run.Snapshot.MainPlayerId == actor.Id && opponent.Name.Length > 0 &&
                train.Opponent == null && opponent.Id == prepared!.Id &&
                !NpcMgr.Instance.CardSystem.Contains(opponent.Id) && card.Card.UsageCount == 1 &&
                !CombatMgr.Instance.combatScenes.Any() && ReferenceEquals(tree.CurrentScene, view),
                "首帧前已完成正式提交和敌人清理，当前场景、世界和玩家身份保持不变");
            var ids = actor.GetAllCardIds().ToArray();
            var pause = stage.GetNode<Button>("ReplayControls/Pause");
            Press(pause);
            Press(stage.GetNode<Button>("ReplayControls/Speed"));
            await Frames(tree, 4);
            Check(run.Paused && run.Snapshot.Tick == 0 && run.VisibleRecords.All(row => row.Tick == 0),
                "暂停换速不会推进画面或提前透露后续战报");
            await Capture(tree, "tutorial-combat-stage.png");
            if (skip) Press(stage.GetNode<Button>("ReplayControls/Skip"));
            else
            {
                Press(pause);
                // 只推进客户端的播放时钟，保留特写停顿和最后的收势。
                for (int i = 0; i < 20000 && stage.Replay != null; i++) stage._Process(.1);
                Check(run.Player.Diagnostic == null && !run.Player.HasPendingCloseUp, "回放完整消费事件并播完末击");
            }
            await Frames(tree, 2);
            var notice = view.GetNode<Control>("Hud").GetChildren().OfType<CombatNotice>().Single();
            Check(notice.IsVisibleInTree() && notice.GetNode<Label>("Text/Story").Text.Contains(opponent.Name) &&
                notice.GetNode<Control>("Text/Wounds").Visible == (run.Outcome.Wounds.Count > 0) &&
                !view.GetChildren().OfType<CombatReplayView>().Any() && card.IsVisibleInTree() && !card.Disabled,
                "恢复行为入口，按实战新伤显示唯一一条记录");
            Check(run.Complete && run.Snapshot.Result != null && run.Snapshot.Result.TotalTicks == run.Snapshot.Tick &&
                ReferenceEquals(NpcMgr.Instance.GetById(actor.Id), actor) && map.InCharacterCell == !skip &&
                NpcMgr.Instance.PositionSystem.GetPosition(actor.Id)!.TileId == position &&
                actor.GetAllCardIds().SequenceEqual(ids) && card.Card.UsageCount == 1 &&
                WorldTime.CurrentDate == world && SameTrain() &&
                method.CurrentPoint == progress && actor.PracticeData.RealmProgress == realm,
                "回放不重写消耗、伤势和使用次数，不改变原视角、地图位置、周历和修炼进度");
            await Capture(tree, "tutorial-combat-return.png");
            Click(tree.Root, card.GetGlobalRect().GetCenter());
            await Frames(tree, 2);
            Check(!view.GetChildren().OfType<StoryDialog>().Any() && !view.GetChildren().OfType<CombatPreparation>().Any() &&
                card.Card.UsageCount == 1 && SameTrain() &&
                view.GetNode<Label>("%Diagnostic").Text.Contains("已无"), "新手池抽空后不自动补回或扣周");
            await CheckLongStory(tree, view, date);
            GD.Print($"TUTORIAL_COMBAT_OK skip={skip} ticks={run.Snapshot.Tick}");
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"TUTORIAL_COMBAT_FAILED {error}");
            tree.Quit(1);
        }
    }

    // 长文与多选只在视图夹具中提供，不向正式新手池补第二个事件。
    private static async Task CheckLongStory(SceneTree tree, ExplorationView view, WorldDate date)
    {
        var dialog = GD.Load<PackedScene>("res://scenes/exploration/StoryDialog.tscn").Instantiate<StoryDialog>();
        view.AddChild(dialog);
        string selected = "";
        dialog.Render(date, "山中问路", string.Join("\n", Enumerable.Repeat("山道入云，路旁石碑的字迹已被苔藓覆去。", 30)),
            [new("river", "沿溪水走"), new("pine", "往松林去")], id => selected += id);
        await Frames(tree, 4);
        var scroll = dialog.GetNode<ScrollContainer>("%Reading");
        var buttons = dialog.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().ToArray();
        Check(scroll.GetVScrollBar().Visible && buttons.Select(button => button.Text).SequenceEqual(["沿溪水走", "往松林去"]) &&
            buttons.All(button => dialog.GetNode<PanelContainer>("%Paper").GetGlobalRect().Encloses(button.GetGlobalRect())) &&
            scroll.GetGlobalRect().End.Y <= buttons[0].GetGlobalRect().Position.Y, "长正文可滚动，不遮住两个有序选项");
        Click(tree.Root, scroll.GetGlobalRect().GetCenter(), MouseButton.WheelDown);
        await Frames(tree, 2);
        Check(scroll.ScrollVertical > 0, "滚轮可阅读后文");
        Click(tree.Root, buttons[1].GetGlobalRect().GetCenter());
        Check(selected == "pine", "第二个按钮只提交自己的 ID");
        dialog.QueueFree();
    }
}
