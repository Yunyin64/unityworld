using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;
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
            // 独立败退样本只给主功法留空间，第一张伤势就能触发真实败退。
            bool defeat = OS.GetCmdlineUserArgs().Contains("--combat-defeat");
            if (defeat) actor.Stats.AddModifier("SpMax", StatModifier.Override(1, "tutorial-defeat"));
            var world = WorldTime.CurrentDate;
            var train = TrainMgr.Instance.GetByNpcId(actor.Id)!;
            var session = GameBootstrap.CurrentGame ?? throw new InvalidOperationException("新局没有正式会话。");
            var sect = session.PlayerSect ?? throw new InvalidOperationException("新局没有玩家组织。");
            Check(ReferenceEquals(SectMgr.Instance.GetById(sect.Id), sect) && sect.CreatedWeek == world.ElapsedWeeks &&
                sect.FoundedWeek == null && sect.MemberCount == 1 && sect.HasMember(actor.Id) &&
                ReferenceEquals(session.CurrentPlayer(), actor) && ReferenceEquals(session.Training, train) &&
                session.Snapshot.NpcId == actor.Id, "新局先有未建宗的组织，首位成员与培养、地图、行为卡归属一致");
            Check(train.NpcId == actor.Id && train.CurrentDate == new WorldDate(0) && train.ElapsedWeeks == 0,
                "新局角色拥有自己的培养日期");
            if (!skip)
            {
                var cell = view.GetNode<CharacterCell>("%CharacterCell");
                cell.GetNode<Control>("%Character").GetNode<CharacterMenu>("%CharacterMenu")
                    .GetNode<CharacterMenuButton>("Info").EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(tree, 2);
                var info = view.GetChildren().OfType<CharacterInfo>().Single();
                Check(info.GetNode<Label>("%Age").Text == "16 岁" &&
                    info.GetNode<Label>("%Health").Text == "14200 点（余寿 284 年）" &&
                    info.GetNode<Label>("%WeeklyLoss").Text.Contains("伤势额外消耗 0 点"),
                    "开局人物信息区分年龄、余寿和每周伤损");
                Press(info.GetNode<Button>("%CloseButton"));
                await Frames(tree, 2);
                Check(train.ElapsedWeeks == 0 && actor.GetHealth() == 14200, "查看信息不推进健康");
            }
            var date = new WorldDate(train.CurrentDate.ElapsedWeeks + 4);
            bool SameTrain() => ReferenceEquals(TrainMgr.Instance.GetByNpcId(actor.Id), train) &&
                train.CurrentDate == date && train.ElapsedWeeks == 4;
            var position = NpcMgr.Instance.PositionSystem.GetPosition(actor.Id)!.TileId;
            Check(card.GetNode<Label>("%Duration").Text == "4 周" && card.Card.UsageCount == 0 &&
                StoryMgr.Instance!.GetPending(actor) == null, "新局与视角切换都不提前触发探索");
            Click(tree.Root, card.GetGlobalRect().GetCenter());
            await Frames(tree, 3);
            var prompt = StoryMgr.Instance!.GetPending(actor) ?? throw new InvalidOperationException("探索未发布待答");
            // 保留待答的狼妖事件，检查仅离开培养时不会结束本轮或重复开池。
            session.LeaveTraining();
            Check(ReferenceEquals(session.PlayerSect, sect) && session.ActiveNpcId == null && session.Training == null &&
                session.CurrentPlayer() == null && SameTrain() && !session.CanSave(null),
                "解除培养绑定后保留原组织和轮次，待答故事仍禁止保存");
            Check(session.TryEnterTraining(actor.Id) && ReferenceEquals(session.CurrentPlayer(), actor) &&
                ReferenceEquals(session.Training, train) && session.Snapshot.Date == date && session.Snapshot.Position == position &&
                ReferenceEquals(StoryMgr.Instance.GetPending(actor), prompt) && SameTrain() && WorldTime.CurrentDate == world,
                "再次进入成员培养时保留原日期、位置和待答故事");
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
                    await Capture(tree, "tutorial-loadout-before.png");
                    // 录制战斗画面时可由紫府自己的放置入口准备同一份草稿。交互验收仍完整走原生拖放。
                    if (OS.GetCmdlineUserArgs().Contains("--combat-capture"))
                        loadout.Place(book.Id, selection.Dantian, "board", BackpackRotation.None, main: true);
                    else
                        await Drag(tree, shelf.GetGlobalTransformWithCanvas() * shelf.GetCellCenter(book.ShelfPosition!.Value),
                            board.GetGlobalTransformWithCanvas() * board.GetCellCenter(selection.Dantian), surface: shelf.GetViewport());
                    await Capture(tree, "tutorial-loadout-after.png");
                    SaveLoadout(loadout);
                }
                Press(loadout.GetNode<Button>("%CloseButton"));
                await Frames(tree, 3);
                Check(prep.IsVisibleInTree() && prep.GetNode<Label>("Body/Sides/Opponent/Name").Text == enemy &&
                    start.Disabled == (pass == 0) && card.Card.UsageCount == 1 &&
                    SameTrain() && ReferenceEquals(train.Opponent, prepared), "整备返回同一准备页和原对手，只使用正式构筑");
            }
            await Capture(tree, "tutorial-combat-ready.png");
            string? clip = ObserverSessionOutput.Argument("--combat-clip=");
            int frame = 0;
            async Task Film(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    await tree.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = tree.Root.GetTexture().GetImage();
                    Check(image.SaveJpg(System.IO.Path.Combine(clip!, $"frame-{frame++:D4}.jpg"), .96f) == Error.Ok,
                        "战斗演出逐帧写出失败");
                }
            }
            if (clip != null) await Film(55);
            var playerBoard = prep.GetNode<BackpackView>("Body/Sides/Player/Board");
            var enemyBoard = prep.GetNode<BackpackView>("Body/Sides/Opponent/Board");
            var playerStart = playerBoard.GetGlobalRect().GetCenter();
            var enemyStart = enemyBoard.GetGlobalRect().GetCenter();
            var method = actor.GetMainGongFa()!;
            int progress = method.CurrentPoint, realm = actor.PracticeData.RealmProgress;
            int ItemCount() => actor.InventoryData.GetAllItems().Sum(c => c.IsConsume ? c.GetStack() : 1);
            int itemsBefore = ItemCount();
            long health = actor.GetHealth();
            void Hit(Button button)
            {
                Check(button.IsVisibleInTree() && !button.Disabled, $"可以点击「{button.Text}」");
                Click(tree.Root, button.GetGlobalTransformWithCanvas() * (button.Size / 2));
            }
            Hit(start);
            var stage = view.GetChildren().OfType<CombatReplayView>().Single();
            var run = stage.Replay ?? throw new InvalidOperationException("新游戏未取得正式回放");
            var opponent = run.Snapshot.Participants.Single(n => n.Id != actor.Id);
            int itemsAfter = ItemCount();
            if (defeat) Check(run.Outcome.Winner == CombatTeam.TeamB && run.Outcome.Drops.Count == 0,
                "受伤超出一格容量时玩家实际败退，未获掉落");
            Check(run.Outcome.Drops.Count == (run.Outcome.Winner == CombatTeam.TeamA ? 1 : 0) &&
                itemsAfter == itemsBefore + run.Outcome.Drops.Count &&
                run.Outcome.Drops.All(id => actor.InventoryData.GetAllItems().Any(c => c.DefineId == id)),
                "播放首帧前已按胜负入库，掉落记录对应实际物品");
            Check(run.Snapshot.Tick == 0 && run.Snapshot.MainPlayerId == actor.Id && opponent.Name.Length > 0 &&
                train.Opponent == null && opponent.Id == prepared!.Id &&
                !NpcMgr.Instance.CardSystem.Contains(opponent.Id) && card.Card.UsageCount == 1 &&
                !CombatMgr.Instance.combatScenes.Any() && ReferenceEquals(tree.CurrentScene, view),
                "首帧前已完成正式提交和敌人清理，当前场景、世界和玩家身份保持不变");
            var ids = actor.GetAllCardIds().ToArray();
            int loss = actor.GetWeeklyWoundLoss();
            if (clip != null)
            {
                while (!stage.ShowingResult && frame < 3600) await Film(1);
                Check(run.Complete && stage.ShowingResult && run.Player.Diagnostic == null, "自然播放需要完成退场");
                await Film(65);
                Hit(stage.GetNode<Button>("%Replay"));
                await Film(96);
                Hit(stage.GetNode<Button>("ReplayControls/Skip"));
                await Film(45);
                Hit(stage.GetNode<Button>("%Return"));
                await Film(50);
                Check(!view.GetChildren().OfType<CombatReplayView>().Any() && actor.GetAllCardIds().SequenceEqual(ids) &&
                    actor.GetWeeklyWoundLoss() == loss && ItemCount() == itemsAfter && card.Card.UsageCount == 1,
                    "全速自然播放、重放、跳过后返回原视角且只结算一次");
                GD.Print($"COMBAT_CLIP_OK frames={frame} tick={run.Snapshot.Tick}");
                tree.Quit();
                return;
            }
            // 按可复现的时间点采样，保留真实节点、信号和渲染。
            stage.SetProcess(false);
            await Frames(tree, 3);
            stage._Process(.34);
            Check(stage.Entering && run.Snapshot.Tick == 0 &&
                stage.Layout.Canvas.GetNode<Control>("RightStats").Modulate.A == 0 &&
                stage.Layout.Packs[0].GetParent<Control>().GetNode<Label>("Scan").Modulate.A == 0 &&
                playerBoard.IsVisibleInTree() && enemyBoard.IsVisibleInTree() &&
                playerBoard.GetGlobalRect().GetCenter().X < playerStart.X && enemyBoard.GetGlobalRect().GetCenter().X > enemyStart.X,
                $"原两块盘面连续分开，过场不消耗逻辑步。左 {playerStart} → {playerBoard.GetGlobalRect().GetCenter()}，右 {enemyStart} → {enemyBoard.GetGlobalRect().GetCenter()}");
            await Capture(tree, "tutorial-combat-travel.png");
            stage._Process(.70);
            Check(stage.Entering && run.Snapshot.Tick == 0 && stage.GetNode<Label>("Announcement/Text").Text == "战斗开始！" &&
                ReferenceEquals(stage.Layout.Packs[0].Board, playerBoard) && ReferenceEquals(stage.Layout.Packs[1].Board, enemyBoard),
                "开场字幕和实际格盘同时在场，第一击尚未播放");
            await Capture(tree, "tutorial-combat-start.png");
            stage._Process(1);
            await Frames(tree, 2);
            var pause = stage.GetNode<Button>("ReplayControls/Pause");
            Hit(pause);
            var speed = stage.GetNode<Button>("ReplayControls/Speed");
            Hit(speed);
            if (ObserverSessionOutput.Argument("--combat-speed=") is string value)
            {
                double rate = double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                Check(BattleObserverSession.PlaybackSpeeds.Contains(rate), "正式回放需要使用已有的倍速档位");
                for (int i = 0; i < BattleObserverSession.PlaybackSpeeds.Count && stage.Layout.PlaybackSpeed != rate; i++)
                    Hit(speed);
                Check(stage.Layout.PlaybackSpeed == rate, "实际命中倍速控件并切换到指定档位");
            }
            double playbackSpeed = stage.Layout.PlaybackSpeed;
            await Frames(tree, 4);
            Check(run.Paused && run.Snapshot.Tick == 0 && run.VisibleRecords.All(row => row.Tick == 0),
                "暂停换速不会推进画面或提前透露后续战报");
            await Capture(tree, "tutorial-combat-stage.png");
            var skipButton = stage.GetNode<Button>("ReplayControls/Skip");
            string? stopAt = ObserverSessionOutput.Argument("--skip-at=");
            if (skip && stopAt == null) Hit(skipButton);
            else
            {
                Hit(pause);
                bool capturedHit = false, capturedEntry = false, capturedDefeat = false;
                for (int i = 0; i < 20000 && !stage.ShowingResult && stage.Replay != null; i++)
                {
                    stage._Process(.016);
                    var active = run.Player.ActiveCues;
                    if (active.Any(c => c.Exchange?.Involves(opponent.Id) == true))
                    {
                        int side = stage.Layout.Stage.IndexOf(opponent.Id);
                        Check(side >= 0 && stage.Layout.Stage.AlphaAt(side) > .45f &&
                            stage.Layout.Packs[1].NpcId == opponent.Id, "出手期间灰狼和目标盘面都在场");
                        if (!capturedHit && active.Any(c => c.Exchange != null && c.Progress < c.ContactProgress))
                        {
                            capturedHit = true;
                            if (stopAt == "hit") { Hit(skipButton); break; }
                            var held = BattleJson.SerializeSnapshot(run.Player.DisplaySnapshot);
                            int count = run.VisibleRecords.Count;
                            Hit(stage.Layout.Log.ExpandButton);
                            stage._Process(.5);
                            Check(stage.Layout.Log.IsExpanded && run.VisibleRecords.Count == count &&
                                held == BattleJson.SerializeSnapshot(run.Player.DisplaySnapshot), "命中前展开战报冻结同一画面");
                            Hit(stage.Layout.Log.CloseButton);
                        }
                    }
                    if (!capturedEntry && active.Any(c => c.Event.CardAdded != null && c.Progress > .35f))
                    {
                        capturedEntry = true;
                        if (stopAt == "entry") { Hit(skipButton); break; }
                    }
                    if (!capturedDefeat && active.Any(c => c.DepartureId.HasValue && c.Progress > .35f))
                    {
                        capturedDefeat = true;
                        if (stopAt == "defeat") { Hit(skipButton); break; }
                        await Capture(tree, "tutorial-combat-departure.png");
                    }
                }
                Check(stopAt == null ? capturedHit && capturedEntry && capturedDefeat :
                    stopAt switch { "hit" => capturedHit, "entry" => capturedEntry, "defeat" => capturedDefeat, _ => false },
                    "正式战斗到达指定的交手、落格和退场时点");
                Check(run.Player.Diagnostic == null && !run.Player.HasPendingCloseUp, "回放完整消费或取消排队动作");
            }
            stage._Process(.55);
            string verdict = run.Outcome.Winner switch
            {
                CombatTeam.TeamA => "玩家胜利！", CombatTeam.TeamB => "玩家败退！", _ => "未分胜负"
            };
            Check(run.Complete && stage.ShowingResult && stage.GetNode<Label>("Announcement/Text").Text == verdict &&
                stage.GetNode<Button>("%Return").IsVisibleInTree() && stage.GetNode<Button>("%Replay").IsVisibleInTree() &&
                !view.GetNode<Control>("Hud").GetChildren().OfType<CombatNotice>().Any(), "留在真实战果页，返回前不重复展示通知");
            await Capture(tree, "tutorial-combat-result.png");
            int totalRecords = run.VisibleRecords.Count;
            var terminal = BattleJson.SerializeSnapshot(run.Snapshot);
            await Frames(tree, 2);
            Hit(stage.GetNode<Button>("%Review"));
            Check(stage.Layout.Log.IsExpanded && stage.Layout.Log.VisibleRecords.Count == totalRecords, "战果可查看完整战报");
            await Frames(tree, 2);
            Hit(stage.Layout.Log.CloseButton);
            for (int pass = 0; pass < 2; pass++)
            {
                stage._Process(.55);
                await Frames(tree, 2);
                Hit(stage.GetNode<Button>("%Replay"));
                Check(!stage.ShowingResult && stage.Entering && !run.Complete && run.Snapshot.Tick == 0 &&
                    run.VisibleRecords.All(r => r.Tick == 0) && !run.Player.HasDeparted(opponent.Id) &&
                    stage.Layout.Packs[1].NpcId == opponent.Id && stage.Layout.Stage.AlphaAt(stage.Layout.Stage.IndexOf(opponent.Id)) > .95f,
                    "重放回到同一对手、开场状态和战报起点");
                stage._Process(1.2);
                if (pass == 0)
                {
                    stage._Process(.2);
                    await Capture(tree, "tutorial-combat-replay.png");
                    Hit(skipButton);
                }
                else
                {
                    for (int i = 0; i < 20000 && !stage.ShowingResult; i++) stage._Process(.1);
                }
                Check(run.Complete && stage.ShowingResult && totalRecords == run.VisibleRecords.Count &&
                    BattleJson.SerializeSnapshot(run.Snapshot) == terminal && actor.GetAllCardIds().SequenceEqual(ids) &&
                    actor.GetWeeklyWoundLoss() == loss && ItemCount() == itemsAfter && card.Card.UsageCount == 1,
                    "重放和跳过复用原记录，物品、伤势和用卡次数没有二次提交");
            }
            stage._Process(.55);
            await Frames(tree, 2);
            Hit(stage.GetNode<Button>("%Return"));
            await tree.ToSignal(tree.CreateTimer(.45), SceneTreeTimer.SignalName.Timeout);
            await Frames(tree, 2);
            var notice = view.GetNode<Control>("Hud").GetChildren().OfType<CombatNotice>().Single();
            var drops = notice.GetNode<HFlowContainer>("Text/Drops");
            Check(drops.Visible == (run.Outcome.Drops.Count > 0) &&
                (!drops.Visible || drops.GetChildren().OfType<Label>().Select(label => label.Text).SequenceEqual(
                    [opponent.Name + "掉落了", CardDefineMgr.Instance.Get(run.Outcome.Drops.Single()).DisplayName])),
                "实际掉落紧随新伤，敌人名和物品名来自本场，没有掉落时整行隐藏");
            Check(notice.IsVisibleInTree() && notice.GetNode<Label>("Text/Story").Text.Contains(opponent.Name) &&
                notice.GetNode<Control>("Text/Wounds").Visible == (run.Outcome.Wounds.Count > 0) &&
                !view.GetChildren().OfType<CombatReplayView>().Any() && card.IsVisibleInTree() && !card.Disabled,
                "恢复行为入口，按实战新伤显示唯一一条记录");
            Check(run.Complete && run.Snapshot.Result != null && run.Snapshot.Result.TotalTicks == run.Snapshot.Tick &&
                ReferenceEquals(NpcMgr.Instance.GetById(actor.Id), actor) && map.InCharacterCell == !skip &&
                NpcMgr.Instance.PositionSystem.GetPosition(actor.Id)!.TileId == position &&
                actor.GetAllCardIds().SequenceEqual(ids) && ItemCount() == itemsAfter && card.Card.UsageCount == 1 &&
                actor.GetHealth() == health && actor.GetWeeklyWoundLoss() == loss &&
                WorldTime.CurrentDate == world && SameTrain() &&
                method.CurrentPoint == progress && actor.PracticeData.RealmProgress == realm,
                "回放不重复发奖或写入消耗、伤势和使用次数，不改变原视角、地图位置、周历和修炼进度");
            await Capture(tree, "tutorial-combat-return.png");
            if (!skip) await CheckHealing(tree, view, group, actor, train, pending: false);
            long beforeAdmission = train.ElapsedWeeks;
            var previousBooks = actor.GetAllSlots().Select(b => b.Id).ToHashSet();
            Click(tree.Root, card.GetGlobalRect().GetCenter());
            await Frames(tree, 3);
            var admission = view.GetChildren().OfType<StoryDialog>().Single();
            var accept = admission.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().Single();
            var admissionPaper = admission.GetNode<PanelContainer>("%Paper");
            Check(admission.GetGlobalRect().Encloses(admissionPaper.GetGlobalRect()) &&
                admissionPaper.GetGlobalRect().Encloses(accept.GetGlobalRect()) &&
                (admission.Size.X < 1088 || admission.Size.Y < 752 ||
                    !admission.GetNode<ScrollContainer>("%Reading").GetVScrollBar().Visible),
                "简章和收书按钮留在窗口内，能放下完整纸面时正文无需滚动");
            Check(admission.GetNode<Label>("%StoryTitle").Text == "灵修招生简章" && accept.Text == "收下功法" &&
                actor.GetAllSlots().Count == previousBooks.Count && card.Card.UsageCount == 2 &&
                train.ElapsedWeeks == beforeAdmission + 4, "再次探索显示简章，确认前不授书");
            Click(tree.Root, accept.GetGlobalRect().GetCenter());
            await Frames(tree, 3);
            var received = actor.GetAllSlots().Where(b => !previousBooks.Contains(b.Id)).ToArray();
            Check(received.Length == 5 && received.All(b => b.CurrentPoint == 0) && actor.GetMainGongFa()?.Id == method.Id &&
                !view.GetChildren().OfType<StoryDialog>().Any() && WorldTime.CurrentDate == world &&
                map.InCharacterCell == !skip, "收下五本零进度功法，保留原视角、世界日期和主功法");
            if (skip) await CheckHealing(tree, view, group, actor, train, pending: true);

            long beforeBandit = train.ElapsedWeeks;
            Hit(card);
            await Frames(tree, 3);
            var ambush = view.GetChildren().OfType<StoryDialog>().Single();
            Check(ambush.GetNode<Label>("%StoryTitle").Text == "拦路强盗" && train.ElapsedWeeks == beforeBandit + 4 &&
                card.Card.UsageCount == 3 && train.Opponent == null, "收书后主动探索才遇强盗");
            Hit(ambush.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().Single());
            await Frames(tree, 3);
            var secondPrep = view.GetChildren().OfType<CombatPreparation>().Single();
            Check(secondPrep.GetNode<Label>("Body/Sides/Opponent/Name").Text == "拦路强盗" &&
                train.Opponent?.GetMainGongFa()?.DefineId == "wu_stone_body", "准备页展示强盗本人的武修构筑");
            Hit(secondPrep.GetNode<Button>("Body/Actions/StartButton"));
            var secondFight = view.GetChildren().OfType<CombatReplayView>().Single();
            bool won = secondFight.Replay!.Outcome.Winner == CombatTeam.TeamA;
            secondFight.SetProcess(false);
            await Frames(tree, 3);
            secondFight._Process(2.1);
            await Frames(tree, 2);
            Hit(secondFight.GetNode<Button>("ReplayControls/Skip"));
            secondFight._Process(.55);
            await Frames(tree, 2);
            Check(!view.GetChildren().OfType<StoryDialog>().Any(), "求饶不能盖住战斗或战果页");
            Hit(secondFight.GetNode<Button>("%Return"));
            await tree.ToSignal(tree.CreateTimer(.45), SceneTreeTimer.SignalName.Timeout);
            await Frames(tree, 3);
            var surrender = view.GetChildren().OfType<StoryDialog>().SingleOrDefault();
            Check((surrender != null) == won && actor.GetAllCards().Count(c => c.IsEquipCard) == (won ? 1 : 0),
                "只有战胜强盗才交剑并显示求饶");
            if (surrender != null)
            {
                Hit(surrender.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().Single());
                await Frames(tree, 3);
            }
            Check(actor.GetAllSlots().Count == previousBooks.Count + 5 + (won ? 4 : 0) &&
                actor.GetMainGongFa()?.Id == method.Id && WorldTime.CurrentDate == world, "仅胜后授书，保留原主功法和世界日期");
            Click(tree.Root, card.GetGlobalRect().GetCenter());
            await Frames(tree, 2);
            Check(!view.GetChildren().OfType<StoryDialog>().Any() && !view.GetChildren().OfType<CombatPreparation>().Any() &&
                card.Card.UsageCount == 3 && ReferenceEquals(TrainMgr.Instance.GetByNpcId(actor.Id), train) &&
                train.ElapsedWeeks == beforeBandit + 4 &&
                view.GetNode<Label>("%Diagnostic").Text.Contains("已无"), "新手池抽空后不自动补回或扣周");
            await CheckLongStory(tree, view, train.CurrentDate);
            Check(ReferenceEquals(session.FinishTraining(), train) && session.Training == null &&
                session.ActiveNpcId == null && TrainMgr.Instance.GetByNpcId(actor.Id) == null &&
                ReferenceEquals(session.PlayerSect, sect) && sect.HasMember(actor.Id),
                "明确结束本轮才注销培养，保留本局组织和成员");
            GD.Print($"TUTORIAL_COMBAT_OK winner={run.Outcome.Winner} skip={skip} at={stopAt} speed={playbackSpeed} ticks={run.Snapshot.Tick}");
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"TUTORIAL_COMBAT_FAILED {error}");
            tree.Quit(1);
        }
    }

    private static async Task CheckHealing(SceneTree tree, ExplorationView view, BehaviorCardGroup group,
        Npc actor, Train train, bool pending)
    {
        var heal = group.GetNode<Control>("%Row").GetChildren().OfType<BehaviorCardView>()
            .Single(v => v.Card.DefineId == "Behavior_heal");
        // 地图治待腾位的一格伤，近景在两种伤势中选择已经落位的重伤。
        foreach (var injury in actor.GetAllCards().Where(c => c.IsWound).ToArray()) actor.RemoveCard(injury);
        var wound = actor.GainCard(pending ? "card_wound_stab" : "card_wound_severe");
        string name = wound.DisplayName;
        int weeks = pending ? 4 : 12;
        if (pending) NpcMgr.Instance.BackpackSystem.GetData(actor.Id).PendingWounds.Add(wound.Id, null);
        else
        {
            var occupied = actor.GetBackpackPlacements().Values.SelectMany(c => c).ToHashSet();
            var layout = actor.GetBackpackSnapshot();
            var shape = CardDefineMgr.Instance.Get(wound.DefineId).GetShape();
            var at = BackpackCoordinates.FindPlacements(layout.Cells, shape, occupied.Contains, layout.MainOrigin).First();
            Check(actor.PlaceBackpackCard(wound.Id, at.X, at.Y).Success, "近景夹具放下完整两格重伤");
        }
        void Refresh() => group.Bind(BehaviorMgr.Instance.GetCards(actor.Id), true, true);
        Refresh();
        Check(heal.GetNode<Label>("%Title").Text == "闭关疗伤" && heal.GetNode<Label>("%Duration").Text == $"{weeks} 周",
            "只有一种伤势时卡面显示实际疗程");
        var light = pending ? null : actor.GainCard("card_wound_stab");
        if (light != null)
        {
            NpcMgr.Instance.BackpackSystem.GetData(actor.Id).PendingWounds.Add(light.Id, null);
            Refresh();
            Check(heal.GetNode<Label>("%Duration").Text == "4 / 12 周", "同时预览两档疗程");
        }
        long before = train.ElapsedWeeks;
        long health = actor.GetHealth();
        int loss = actor.GetWeeklyWoundLoss();
        var world = WorldTime.CurrentDate;
        var method = actor.GetMainGongFa()!;
        Click(tree.Root, heal.GetGlobalRect().GetCenter());
        await Frames(tree, 2);
        if (light != null)
        {
            var dialog = view.GetChildren().OfType<StoryDialog>().Single();
            var buttons = dialog.GetNode<VBoxContainer>("%Choices").GetChildren().OfType<Button>().ToArray();
            Check(buttons[0].Text.Contains("4 周") && buttons[1].Text.Contains("12 周") &&
                train.ElapsedWeeks == before && actor.GetHealth() == health, "选疗程前不耗周");
            Click(tree.Root, buttons[1].GetGlobalRect().GetCenter());
            await Frames(tree, 2);
            Check(actor.GetAllCardIds().Contains(light.Id), "治疗重伤保留原一格伤");
        }
        Check(view.HasNode("Healing") && !actor.GetAllCardIds().Contains(wound.Id) &&
            train.ElapsedWeeks == before + weeks && actor.GetHealth() == health - (1 + loss) * weeks &&
            heal.Card.UsageCount == 1, "显示消散动画前已按所选疗程完整扣周");
        Click(tree.Root, heal.GetGlobalRect().GetCenter());
        var timeout = Godot.Time.GetTicksMsec() + 6000;
        while (view.HasNode("Healing") && Godot.Time.GetTicksMsec() < timeout) await Frames(tree, 1);
        await Frames(tree, 2);
        string Notice() => view.GetNode<Control>("Hud").GetChildren().OfType<CombatNotice>().Single().GetNode<Label>("Text/Story").Text;
        Check(!view.HasNode("Healing") && Notice() == $"{name}已被治疗，耗时 {weeks} 周" && actor.GetMainGongFa()?.Id == method.Id &&
            !actor.GetBackpackSnapshot().PendingWounds.ContainsKey(wound.Id), "原视角显示实际伤势名，保留构筑");
        if (light != null) actor.RemoveCard(light);
        Refresh();
        Click(tree.Root, heal.GetGlobalRect().GetCenter());
        await Frames(tree, 2);
        Check(!view.HasNode("Healing") && Notice().Contains("没有可治疗") && train.ElapsedWeeks == before + weeks &&
            heal.Card.UsageCount == 1 && WorldTime.CurrentDate == world, "重复输入或无伤点击不扣周");
    }

    // 长文与多选只在视图夹具中提供，不往正式新手池写入测试事件。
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
