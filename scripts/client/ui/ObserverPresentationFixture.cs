using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using Xianxia.Client.Battle;
using static Xianxia.Client.UI.ObserverWidgets;

namespace Xianxia.Client.UI;

/// <summary>明确标注的纯值视觉案例，不改正式模板、不执行战斗规则，供连续帧复核。</summary>
internal sealed class ObserverPresentationFixture
{
    private readonly BattleObserverView _view;
    private readonly ObserverBattleLayout _layout;
    private readonly BattlePresentationPlayer _player;
    private readonly string _directory;
    private string sessionId = "visual-fixture-" + Guid.NewGuid().ToString("N");
    private double playbackSpeed = 1;
    private long _sequence;
    private int _tick;
    private BattleSnapshot _snapshot = BattleSnapshot.Empty;

    public ObserverPresentationFixture(BattleObserverView view, ObserverBattleLayout layout, BattlePresentationPlayer player, string directory)
    {
        _view = view; _layout = layout; _player = player; _directory = directory;
        Directory.CreateDirectory(directory);
        layout.PresentationCaption = "表现验收 · 构造值案例（非正式战斗）";
    }

    public async Task Run()
    {
        try
        {
            if (OS.GetCmdlineUserArgs().Contains("--observer-state-only"))
            {
                foreach (double speed in BattleObserverSession.PlaybackSpeeds)
                {
                    playbackSpeed = speed;
                    await CheckDepartureOrder(false);
                    await CheckDepartureOrder(true);
                }
                Finish();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--observer-hex-only"))
            {
                await CheckHexScan();
                await CheckHexCards();
                Finish();
                return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--observer-team-stage-only"))
            {
                await CheckTeamStage();
                Finish();
                return;
            }
            _player.Reset();
            _snapshot = Initial();
            _player.Submit(new BattlePresentationFrame(BattlePresentationFrame.CurrentSchemaVersion, sessionId, 0, true, _snapshot, Array.Empty<StagePresentationEvent>(), 0, 0));
            await Capture("00-initial", 12);
            await ObserverDetailFixture.Check(_view, _layout, _player, _directory);
            if (OS.GetCmdlineUserArgs().Contains("--observer-card-tip-number-probe"))
                await ObserverDetailFixture.CheckNumberProbe(_view, _directory);
            if (OS.GetCmdlineUserArgs().Contains("--observer-card-tip-only"))
            {
                Finish();
                return;
            }

            var water = Card(101);
            Advance(WithCard(water with { AssignedElements = new[] { "Shui" } }),
                Fact(StagePresentationKind.ManaAssigned, 1, water, mana: new(new(0, 0), "Shui", Array.Empty<string>(), new[] { "Shui" })));
            await Capture("01-water-half", 30);

            var mixed = Card(102);
            Advance(WithCard(mixed with { AssignedElements = new[] { "Shui" } }),
                Fact(StagePresentationKind.ManaAssigned, 1, mixed, mana: new(new(2, 0), "Shui", Array.Empty<string>(), new[] { "Shui" })));
            await Capture("02-mixed-frozen", 30);

            water = Card(101);
            var enemy = Card(201);
            var wound = MakeCard(301, "bp_wound_small", "轻伤", new[] { new CellSnapshot(3, 4) }, Array.Empty<ElementAmount>(), wound: true);
            var normal = MakeCard(302, "card_mu_haste", "新生木法", new[] { new CellSnapshot(4, 3) }, new[] { new ElementAmount("Mu", 1) });
            var used = water with { AssignedElements = Array.Empty<string>(), UseCount = 1, ApplyCount = 1 };
            var rightUsed = enemy with { UseCount = 1, ApplyCount = 1 };
            var final = WithCard(used);
            final = WithCard(rightUsed, final);
            final = Change(final, 1, n => n with { Hp = 100, Cards = n.Cards.Append(wound).Append(normal).ToArray() });
            var leftSide = new ContestSidePresentation(1, Copy(water), 1001, "Ci", "Shui", 8);
            var rightSide = new ContestSidePresentation(2, Copy(enemy), 1002, "Zhan", "Jin", 12);
            Advance(final,
                Fact(StagePresentationKind.ManaAssigned, 1, water, action: 1001, mana: new(new(1, 0), "Shui", new[] { "Shui" }, new[] { "Shui", "Shui" })),
                Fact(StagePresentationKind.CardUsed, 1, used, action: 1001, used: new(new[] { "Shui", "Shui" }, Array.Empty<string>())),
                Fact(StagePresentationKind.CardUsed, 2, rightUsed, action: 1002, used: new([], [])),
                Fact(StagePresentationKind.PendingChanged, 1, water, action: 1001, pending: new(true, "Use", "Ci", "Shui", 8)),
                Fact(StagePresentationKind.PendingChanged, 2, enemy, action: 1002, pending: new(true, "Use", "Zhan", "Jin", 12)),
                Fact(StagePresentationKind.PendingChanged, 1, water, action: 1001, pending: new(false, "Taken", "Ci", "Shui", 8)),
                Fact(StagePresentationKind.PendingChanged, 2, enemy, action: 1002, pending: new(false, "Taken", "Zhan", "Jin", 12)),
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2001, contest: new(leftSide, rightSide, 2, 4)),
                Fact(StagePresentationKind.StateChanged, 1, null, action: 1001, effectId: 3001) with
                    { Changes = [new StageCardChange<int?>(1, water.Id, "ApplyCount", 0, 1)] },
                Fact(StagePresentationKind.StateChanged, 2, null, action: 1002, effectId: 3002) with
                    { Changes = [new StageCardChange<int?>(2, enemy.Id, "ApplyCount", 0, 1)] },
                Fact(StagePresentationKind.CardApplied, 1, water, action: 1001, contestId: 2001, effectId: 3001, applied: new("Apply", false)),
                Fact(StagePresentationKind.CardApplied, 2, enemy, action: 1002, contestId: 2001, effectId: 3002, applied: new("Apply", false)),
                Fact(StagePresentationKind.DamageResolved, 1, enemy, action: 1002, contestId: 2001, damage: new(2, Copy(enemy), 1, 80, 55, 25, 0, "Physical", "Jin")),
                Value(1, "Hp", 55, 100),
                Fact(StagePresentationKind.CardAddedToBackpack, 1, wound, contestId: 2001, added: new(Array.Empty<PresentationManaCell>())),
                Fact(StagePresentationKind.CardAddedToBackpack, 1, normal, added: new(Array.Empty<PresentationManaCell>())));
            await Capture("03-full-chain", 420);

            leftSide = leftSide with { Value = 10 };
            rightSide = rightSide with { Value = 10 };
            Advance(_snapshot,
                Fact(StagePresentationKind.PendingChanged, 1, water, pending: new(true, "Use", "Ci", "Shui", 10)),
                Fact(StagePresentationKind.PendingChanged, 2, enemy, pending: new(true, "Use", "Zhan", "Jin", 10)),
                Fact(StagePresentationKind.PendingChanged, 1, water, pending: new(false, "Taken", "Ci", "Shui", 10)),
                Fact(StagePresentationKind.PendingChanged, 2, enemy, pending: new(false, "Taken", "Zhan", "Jin", 10)),
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2002, contest: new(leftSide, rightSide, null, 0)),
                Fact(StagePresentationKind.CardApplied, 1, water, contestId: 2002, effectId: 3003, applied: new("Apply", false)),
                Fact(StagePresentationKind.CardApplied, 2, enemy, contestId: 2002, effectId: 3004, applied: new("Apply", false)));
            await Capture("04-draw", 180);

            Advance(Change(_snapshot, 1, n => n with { Hp = 93, HpMax = 120, MpMax = 40, SpMax = 20, Shield = 0 }),
                Value(1, "HpMax", 100, 120), Value(1, "MpMax", 30, 40), Value(1, "SpMax", 12, 20),
                Fact(StagePresentationKind.CardApplied, 1, mixed, effectId: 3005, applied: new("KeywordHook", true)),
                Fact(StagePresentationKind.DamageResolved, 1, null, damage: new(null, null, 1, 100, 100, 0, 18, "Physical", "None")) with
                    { Changes = [new StageValueChange(1, "Shield", 18, 0)] },
                Fact(StagePresentationKind.DamageResolved, 1, null, damage: new(null, null, 1, 100, 93, 7, 0, "Physical", "None")));
            await Capture("05-passive-shield-limits", 180);

            var removed = Change(_snapshot, 1, n => n with { Cards = n.Cards.Where(c => c.Id != 302).ToArray(), HpMax = null, StatReadError = "视觉测试：明确不可用上限" });
            Advance(removed, Value(1, "HpMax", 120, null), Fact(StagePresentationKind.CardRemovedFromBackpack, 1, normal));
            await Capture("06-removal-unavailable", 12);
            // 同一人物多条提示同时存在，检验固定文字槽位而非排队等淡出。
            Advance(Change(_snapshot, 1, n => n with { Hp = 68, HpMax = 120, StatReadError = null }),
                Value(1, "HpMax", null, 120), Value(1, "Hp", 93, 100),
                Fact(StagePresentationKind.CardApplied, 1, water, effectId: 3006, applied: new("Apply", false)),
                Fact(StagePresentationKind.CardApplied, 1, mixed, effectId: 3007, applied: new("KeywordHook", true)),
                Fact(StagePresentationKind.DamageResolved, 1, null, damage: new(null, null, 1, 100, 80, 20, 0, "Physical", "None")),
                Fact(StagePresentationKind.DamageResolved, 1, null, damage: new(null, null, 1, 80, 68, 12, 0, "Physical", "None")));
            await Capture("07-parallel-popups", 90);

            var sourceNpc = _snapshot.Participants[1];
            var beforeShot = Change(_snapshot, 2, n => n with { Shield = 8 });
            Advance(Change(beforeShot, 1, n => n with { Hp = 51 }),
                Value(2, "Shield", 0, 8),
                Fact(StagePresentationKind.DamageResolved, 1, enemy, action: 1003,
                    damage: new(sourceNpc.Id, Copy(enemy), 1, 68, 51, 17, 0, "Zhan", "Jin")));
            await Capture("08-direct-strike", 144);

            Advance(Change(_snapshot, 2, n => n with { Shield = 0 }),
                Fact(StagePresentationKind.DamageResolved, 2, water, action: 1004,
                    damage: new(1, Copy(water), 2, sourceNpc.Hp, sourceNpc.Hp, 0, 8, "SheJi", "Shui")) with
                    { Changes = [new StageValueChange(2, "Shield", 8, 0)] });
            await Capture("09-shielded-shot", 144);

            var fire = enemy with { DefineId = "card_huo_burst", Name = "爆燃" };
            Advance(_snapshot,
                Fact(StagePresentationKind.CardApplied, 1, water, effectId: 3010, applied: new("Apply", false)),
                Fact(StagePresentationKind.CardApplied, 2, fire, effectId: 3011, applied: new("Apply", false)));
            await Capture("10-active-casts", 90);

            var chained = Change(Change(_snapshot, 2, n => n with { Hp = 14, HpMax = 20 }), 1, n => n with { Hp = 44 });
            Advance(chained,
                Value(2, "HpMax", 0, 20), Value(2, "Hp", 0, 20),
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2003,
                    contest: new(leftSide, rightSide with { Value = 13 }, 2, 3)),
                Fact(StagePresentationKind.DamageResolved, 1, enemy, contestId: 2003,
                    damage: new(2, Copy(enemy), 1, 51, 44, 7, 0, "Zhan", "Jin")),
                Fact(StagePresentationKind.DamageResolved, 2, water, action: 1005,
                    damage: new(1, Copy(water), 2, 20, 14, 6, 0, "Ci", "Shui")));
            await Capture("11-continuous-exchange", 300);

            // 两次换边交锋分别检查左右角色的重击和成功闪身。
            Advance(_snapshot,
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2004,
                    contest: new(leftSide with { ContestType = "Da", Value = 7 },
                        rightSide with { ContestType = "Dodge", Value = 10 }, 2, 3)),
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2005,
                    contest: new(leftSide with { ContestType = "Dodge", Value = 9 },
                        rightSide with { ContestType = "Da", Value = 5 }, 1, 4)));
            await Capture("12-evade-heavy", 300);

            // 先贴身重击，下一击被闪开，再沿退开的落点反刺。
            Advance(Change(Change(_snapshot, 2, n => n with { Hp = 9 }), 1, n => n with { Hp = 38 }),
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2006,
                    contest: new(leftSide with { ContestType = "Da", Value = 12 }, rightSide with { Value = 7 }, 1, 5)),
                Fact(StagePresentationKind.DamageResolved, 2, water, contestId: 2006,
                    damage: new(1, Copy(water), 2, 14, 9, 5, 0, "Da", "Shui")),
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2007,
                    contest: new(leftSide with { ContestType = "Zhan", Value = 7 },
                        rightSide with { ContestType = "Dodge", Value = 10 }, 2, 3)),
                Fact(StagePresentationKind.DamageResolved, 1, enemy, action: 1006,
                    damage: new(2, Copy(enemy), 1, 44, 38, 6, 0, "Ci", "Jin")));
            await Capture("13-pursuit-counter", 340);

            // 气血仍大于零，核心已确认 SP 超限败退。验证终招后败者保持离场。
            var terminal = Change(_snapshot, 1, n => n with { Hp = 34, Sp = n.SpMax!.Value + 1, Status = "Defeated" });
            var result = new BattleResultSnapshot("AllDefeated", terminal.Participants[1].Team, _tick + 1,
                terminal.Participants.Select(n => new CombatantResultSnapshot(n.Id, n.Team, n.Status)).ToArray());
            Advance(terminal with { IsFinished = true, Result = result, CurrentTargetId = null },
                Fact(StagePresentationKind.ContestResolved, 1, water, contestId: 2008, contest: new(leftSide, rightSide, 2, 2)),
                Fact(StagePresentationKind.DamageResolved, 1, enemy, contestId: 2008,
                    damage: new(2, Copy(enemy), 1, 38, 34, 4, 0, "Zhan", "Jin")),
                Value(1, "Sp", _snapshot.Participants[0].Sp, terminal.Participants[0].Sp), Defeat(1));
            await Capture("14-defeat", 190);
            int defeated = _layout.Stage.IndexOf(1);
            Check(defeated >= 0 && _layout.Stage.PoseAt(defeated) == "Departed" && _layout.Stage.AlphaAt(defeated) <= .01f,
                "终招收尾后败者保持离场");

            await CheckInstantUse();
            await CheckTeamStage();
            Finish();
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(_directory, "fixture-failure.txt"), exception.ToString());
            _view.ShowFailure(exception);
            _view.GetTree().Quit(1);
        }
    }

    private void Finish()
    {
        File.WriteAllText(Path.Combine(_directory, "fixture-result.json"), JsonSerializer.Serialize(new
        {
            purpose = "Constructed value-only presentation fixture",
            finalTick = _snapshot.Tick, idle = _player.IsIdle, diagnostic = _player.Diagnostic,
            viewport = new { width = _view.GetViewportRect().Size.X, height = _view.GetViewportRect().Size.Y }
        }, BattleJson.Options));
        GD.Print("OBSERVER_PRESENTATION_FIXTURE_OK " + _directory);
        _view.StopForVerification();
        _view.GetTree().Quit();
    }

    // 右侧从逐列切换到偏心扩圈。七格功法覆盖第一圈，最外圈只剩上下两段。
    private async Task CheckHexScan()
    {
        _player.Reset();
        var initial = Initial();
        var left = initial.Participants[0];
        var right = initial.Participants[1];
        var column = right.Backpack with
        {
            MainCardId = 204, BatchIndex = 2, ScanProgress = 5, SlowTicks = 3,
            ScanBatches = right.Backpack.ValidCells.GroupBy(c => c.X).Select(g =>
                new BackpackScanBatch(BackpackScanMode.LeftToRight, g.Key, g.Select(c => new BackpackCell(c.X, c.Y)).ToArray())).ToArray()
        };
        var center = new BackpackCell(2, 2);
        var layout = new NpcBackpackData { Width = 6, Height = 5 };
        for (int y = 0; y < layout.Height; y++)
        for (int x = 0; x < layout.Width; x++)
            layout.Cells[(x, y)] = new(x, y) { IsMainCard = BackpackCoordinates.Distance(center, new(x, y)) <= 1 };
        layout.Center = center;
        var method = new CultivationDefine { ScanMode = BackpackScanMode.Outward };
        var circle = new BackpackSnapshot(layout.Width, layout.Height, layout.Cells.Count, 304, 0, 1, 5, 0, 0,
            layout.ValidCells.Select(c => new CellSnapshot(c.X, c.Y)).ToArray(), [new(5, 1, "Shui"), new(5, 3, "Huo")])
        {
            ScanBatches = StageBackpack.BuildScanBatches(layout, method, 1, out _),
            ScanCenter = new(center.X, center.Y)
        };
        var methodCard = MakeCard(304, "Ling_GuiYuan", "七格功法",
            layout.MainCardCells.Select(c => new CellSnapshot(c.X, c.Y)).ToArray(), []) with { IsMain = true };
        var columnCard = MakeCard(204, "Ling_YuQi", "御气诀", [new(2, 2)], []) with { IsMain = true };
        _snapshot = initial with { Participants = [
            left with { Backpack = left.Backpack with { ScanProgress = 4, BatchIndex = 1, HasteTicks = 5 } },
            right with { Backpack = column, Cards = [..right.Cards, columnCard] },
            right with { Id = 3, Name = "扩圈演示", Backpack = circle, Cards = [methodCard] }
        ] };
        _player.Submit(new(BattlePresentationFrame.CurrentSchemaVersion, sessionId, 0, true, _snapshot, [], 0, 0));
        await Capture("hex-column", 1);
        var pack = _layout.Packs[1];
        var label = pack.GetParent().GetNode<Label>("Scan");
        Check(pack.NpcId == 2 && label.Text.Contains("第3列"), "按逻辑列绑定当前目标");
        float leftPhase = _layout.Packs[0].ScanLineFraction;
        Advance(_snapshot with { CurrentTargetId = 3 }, Value(1, "Target", 2, 3));
        await Capture("hex-body", 1);
        Check(pack.NpcId == 3 && label.Text.Contains("功法本体") && pack.Grid.Hit(pack.CellCenter(5, 4)) == new BackpackCell(5, 4) &&
            Mathf.IsEqualApprox(pack.ScanLineFraction, .5f / circle.BatchCount), "切目标同步重置扫光与命中区域");
        foreach (var (name, round, index) in new[] { ("hex-ring2", 1, 1), ("hex-split", 1, circle.BatchCount - 1), ("hex-charge", 2, 1) })
        {
            var scan = circle with { BatchIndex = index, Round = round, StunTicks = round == 2 ? 3 : 0 };
            Advance(Change(_snapshot, 3, n => n with { Backpack = scan }));
            await Capture(name, 1);
            Check(label.Text.Contains($"第{round}轮") && label.Text.Contains($"第{scan.ScanBatches[index].Number}圈") &&
                Mathf.IsEqualApprox(pack.ScanLineFraction, (index + .5f) / circle.BatchCount) && _layout.Packs[0].ScanLineFraction == leftPhase,
                "跳空圈和充能只更新本方真实批次");
        }
    }

    // 取表里的 L3，邻牌跟随缺角一起旋转。三格卡只需两份水，收到一份时亮面必须占一半。
    private async Task CheckHexCards()
    {
        var pack = _layout.Packs[0];
        var body = ShapeDefineMgr.Instance.Get("L3").Cells;
        var hollow = MakeCard(108, "card_fabao_jian", "环", [new(0, 1), new(2, 1)], [new("Shui", 1)]) with
            { Center = new(1, 1), Shape = [new(-1, 0), new(1, 0)] };
        var projected = BattlePresentationState.Copy(Copy(hollow), 0);
        Check(projected.Center == new CellSnapshot(1, 1) && !projected.Cells.Contains(projected.Center) &&
            pack.Grid.Hit(pack.CellCenter(projected.Center.X, projected.Center.Y)) == new BackpackCell(1, 1),
            "空心动画落点沿用事件中心，实际点亮区域不含中心");
        var main = Card(104);
        var source = new CellSnapshot(0, 1);
        foreach (var angle in Enum.GetValues<BackpackRotation>())
        {
            var shape = BackpackCoordinates.Rotate(body, body, angle);
            var occupied = BackpackCoordinates.GetCells(new(2, 2), shape);
            var notch = BackpackCoordinates.GetCells(new(2, 2),
                BackpackCoordinates.Rotate(body, [new(1, -1)], angle)).Single();
            var sword = MakeCard(105, "card_fabao_jian", "折锋", occupied.Select(c => new CellSnapshot(c.X, c.Y)).ToArray(),
                [new("Shui", 2)]) with { Center = new(1, 1), Rotation = (int)angle, Shape = shape, AssignedElements = ["Shui"] };
            var neighbor = MakeCard(106, "card_huo_shot", "邻牌", [new(notch.X, notch.Y)], [new("Huo", 1)]);
            // 每个角度都是独立的初始摆位，战中不会凭终态替换卡牌。
            _player.Reset();
            sessionId = $"hex-{angle}";
            _tick = 0;
            _sequence = 0;
            _snapshot = Change(_snapshot, 1, n => n with
            {
                Cards = [sword, neighbor, main],
                Backpack = n.Backpack with { Mana = [new(source.X, source.Y, "Shui")], BatchIndex = 4, ScanProgress = 5 }
            }) with { Tick = 0 };
            _player.Submit(new(BattlePresentationFrame.CurrentSchemaVersion, sessionId, 0, true, _snapshot, [], 0, 0));
            await Capture($"hex-turn-{60 * (int)angle:D3}", 1);
            var boxes = pack.CardCells(sword.Cells);
            var bounds = pack.CardBounds(sword.Cells);
            float cut = ObserverCardPainter.AreaCut(boxes, bounds, .5f);
            float lit = boxes.Sum(box => Area(ObserverCardSurface.Slice(box, bounds.Position.X, cut)));
            float whole = boxes.Sum(box => Area(BackpackHexGrid.Corners(box)));
            Check(Math.Abs(lit / whole - .5f) < .0001f && ObserverCardSurface.Outline(sword.Cells, boxes, pack.Grid.MainRow).Count() == 14,
                "三格两费按有效面积点亮且只描外沿");
            var pivot = Copy(sword).Center!;
            var anchor = pack.CellCenter(pivot.X, pivot.Y);
            Check(occupied.Contains(pack.Grid.Hit(anchor)) && !occupied.Contains(notch) && pack.Grid.Hit(pack.Grid.Center(notch)) == notch,
                "缺角归邻牌，灵元落点在真实本体");
        }

        var start = pack.CellCenter(source.X, source.Y);
        var aura = pack.GetNode<ObserverManaAuraLayer>("ManaAuras").GetChildren().OfType<ColorRect>().Single(c => c.Visible);
        Check((aura.Position + aura.Size / 2).IsEqualApprox(start), "错行格心与雾光对齐");
        var full = Card(105) with { AssignedElements = ["Shui", "Shui"] };
        Advance(Change(WithCard(full), 1, n => n with { Backpack = n.Backpack with { ManaDust = [source] } }),
            Fact(StagePresentationKind.ManaAssigned, 1, full, mana: new(new(source.X, source.Y), "Shui", ["Shui"], full.AssignedElements, LeavesDust: true)));
        await Capture("hex-mana", 30, teamStage: true);
        Advance(Change(_snapshot, 1, n => n with { Backpack = n.Backpack with { ManaDust = [] } }),
            Fact(StagePresentationKind.ManaRemoved, 1, null) with { ManaRemoved = new(new(source.X, source.Y), "Dust") });
        await Capture("hex-dust", 40, teamStage: true, verifyFrame: () =>
        {
            var dust = pack.GetChildren().OfType<TextureRect>().SingleOrDefault(c => c.Visible);
            Check(_player.IsIdle ? dust == null : dust != null && (dust.Position + dust.Size / 2).IsEqualApprox(start),
                "清尘残影从同一格心消散并释放");
        });

        // 末态无此牌，仍要以入包当时的朝向和位置完成短动画。
        var insert = MakeCard(107, "card_fabao_jian", "飞剑", [new(1, 0), new(2, 0)], [new("Jin", 2)]) with
            { Center = new(2, 0), Rotation = 3, Shape = [new(0, 0), new(-1, 0)] };
        var landed = new List<bool>();
        void CheckLanding(PresentationCue cue)
        {
            if (cue.Event.Card?.Id != insert.Id) return;
            var shown = _player.DisplaySnapshot.Participants[0].Cards.SingleOrDefault(c => c.Id == insert.Id);
            landed.Add(shown != null);
            if (shown != null) Check(shown.Rotation == 3 && shown.Cells.SequenceEqual(insert.Cells), "按入场时的朝向和占格落地");
        }
        _player.CueApplied += CheckLanding;
        Advance(_snapshot, Fact(StagePresentationKind.CardAddedToBackpack, 1, insert, added: new([])),
            Fact(StagePresentationKind.CardRemovedFromBackpack, 1, insert));
        await Capture("hex-insert", 45, teamStage: true, verifyFrame: () =>
        {
            var flight = _player.ActiveCues.SingleOrDefault(c => c.Event.CardAdded != null);
            if (flight?.AddedCard is { } flying)
                Check(flying.Rotation == 3 && flying.Cells.SequenceEqual(insert.Cells) &&
                    !_player.DisplaySnapshot.Participants[0].Cards.Any(c => c.Id == insert.Id), "飞行时未在盘面提前落地");
        });
        _player.CueApplied -= CheckLanding;
        Check(landed.SequenceEqual([true, false]), "同一步先落地再移除，终态没有遗留");

        static float Area(Vector2[] polygon)
        {
            float sum = 0;
            for (int i = 0; i < polygon.Length; i++)
                sum += polygon[i].Cross(polygon[(i + 1) % polygon.Length]);
            return Math.Abs(sum) / 2;
        }
    }

    private async Task CheckInstantUse()
    {
        _player.Reset();
        sessionId += "-instant";
        _tick = 0;
        _sequence = 0;
        _snapshot = Initial();
        var waiting = Card(101) with { Keywords = ["Response", "FaShu"], AssignedElements = ["Shui"], Name = "瞬发样例" };
        _snapshot = WithCard(waiting);
        _player.Submit(new(BattlePresentationFrame.CurrentSchemaVersion, sessionId, 0, true, _snapshot, [], 0, 0));
        var charged = waiting with { AssignedElements = ["Shui", "Shui"], Phase = "Fulling" };
        var spent = waiting with { AssignedElements = [], UseCount = 1, ApplyCount = 1 };
        Advance(WithCard(spent),
            Fact(StagePresentationKind.ManaAssigned, 1, charged, mana: new(new(0, 0), "Shui", ["Shui"], ["Shui", "Shui"])),
            Fact(StagePresentationKind.CardUsed, 1, spent, action: 990, used: new(["Shui", "Shui"], [])),
            Fact(StagePresentationKind.StateChanged, 1, null, action: 990, effectId: 2990) with
                { Changes = [new StageCardChange<int?>(1, spent.Id, "ApplyCount", 0, 1)] },
            Fact(StagePresentationKind.CardApplied, 1, spent, action: 990, effectId: 2990, applied: new("Apply", false)));
        await Capture("instant-cast", 90);
        var shown = _player.DisplaySnapshot.Participants[0].Cards.Single(c => c.Id == spent.Id);
        Check(shown.UseCount == 1 && shown.ApplyCount == 1 && shown.AssignedElements.Count == 0,
            "瞬发结算一次，回放终态不残留灵元");
    }

    private StagePresentationEvent Value(int npc, string field, int? before, int? after) =>
        Fact(StagePresentationKind.StateChanged, npc, null) with { Changes = [new StageValueChange(npc, field, before, after)] };

    private StagePresentationEvent Defeat(int npc) => Fact(StagePresentationKind.StateChanged, npc, null) with
        { Changes = [new StageStatusChange(npc, CombatantStatus.Active, CombatantStatus.Defeated)] };

    // 单步已拿到败退终态。验证演员、实际血量和右侧面板都按画面时点交接。
    private async Task CheckDepartureOrder(bool team)
    {
        _player.Reset();
        sessionId = Guid.NewGuid().ToString("N");
        _tick = 0;
        _sequence = 0;
        var initial = Initial();
        var self = initial.Participants[0] with { Name = "修士", Hp = 10, HpMax = 10, Shield = 0 };
        var wolf = initial.Participants[1] with { Name = "灰狼", Hp = 12, HpMax = 12, NpcType = "Monster", Sp = 9 };
        var fang = wolf.Cards[0] with { DefineId = "card_form_yao", Name = "咬" };
        var slash = wolf.Cards[1] with { DefineId = "card_form_zhan", Name = "斩" };
        wolf = wolf with { Cards = [fang, slash] };
        var ally = self with { Id = 3, Name = "队友", Cards = [self.Cards[0] with { Id = 301 }] };
        var other = wolf with { Id = 4, Cards = [fang with { Id = 401 }] };
        _snapshot = initial with { Participants = team ? [self, wolf, ally, other] : [self, wolf] };
        _player.Submit(new(BattlePresentationFrame.CurrentSchemaVersion, sessionId, 0, true, _snapshot, [], 0, 0));
        var wound = MakeCard(501, "card_wound_mana_exhaustion", "灵力耗尽", [new(3, 4)], [], wound: true);
        var final = Change(_snapshot, 2, n => n with { Status = "Defeated", Cards = [.. n.Cards, wound], Sp = 10 });
        var entry = new StageValueChange(2, "Sp", 9, 10);
        var blade = self.Cards[0];
        if (team)
        {
            StagePresentationEvent Pair(NpcSnapshot a, NpcSnapshot b, long id) =>
                Fact(StagePresentationKind.ContestResolved, a.Id, a.Cards[0], contestId: id, contest: new(
                    new(a.Id, Copy(a.Cards[0]), null, "Ci", "Shui", 4),
                    new(b.Id, Copy(b.Cards[0]), null, "Zhan", "Jin", 4), null, 0));
            final = Change(Change(final, 2, n => n with { Hp = 9 }), 3, n => n with { Status = "Defeated" });
            Advance(final with { CurrentTargetId = 4 },
                Fact(StagePresentationKind.DamageResolved, 2, blade, action: 11,
                    damage: new(1, Copy(blade), 2, 12, 9, 3, 0, "Ci", "Shui")),
                Fact(StagePresentationKind.PendingChanged, 2, fang, pending: new(true, "Entered", "Zhan", "Jin", 4)),
                Fact(StagePresentationKind.PendingChanged, 1, blade, pending: new(true, "Entered", "Ci", "Shui", 4)),
                Fact(StagePresentationKind.PendingChanged, 2, fang, pending: new(false, "Taken", "Zhan", "Jin", 4)),
                Fact(StagePresentationKind.PendingChanged, 1, blade, pending: new(false, "Taken", "Ci", "Shui", 4)),
                Pair(self, wolf, 21), Pair(ally, other, 22),
                Fact(StagePresentationKind.CardAddedToBackpack, 2, wound, added: new([])) with { Changes = [entry] },
                Defeat(2), Defeat(3), Value(1, "Target", 2, 4));
        }
        else
        {
            final = Change(final, 1, n => n with { Hp = 3 });
            var result = new BattleResultSnapshot("AllDefeated", self.Team, 1,
                final.Participants.Select(n => new CombatantResultSnapshot(n.Id, n.Team, n.Status)).ToArray());
            Advance(final with { CurrentTargetId = null, Result = result, IsFinished = true },
                Fact(StagePresentationKind.DamageResolved, 1, slash, action: 11,
                    damage: new(2, Copy(slash), 1, 10, 7, 3, 0, "Zhan", "Jin")),
                Fact(StagePresentationKind.DamageResolved, 1, fang, action: 12,
                    damage: new(2, Copy(fang), 1, 7, 3, 4, 0, "Ci", "Tu")),
                Fact(StagePresentationKind.CardAddedToBackpack, 2, wound, added: new([])) with { Changes = [entry] },
                Defeat(2), Value(1, "Target", 2, null));
        }

        var seen = new HashSet<long>();
        var departures = new HashSet<int>();
        var hp = new HashSet<int>();
        bool overlap = false, flying = false;
        string label = $"state-{(team ? "team" : "wolf")}-{playbackSpeed:g}x";
        await Capture(label, 720, teamStage: true, verifyFrame: () =>
        {
            var display = _player.DisplaySnapshot;
            var target = display.Participants.Single(n => n.Id == 2);
            int index = _layout.Stage.IndexOf(2);
            hp.Add(display.Participants[0].Hp);
            var active = _player.ActiveCues;
            overlap |= active.Count(c => c.Exchange != null) > 1;
            foreach (var cue in active)
            {
                if (cue.Exchange?.Involves(2) == true || cue.Event.Pending != null)
                {
                    Check(_layout.Stage.AlphaAt(index) > .5f && _layout.Packs[1].NpcId == 2 &&
                        target.Status == "Active" && display.Result == null, "交手和待发期间灰狼仍可见，目标未切换");
                    if (cue.Exchange != null) seen.Add(cue.Event.Sequence);
                }
                if (cue.Event.CardAdded != null)
                {
                    Check(seen.Count == 2 && target.Sp == 9 && !target.Cards.Any(c => c.Id == wound.Id),
                        "出手结束后再飞入，飞行期间不提前占用 SP");
                    flying = true;
                }
                if (cue.DepartureId is int id)
                {
                    departures.Add(id);
                    if (id == 2) Check(flying && target.Sp == 10 && target.Cards.Any(c => c.Id == wound.Id) &&
                        _layout.Packs[1].NpcId == 2, "先看到伤口和超限，再退场");
                }
            }
        });
        Check(_player.Diagnostic == null && seen.Count == 2 && departures.SetEquals(team ? [2, 3] : [2]) &&
            _layout.Packs[1].NpcId == (team ? 4 : null) && _layout.Stage.AlphaAt(_layout.Stage.IndexOf(2)) <= .01f &&
            (team ? overlap && _layout.Stage.AlphaAt(_layout.Stage.IndexOf(3)) <= .01f : hp.SetEquals([10, 7, 3])),
            "同名实例、独立交手、逐击扣血、败退和目标交接顺序");
        GD.Print($"STATE_WINDOW_OK {label} exchanges={seen.Count} departures={departures.Count}");
    }

    private async Task CheckTeamStage()
    {
        _player.Reset();
        sessionId += "-teams";
        _tick = 0;
        _sequence = 0;
        var initial = Initial();
        var player = initial.Participants[0];
        var greyWolf = initial.Participants[1];
        var allyCard = MakeCard(301, "card_huo_burst", "队友火法", [new(2, 2)], []);
        var redCard = MakeCard(401, "card_huo_shot", "赤狼远射", [new(2, 2)], []);
        _snapshot = initial with
        {
            Participants = [
                player, greyWolf with { Name = "灰狼", NpcType = "Monster" },
                player with { Id = 3, Name = "队友", Cards = [allyCard] },
                greyWolf with { Id = 4, Name = "赤狼", NpcType = "Monster", Cards = [redCard] }
            ]
        };
        _player.Submit(new(BattlePresentationFrame.CurrentSchemaVersion, sessionId, 0, true, _snapshot, [], 0, 0));
        await Capture("15-team-initial", 16, teamStage: true);
        Check(_layout.Stage.GroundFeet?.Count == 4 &&
            _layout.Stage.GroundFeet.Values.Distinct().Count() == 4, "四人各有初始脚点");
        CheckSettledSpacing();
        var arena = _layout.Canvas.GetNode<ObserverArena>("Arena");
        var groundDepth = arena.GroundDepthInArena();
        foreach (var npc in _snapshot.Participants)
        {
            var screenFoot = _layout.Stage.GetGlobalTransform() * _layout.Stage.FootAt(_layout.Stage.IndexOf(npc.Id));
            float floorY = (arena.GetGlobalTransform().AffineInverse() * screenFoot).Y;
            Check(floorY >= groundDepth.X && floorY <= groundDepth.Y, "开场脚点位于背景石台地面");
        }

        var blade = Card(101);
        var greyCard = Card(201);
        StagePresentationEvent Contest(int lhs, CardSnapshot lhsCard, string lhsType, int rhs, CardSnapshot rhsCard,
            string rhsType, long contestId, int? winner, int gap) => Fact(StagePresentationKind.ContestResolved,
                lhs, lhsCard, contestId: contestId, contest: new(new(lhs, Copy(lhsCard), contestId + 1, lhsType, "Shui", 8),
                    new(rhs, Copy(rhsCard), contestId + 2, rhsType, "Huo", 8 - gap), winner, gap));
        StagePresentationEvent Strike(int source, CardSnapshot card, int target, string type, long id) =>
            Fact(StagePresentationKind.DamageResolved, target, card, action: id,
                damage: new DamagePresentation(source, Copy(card), target, 20, 15, 5, 0, type, "Huo"));
        StagePresentationEvent Taken(int source, CardSnapshot card, string type, long id) =>
            Fact(StagePresentationKind.PendingChanged, source, card, action: id,
                pending: new(false, "Taken", type, "Huo", 9));
        string ShotTrace(int source, CardSnapshot card, int target) =>
            $"Tick={_tick + 1} Npc={source} Round=1 Row=1   射击: {card.Name}|SheJi|Huo|9 → [{_snapshot.Participants.Single(n => n.Id == target).Name}]";

        Advance(_snapshot, Contest(1, blade, "Ci", 4, redCard, "Zhan", 2101, 1, 3),
            Contest(3, allyCard, "Da", 2, greyCard, "Parry", 2111, 3, 2),
            Fact(StagePresentationKind.CardApplied, 3, allyCard, contestId: 2111, effectId: 3101, applied: new("Apply", false)),
            Fact(StagePresentationKind.DamageResolved, 2, allyCard, contestId: 2111,
                damage: new(3, Copy(allyCard), 2, 20, 17, 3, 0, "Da", "Huo")));
        await VerifyTeamCase("16-melee-parallel", 4, [(1, true, 4, true), (3, true, 2, true)], requireOverlap: true);

        Advance(_snapshot, Contest(1, blade, "Da", 2, greyCard, "Dodge", 2121, 1, 6));
        await VerifyTeamCase("17-melee-defense", 2, [(1, true, 2, true)]);

        Advance(_snapshot, Contest(1, blade, "Ci", 2, greyCard, "Zhan", 2125, null, 0));
        await VerifyTeamCase("17b-draw-cards", 2, [(1, true, 2, true)]);

        // 拉开后再接箭，覆盖靠场边且要把两人同时框进镜头的情况。
        var footwork = _player.Footwork!;
        var leftStart = footwork.Feet[1];
        var rightStart = footwork.Feet[4];
        var nearLeftEdge = leftStart with { X = 6 };
        var nearRightEdge = rightStart with { X = 94 };
        footwork.Commit(new(new(1, leftStart, leftStart, nearLeftEdge, true),
            new(4, rightStart, rightStart, nearRightEdge, true), (leftStart + rightStart) / 2,
            false, nearLeftEdge, nearRightEdge));
        Advance(_snapshot, Contest(4, redCard, "SheJi", 1, blade, "Block", 2131, 4, 3),
            Fact(StagePresentationKind.DamageResolved, 1, redCard, contestId: 2131,
                damage: new(4, Copy(redCard), 1, 20, 17, 3, 0, "SheJi", "Huo")));
        await VerifyTeamCase("18-ranged-defense", 4, [(4, false, 1, true)]);

        Advance(_snapshot, Taken(3, allyCard, "Zhan", 2141), Strike(3, allyCard, 4, "Zhan", 2141));
        await VerifyTeamCase("19-melee-direct", null, [(3, true, 4, false)]);

        Advance(_snapshot, Taken(1, blade, "Ci", 2142), Strike(1, blade, 4, "Ci", 2142));
        await VerifyTeamCase("19b-player-melee-direct", 4, [(1, true, 4, false)]);

        Advance(_snapshot, [ShotTrace(1, blade, 4), ShotTrace(4, redCard, 1)],
            Strike(1, blade, 4, "SheJi", 2151), Strike(4, redCard, 1, "SheJi", 2161));
        await VerifyTeamCase("20-ranged-direct", 4, [(1, false, 4, false), (4, false, 1, false)]);

        Advance(Change(_snapshot, 2, npc => npc with { Status = "Defeated" }) with { CurrentTargetId = 4 },
            Defeat(2), Value(1, "Target", 2, 4));
        await Capture("21-new-target", 60, teamStage: true);
        Check(_layout.Packs[0].NpcId == 1 && _layout.Packs[1].NpcId == 4, "右背包只跟随实际切换");
        Advance(Change(_snapshot, 1, npc => npc with { Status = "Defeated" }) with { CurrentTargetId = null }, Defeat(1));
        await Capture("22-no-target", 60, teamStage: true);
        Check(_layout.Packs[0].NpcId == 1 && _layout.Packs[1].NpcId == null, "玩家败退后右背包清空");
    }

    private async Task VerifyTeamCase(string name, int? actualOpponent,
        (int First, bool FirstMoves, int Second, bool SecondMoves)[] expected, bool requireOverlap = false)
    {
        var seen = new HashSet<(int, int)>();
        bool overlap = false;
        bool focus = false;
        bool zoomedNear = false;
        var arena = _layout.Canvas.GetNode<ObserverArena>("Arena");
        var shade = _layout.Canvas.GetNode<ColorRect>("Shade");
        float normalShade = shade.Color.A;
        int maximumFrames = expected.Length * 190;
        await Capture(name, maximumFrames, teamStage: true, verifyFrame: () =>
        {
            Check(_layout.Packs[0].NpcId == 1 && _layout.Packs[1].NpcId == 2, "交手过程右背包仍跟随灰狼");
            var active = _player.ActiveCues.Where(cue => cue.Motion != null).ToArray();
            if (actualOpponent == null)
                Check(Math.Abs(shade.Color.A - normalShade) < .01f &&
                    _layout.Packs.All(pack => pack.GetParent<Control>().Visible), "非玩家直击保持全景亮度和储物阵");
            overlap |= active.Length == expected.Length;
            if (requireOverlap && active.Any(cue => cue.IsCloseUp) && active.Any(cue => !cue.IsCloseUp))
                Check(_layout.Stage.FocusOpponentId == actualOpponent, "队友交手期间保留玩家的镜头");
            if (_layout.Stage.GroupFocusCount != 0)
            {
                Check(actualOpponent == _layout.Stage.FocusOpponentId, "特写跟随玩家实际交手者");
                var background = _layout.Canvas.GetNode<ObserverArena>("Arena");
                var canvas = _layout.Canvas;
                var bounds = background.GetGlobalTransform() * new Rect2(Vector2.Zero, background.Size);
                var baseBounds = canvas.GetGlobalTransform() * new Rect2(Vector2.Zero, canvas.Size);
                Check(bounds.Grow(1).Encloses(baseBounds), "平移缩放期间舞台背景覆盖可见区域");
                focus = true;
            }
            foreach (var cue in active)
            {
                var motion = cue.Motion!;
                var step = (motion.First.NpcId, motion.First.Moves, motion.Second.NpcId, motion.Second.Moves);
                Check(expected.Contains(step), "参与者和移动资格符合本次交手");
                Check(Math.Abs(motion.First.Contact.X - motion.Second.Contact.X) >= BattleStageFootwork.MinimumMeleeGap - .001f,
                    "交手时双方保持横向兵器距离");
                seen.Add((step.Item1, step.Item3));
                foreach (var actor in new[] { motion.First, motion.Second })
                {
                    Check(_layout.Stage.IndexOf(actor.NpcId) >= 0, "动作归属于实际演员");
                    if (!actor.Moves)
                        Check(cue.FootAt(actor.NpcId) == actor.Start, "原地远程与直击受击者脚点固定");
                }
                if (cue.IsCloseUp && cue.Progress is > .32f and < .74f)
                {
                    Check(shade.Color.A >= normalShade + .36f, "玩家特写时明显压暗背景");
                    Check(_layout.Packs.All(pack => !pack.GetParent<Control>().Visible), "特写期间隐藏两侧储物阵");
                    zoomedNear |= !motion.IsRanged && arena.Scale.X >= 1.40f;
                    Rect2 GlobalBounds(Control node) => node.GetGlobalTransform() * new Rect2(Vector2.Zero, node.Size);
                    var cards = new[] { "LeftContestCard", "RightContestCard" }
                        .Select(cardName => _layout.Stage.GetNode<ObserverContestCard>(cardName)).Where(node => node.Visible).ToArray();
                    Check(cards.All(card => _layout.Packs.All(pack =>
                        !GlobalBounds(card).Intersects(GlobalBounds(pack.GetParent<Control>())))), "出招卡避开背包");
                    if (cue.Event.Contest is { } contest)
                    {
                        var values = cards.Select(card => card.GetNode<Label>("Readout/Points").Text).Order().ToArray();
                        Check(cards.Length == 2 && values.SequenceEqual(new[] { contest.Left.Value.ToString(), contest.Right.Value.ToString() }.Order()),
                            "正式对拼和平局均显示双方实际点数");
                    }
                    else
                    {
                        var source = cue.Event.Damage!.SourceCard!;
                        Check(cards.Length == 1 && cards[0].GetNode<Label>("Readout/Points").Text == "9" &&
                            cards[0].GetNode<Label>("Readout/Title").Text == ObserverArtCatalog.CardName(source.Name, source.DefineId),
                            "玩家直击显示来源卡和实际出手值，扣血数字独立");
                    }
                    Check(cards.All(card => card.GetNode<Label>("Readout/Description").Text.Length > 0),
                        "出招卡保留说明");
                    foreach (int actorId in new[] { motion.First.NpcId, motion.Second.NpcId })
                    {
                        int index = _layout.Stage.IndexOf(actorId);
                        var foot = _layout.Stage.GetGlobalTransform() * _layout.Stage.FootAt(index);
                        var head = _layout.Stage.GetGlobalTransform() * _layout.Stage.HeadAt(index);
                        var viewport = _view.GetViewportRect().Grow(1);
                        Check(viewport.HasPoint(foot) && viewport.HasPoint(head), "特写期间两人的头和脚都在窗口内");
                        float actorX = _layout.Stage.FootAt(index).X;
                        float shoulder = _layout.Stage.HeightAt(index) * .32f;
                        var safe = _layout.Stage.TextLimits;
                        Check(actorX - shoulder >= safe.X - 1 && actorX + shoulder <= safe.Y + 1,
                            $"特写演员 {actorId} 躯干进入了背包区（脚点 {actorX:0.0}、安全区 {safe.X:0.0} 至 {safe.Y:0.0}）");
                    }
                }
            }
            var stage = _layout.Stage;
            float frontLeft = Math.Max(stage.AnimatedFootAt(stage.IndexOf(1)).X, stage.AnimatedFootAt(stage.IndexOf(3)).X);
            float frontRight = Math.Min(stage.AnimatedFootAt(stage.IndexOf(2)).X, stage.AnimatedFootAt(stage.IndexOf(4)).X);
            Check(frontRight - frontLeft >= BattleStageFootwork.MinimumMeleeGap - .001f, "多组交手同时移动时两队前排仍有距离");
        });
        Check(seen.Count == expected.Length && (!requireOverlap || overlap) && focus == actualOpponent.HasValue,
            "每次交手都实际播出，镜头只跟玩家，独立拼点可以并发");
        Check(Math.Abs(shade.Color.A - normalShade) < .01f &&
            _layout.Packs.All(pack => pack.GetParent<Control>().Visible), "收招后恢复亮度和储物阵");
        if (actualOpponent.HasValue && expected.All(step => step.FirstMoves && step.SecondMoves))
            Check(zoomedNear, "玩家近战拼点实际拉近镜头");
        var feet = _layout.Stage.GroundFeet!;
        Check(feet.Values.All(point => point.X is >= 4 and <= 96 && point.Y is >= 19 and <= 81) &&
            Math.Max(feet[1].X, feet[3].X) < Math.Min(feet[2].X, feet[4].X), "最终脚点在舞台内而且无穿插");
        CheckSettledSpacing();
    }

    private void CheckSettledSpacing()
    {
        var feet = _layout.Stage.GroundFeet!;
        Check(Math.Min(feet[2].X, feet[4].X) - Math.Max(feet[1].X, feet[3].X) >= BattleStageFootwork.MinimumFrontlineGap - .001f,
            "双方最前脚点之间的留白达到最小间距");
        foreach (var (first, second) in new[] { (1, 3), (2, 4) })
        {
            var distance = feet[first] - feet[second];
            float horizontal = distance.X / BattleStageFootwork.SameCampSpacingX;
            float depth = distance.Y / BattleStageFootwork.SameCampSpacingY;
            Check(horizontal * horizontal + depth * depth >= .999f, "队友落点避开其他演员的脚下空间");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("多人舞台视觉验收失败：" + message);
    }

    private async Task Capture(string name, int maximumFrames, bool teamStage = false, Action? verifyFrame = null)
    {
        _layout.PresentationCaption = "表现验收 · 构造值案例（非正式战斗） · " + name;
        var images = new List<(int Frame, Godot.Image Image)>();
        var records = new List<string>();
        int settledFrames = 0;
        for (int frame = 0; frame < maximumFrames; frame++)
        {
            _player.Update(playbackSpeed / 60);
            _view.RefreshForFixture();
            _layout.Play.Disabled = _layout.Pause.Disabled = _layout.Step.Disabled = _layout.Restart.Disabled = true;
            await _view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            verifyFrame?.Invoke();
            // 全部逻辑样本存档，图片按间隔取样并保留落稳首末两帧。
            if (frame % (teamStage ? 6 : 2) == 0 || _player.IsIdle && (!teamStage || settledFrames is 0 or 9))
                images.Add((frame, _view.GetViewport().GetTexture().GetImage()));
            records.Add(JsonSerializer.Serialize(new
            {
                frame, display = _player.DisplaySnapshot,
                active = _player.ActiveCues.Select(c => new
                {
                    c.Event, c.Progress, c.StartsOnStage, c.ContinuesOnStage, c.IsCloseUp,
                    feet = c.Motion == null ? null : new[] { c.Motion.First, c.Motion.Second }.Select(step =>
                    {
                        var foot = c.FootAt(step.NpcId)!.Value;
                        return new { step.NpcId, step.Moves, x = foot.X, y = foot.Y };
                    })
                }),
                pending = Enumerable.Range(0, 2).Select(side => new
                {
                    card = _layout.Pending.Card(side),
                    flight = _layout.Pending.Flight(side)?.Progress,
                    readyAt = _layout.Stage.ReadyCardBounds(side).GetCenter().X
                }),
                stage = new
                {
                    zoom = _layout.Canvas.GetNode<ObserverArena>("Arena").Scale.X,
                    shade = _layout.Canvas.GetNode<ColorRect>("Shade").Color.A,
                    cloudFrame = _layout.Canvas.GetNode<ObserverArena>("Arena").CloudFrame,
                    cloudOffset = _layout.Canvas.GetNode<ObserverArena>("Arena").CloudOffset,
                    mountainOffset = _layout.Canvas.GetNode<ObserverArena>("Arena").MountainOffset,
                    holding = _player.IsHoldingApproach,
                    holdingImpact = _player.IsHoldingImpact,
                    backpackOpacity = _layout.Stage.BackpackOpacity,
                    packsVisible = _layout.Packs.Select(pack => pack.GetParent<Control>().Visible),
                    cardOpacity = _layout.Stage.ContestCardsOpacity,
                    cards = new[] { "LeftContestCard", "RightContestCard" }
                        .Select(cardName => _layout.Stage.GetNode<ObserverContestCard>(cardName))
                        .Where(card => card.Visible)
                        .Select(card => new
                        {
                            title = card.GetNode<Label>("Readout/Title").Text,
                            description = card.GetNode<Label>("Readout/Description").Text,
                            value = card.GetNode<Label>("Readout/Points").Text
                        }),
                    sounds = _layout.Stage.SoundHistory,
                    readoutY = _layout.Stage.ContestReadoutAt.Y,
                    centerLine = _layout.Stage.CenterLine,
                    focusOpponent = _layout.Stage.FocusOpponentId,
                    packs = _layout.Packs.Select(pack => pack.NpcId),
                    actors = _player.DisplaySnapshot.Participants.Where(npc => _layout.Stage.IndexOf(npc.Id) >= 0).Select(npc =>
                    {
                        int side = _layout.Stage.IndexOf(npc.Id);
                        var foot = _layout.Stage.FootAt(side);
                        var ground = _layout.Stage.GroundFeet?.GetValueOrDefault(npc.Id);
                        return new { npc.Id, npc.Team, npc.Status, x = foot.X, y = foot.Y,
                            groundX = ground?.X, groundY = ground?.Y, pose = _layout.Stage.PoseAt(side), spine = _layout.Stage.UsesSpineAt(side),
                            alpha = _layout.Stage.AlphaAt(side), height = _layout.Stage.HeightAt(side) };
                    })
                }
            }, BattleJson.Options));
            settledFrames = _player.IsIdle ? settledFrames + 1 : 0;
            if (settledFrames >= 10) break;
        }
        foreach (var item in images)
        {
            var error = item.Image.SavePng(Path.Combine(_directory, $"{name}-{item.Frame:D3}.png"));
            item.Image.Dispose();
            if (error != Error.Ok) throw new IOException("视觉案例截图失败：" + error);
        }
        File.WriteAllLines(Path.Combine(_directory, name + ".jsonl"), records);
        if (!_player.IsIdle) throw new InvalidOperationException("视觉案例未在预期显示时间内收尾：" + name);
    }

    private void Advance(BattleSnapshot next, params StagePresentationEvent[] events) => Advance(next, [], events);

    private void Advance(BattleSnapshot next, IReadOnlyList<string> trace, params StagePresentationEvent[] events)
    {
        _tick++;
        // 事实与终态的灵元集合都使用明确源格，避免测试自身制造源格重现。
        next = next with { Tick = _tick };
        foreach (var fact in events.Where(e => e.ManaAssigned != null))
            next = Change(next, fact.NpcId, n => n with { Backpack = n.Backpack with { Mana = n.Backpack.Mana.Where(m => m.X != fact.ManaAssigned!.SourceCell.X || m.Y != fact.ManaAssigned.SourceCell.Y).ToArray() } });
        _snapshot = next;
        _player.Submit(new BattlePresentationFrame(BattlePresentationFrame.CurrentSchemaVersion, sessionId, _tick, false, next, events,
            events.Length > 0 ? events[0].Sequence : _sequence + 1, _sequence)
        {
            StrikePoints = BattleStrikePoints.Capture(next, events, trace)
        }, playbackSpeed);
        File.AppendAllText(Path.Combine(_directory, "fixture-frames.jsonl"), JsonSerializer.Serialize(_player.DisplaySnapshot, BattleJson.Options) + "\n");
    }

    private StagePresentationEvent Fact(StagePresentationKind kind, int npcId, CardSnapshot? card,
        long? action = null, long? contestId = null, long? effectId = null, ManaAssignedPresentation? mana = null,
        CardUsedPresentation? used = null, PendingPresentation? pending = null, ContestPresentation? contest = null,
        DamagePresentation? damage = null, CardAddedPresentation? added = null, CardAppliedPresentation? applied = null) =>
        new(_tick + 1, ++_sequence, false, kind, npcId, card == null ? null : Copy(card), action, null, contestId, effectId,
            mana, used, pending, contest, damage, added, applied);

    private CardSnapshot Card(int id) => _snapshot.Participants.SelectMany(n => n.Cards).Single(c => c.Id == id);
    private BattleSnapshot WithCard(CardSnapshot card, BattleSnapshot? source = null) => (source ?? _snapshot) with
    {
        Participants = (source ?? _snapshot).Participants.Select(n => n with { Cards = n.Cards.Select(c => c.Id == card.Id ? card : c).ToArray() }).ToArray()
    };
    private static BattleSnapshot Change(BattleSnapshot source, int id, Func<NpcSnapshot, NpcSnapshot> change) =>
        source with { Participants = source.Participants.Select(n => n.Id == id ? change(n) : n).ToArray() };
    private static StagePresentationCard Copy(CardSnapshot card) => new(card.Id, card.DefineId, card.Name, card.Size,
        card.Keywords ?? (card.IsWound ? new[] { "Wound" } : Array.Empty<string>()), card.RequiredElements.Select(e => new PresentationManaCost(e.Element, e.Amount)).ToArray(),
        card.AssignedElements, card.Cells.Select(c => new PresentationCell(c.X, c.Y)).ToArray(), card.Shape.Select(c => new PresentationCell(c.X, c.Y)).ToArray())
        {
            Center = card.Center is { } p ? new(p.X, p.Y) : null, Rotation = (BackpackRotation)card.Rotation,
            IsFrozen = card.IsFrozen, UseCount = card.UseCount, ApplyCount = card.ApplyCount,
            Phase = Enum.Parse<StageCardPhase>(card.Phase), AmmoRemaining = card.AmmoRemaining, AmmoCapacity = card.AmmoCapacity
        };
    private static CardSnapshot MakeCard(int id, string define, string name, CellSnapshot[] cells, ElementAmount[] need, bool frozen = false, bool wound = false)
    {
        var axial = cells.Select(c => BackpackCoordinates.ToAxial(new(c.X, c.Y))).ToArray();
        var (q, r) = axial[0];
        return new(id, define, name, cells.Length, "Waiting", frozen, 0, 0, false, wound, cells, [], need)
        { Center = cells[0], Shape = axial.Select(c => new BackpackCell(c.Q - q, c.R - r)).ToArray() };
    }

    private static BattleSnapshot Initial()
    {
        var valid = Enumerable.Range(0, 25).Select(i => new CellSnapshot(i % 5, i / 5)).ToArray();
        var mana = new[] { new ManaSnapshot(0, 0, "Shui"), new ManaSnapshot(1, 0, "Shui"), new ManaSnapshot(2, 0, "Shui"), new ManaSnapshot(4, 2, "Huo") };
        var pack = new BackpackSnapshot(5, 5, 25, 104, 0, 1, 0, 0, 0, valid, mana)
        {
            ScanBatches = valid.GroupBy(c => c.Y).Select(g => new BackpackScanBatch(BackpackScanMode.TopDown, g.Key,
                g.Select(c => new BackpackCell(c.X, c.Y)).ToArray())).ToArray()
        };
        var water = MakeCard(101, "card_shui_freeze", "两格水卡", new[] { new CellSnapshot(0, 1), new CellSnapshot(1, 1) }, new[] { new ElementAmount("Shui", 2) });
        var mixed = MakeCard(102, "card_tu_slow", "混色冻结", new[] { new CellSnapshot(2, 1), new CellSnapshot(3, 1), new CellSnapshot(2, 2) },
            new[] { new ElementAmount("Jin", 1), new ElementAmount("Mu", 1), new ElementAmount("Shui", 1) }, frozen: true);
        var three = MakeCard(103, "card_shui_freeze", "三格水卡", new[] { new CellSnapshot(0, 3), new CellSnapshot(1, 3), new CellSnapshot(2, 3) }, new[] { new ElementAmount("Shui", 3) }) with { AssignedElements = new[] { "Shui" } };
        var main = MakeCard(104, "Ling_XuanRui", "无蓄灵", new[] { new CellSnapshot(4, 4) }, Array.Empty<ElementAmount>()) with { IsMain = true };
        var left = new NpcSnapshot(1, "测试甲", "TeamA", "Active", 80, 24, 7, 18, null, null, null, pack, new[] { water, mixed, three, main }, Array.Empty<BuffSnapshot>(), null)
            { HpMax = 100, MpMax = 30, SpMax = 12 };
        var enemy = MakeCard(201, "card_jin_slash", "金刃", new[] { new CellSnapshot(0, 1) }, new[] { new ElementAmount("Jin", 1) });
        // 长剑跨两格：验收图像在 x=2 的内部格界连续，保留相邻空格与外部间距。
        var sword = MakeCard(202, "card_fabao_jian", "连贯长剑", new[] { new CellSnapshot(1, 3), new CellSnapshot(2, 3) }, new[] { new ElementAmount("Jin", 2) });
        var right = new NpcSnapshot(2, "测试乙", "TeamB", "Active", 0, 0, 3, 0, null, null, null, pack with { Mana = Array.Empty<ManaSnapshot>() }, new[] { enemy, sword }, Array.Empty<BuffSnapshot>(), null)
            { HpMax = 0, MpMax = 0, SpMax = 9 };
        return new BattleSnapshot(0, 0, 10, false, new[] { left, right }, null, null)
            { MainPlayerId = 1, CurrentTargetId = 2, CombatSeed = 12345 };
    }
}
