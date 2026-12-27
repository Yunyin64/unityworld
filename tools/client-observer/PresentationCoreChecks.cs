using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace Xianxia.Client.Battle;

/// <summary>真实内存战斗与 Lua 边界测试；不修改正式模板、卡定义或 Lua 文件。</summary>
internal static class PresentationCoreChecks
{
    private static int _assertions;
    private static Lua _lua = null!;
    private static void Check(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException("表现核心断言失败：" + message);
    }
    public static void Run(string root)
    {
        _assertions = 0;
        using var lua = new Lua(); _lua = lua;
        // 固定六列五行的时序样本只写到本次独立数据目录。
        var fixture = Directory.CreateTempSubdirectory("observer-board-");
        string source = Path.Combine(root, "UnityWorld", "Data");
        string data = Path.Combine(fixture.FullName, "Data");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(data, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        var board = new ShapeDefine
        {
            ID = "observer-board", Type = ShapeType.Backpack,
            Cells = (from y in Enumerable.Range(0, 5) from x in Enumerable.Range(0, 6)
                     select new BackpackCell(x - (y >> 1), y)).ToList()
        };
        File.WriteAllText(Path.Combine(data, "Shape", "Presentation.json"), System.Text.Json.JsonSerializer.Serialize(new[] { board }));
        File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "Presentation.json"),
            """[{"ID":"bp_main_6x5","BackpackShape":"observer-board","ScanMode":"TopDown"}]""");
        WorldMgr.Initialize(48031, fixture.FullName);
        try
        {
            WorldMgr.Start();
            ManaUseAndPending();
            ContestsAndStraight();
            DamageAndPlacement();
            PassiveCardEntry();
            PassiveOwnership();
            BufferLifecycle();
            CardTipEquipmentProbe();
            Console.WriteLine($"PRESENTATION_CORE_OK assertions={_assertions}");
        }
        finally { WorldMgr.End(); fixture.Delete(true); }
    }
    // 和首页、模板编辑器共用项目案例与角色，避免检查另造一副牌。
    internal static void CheckHex(string root, string dataRoot, string directory)
    {
        // 非方盘中七格功法占满第一圈，批号 1 对应几何第二圈。
        var center = new BackpackCell(2, 1);
        var layout = new NpcBackpackData { Width = 5, Height = 3 };
        for (int y = 0; y < layout.Height; y++)
        for (int x = 0; x < layout.Width; x++)
            layout.Cells[(x, y)] = new(x, y) { IsMainCard = BackpackCoordinates.Distance(center, new(x, y)) <= 1 };
        layout.Center = center;
        var method = new CultivationDefine { ScanMode = BackpackScanMode.Outward };
        var hollow = new StagePresentationCard(1, "ring", "环", 2, [], [], [],
            [new(1, 1), new(3, 1)], [new(-1, 0), new(1, 0)]) { Center = new(2, 1), Rotation = BackpackRotation.None };
        var inner = hollow with { Id = 2, Cells = [new(2, 1)], Shape = [new(0, 0)] };
        var ring = BattlePresentationState.Copy(hollow, 0);
        var middle = BattlePresentationState.Copy(inner, 0);
        Check(ring.Id != middle.Id && ring.Center == middle.Center && !ring.Cells.Contains(middle.Center!) &&
            BattlePresentationState.Copy(inner with { Cells = [], Center = null, Rotation = null }, 0).Center == null,
            "同中心实例独立，候补没有场内中心");
        var batches = StageBackpack.BuildScanBatches(layout, method, 1, out _);
        Check(batches[0].Cells.Count == 7 && batches[1].Number == 2 && batches.SelectMany(b => b.Cells).Count() == 15,
            "非方盘跳过空圈，保留每个本体格");
        method.ScanMode = BackpackScanMode.LeftToRight;
        Check(StageBackpack.BuildScanBatches(layout, method, 1, out _).Count == 5, "五列三行的逐列轮长为五批");

        string manifest = Path.Combine(root, "assets/testing/battle_cases.json");
        var sample = BattleCaseCatalog.Load(manifest);
        var fingerprint = BattleCaseFactory.Fingerprint(dataRoot).Sha256;
        foreach (var battle in new[] { sample, BattleCaseCatalog.Load(manifest, "row-column") })
            File.WriteAllText(Path.Combine(directory, battle.Id + ".json"),
                BattleCaseFactory.VerifyVersion(battle, fingerprint).ToJson());

        WorldMgr.Initialize(sample.WorldSeed, dataRoot);
        try
        {
            WorldMgr.Start();
            var a = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get(sample.Participants[0].TemplateId));
            var b = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get(sample.Participants[1].TemplateId));
            var scene = Scene(a, b);
            var actor = scene.GetCombatants()[a.Id];
            var target = scene.GetCombatants()[b.Id];
            var projector = new BattleSnapshotProjector();
            projector.CaptureInitial(scene);
            var before = projector.CopyNpc(target).Backpack;
            Check(before.ScanCenter == new CellSnapshot(2, 2) && before.BatchCount == 4, "扩圈中心与四个非空批次");
            Check(before.ScanBatches.SelectMany(batch => batch.Cells).SequenceEqual(target.Backpack.ScanBatches.SelectMany(batch => batch.Cells)),
                "快照保留每批的真实起点和顺序");
            target.Backpack.Charge(49.5);
            actor.Backpack.AddStun(2);
            scene.Tick();
            var after = projector.CopyNpc(target).Backpack;
            Check(scene.CurrentTick == 1 && after.CompletedBatches == 5 && after.Round == 2 && after.BatchIndex == 1 && after.ScanProgress == .5m,
                "单步跨轮完成下一轮功法并保留余量");
            Check(projector.CopyNpc(actor).Backpack is { StunTicks: 1, ScanProgress: 0, Round: 1, BatchIndex: 0 },
                "对手独立停留在首批");
            Check(ReferenceEquals(before.ScanBatches, after.ScanBatches) && before.Round == 1 && before.ScanProgress == 0,
                "只读表复用，历史时钟不变");
            // 两名角色同一位置的横二格朝向相反。先触发实际分配，再在同 Tick 召回。
            scene.DrainPresentationEvents();
            var pair = new[] { actor, target }.Select(n => n.GetField().Single(c => c.DefineId == "card_shui_freeze")).ToArray();
            foreach (var card in pair)
            {
                Light(card);
                Check(card.Owner.TryRecall(card) && !card.Owner.Backpack.GetCardRotation(card.Id).HasValue &&
                    card.Owner.Backpack.GetCardPosition(card.Id) == null,
                    "召回后战斗位置和朝向同时释放");
            }
            var events = scene.DrainPresentationEvents();
            var recalled = events.Where(e => e.Kind == StagePresentationKind.CardRecalledFromBackpack).Select(e => e.Card!).ToArray();
            Check(recalled.Length == 2 && recalled[0].Cells.ToHashSet().SetEquals(recalled[1].Cells) &&
                recalled[0].Center == new PresentationCell(0, 0) && recalled[1].Center == new PresentationCell(1, 0) &&
                recalled[0].Rotation == BackpackRotation.None && recalled[1].Rotation == BackpackRotation.Clockwise180,
                "同占格的相反朝向未丢失");
            foreach (var card in recalled)
            {
                var assigned = events.First(e => e.Card?.Id == card.Id && e.ManaAssigned != null);
                Check(assigned.Tick == scene.CurrentTick && assigned.Card!.Cells.SequenceEqual(card.Cells) &&
                    assigned.Card.Center == card.Center && assigned.Card.Shape.SequenceEqual(card.Shape) && assigned.Card.Rotation == card.Rotation,
                    "同 Tick 早先的灵元事件仍可独立定位该卡");
            }
            Check(projector.CopyNpc(target).Cards.All(c => c.Id != pair[1].Id), "终态不借用备战位置");
            scene.Cleanup();
            Console.WriteLine($"HEX_PRESENTATION_CORE_OK assertions={_assertions}");
        }
        finally { WorldMgr.End(); }
    }

    private static Npc NewNpc()
    {
        var npc = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "presentation-test", InitStat = new()
        { ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10, ["ShenShi"] = 10, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10 } });
        var main = npc.GainCard("bp_main_6x5");
        GongFaMgr.Instance.InstantiateFromDefine(main.Id, CultivationDefineMgr.Instance.Get("bp_main_6x5"));
        npc.SelectMainGongFa(main.Id);
        npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "presentation-test"));
        return npc;
    }
    private static Card Place(Npc npc, string id, int x, int y)
    { var card = npc.GainCard(id); npc.PlaceBackpackCardInternal(card.Id, x, y); return card; }
    private static CombatStage Scene(Npc a, Npc b, bool observe = true)
    {
        var scene = new CombatStage();
        scene.Init(48031, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 2000);
        scene.EnablePresentationRecording(observe);
        scene.PreStart(); scene.Start(); scene.DrainPresentationEvents();
        return scene;
    }
    private static StageCard Card(CombatStage scene, Npc owner, Card source) => scene.GetCombatants()[owner.Id].GetField().Single(c => c.Id == source.Id);
    private static void To(CombatStage scene, int tick) { while (scene.CurrentTick < tick && !scene.IsFinished) scene.Tick(); }
    private static void Light(StageCard card)
    {
        foreach (var cost in card.GetManaCost())
            while (card.AssignedElements.Count(e => e.Equals(cost.Key)) < cost.Value)
            {
                var cell = card.Owner.Backpack.EmptyCells()[0];
                card.Owner.Backpack.PlaceMana(cell, cost.Key);
                Check(card.Owner.Backpack.TryAssign(cell, card), "测试补灵成功");
            }
    }
    private static void Script(StageCard card, string body)
    {
        card.env = (LuaTable)_lua.DoString("return {" + body + "}")[0];
        card.env["m_Self"] = card; card.env["m_Owner"] = card.Owner;
        card.ScanLuaHooks();
    }

    private static void CardTipEquipmentProbe()
    {
        int[] observed = Run(true);
        int[] control = Run(false);
        Check(observed.SequenceEqual(control), "只读装备和数值快照与同种子未观察场的后续随机序列一致");
        Console.WriteLine("CARD_TIP_NUMBER_PROBE_OK weapon=8,12 pending=8,15,14 damage=13");

        int[] Run(bool observe)
        {
            var a = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
            a.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "card-tip-probe"));
            var sword = a.GetAllCards().Single(card => card.DefineId == "card_fabao_jian");
            sword.GetEquip().Attack = 8;
            var b = NewNpc();
            var scene = Scene(a, b);
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                var target = scene.GetCombatants()[b.Id];
                var slash = owner.GetField().Single(card => card.DefineId == "card_form_zhan");
                var projector = new BattleSnapshotProjector();
                if (observe)
                {
                    projector.CaptureInitial(scene);
                    Read(8);
                }

                LightSlash();
                To(scene, 30);
                Check(owner.PendingSlot?.SourceCard.Id == slash.Id && owner.PendingSlot.FinalValue == 8,
                    "武器攻击力 8 的真实斩击入槽");
                var change = new APIContext { Scene = scene, Caster = owner, SourceCard = slash };
                change.Set("Domain", "Self");
                change.Set("Stat", "Attack");
                change.Set("Delta", 4f);
                change.Set("Rounds", 4);
                StageBaseFunc.ChangeEquipmentStat(change);
                owner.AddModifier("Zhan_Changed_Once", 3);
                target.AddModifier("Zhan_DamageIn_Changed", -2);
                if (observe) Read(12);
                Check(owner.PendingSlot!.FinalValue == 8 && owner.GetAllModifiers().Any(mod => mod.DefineId == "Zhan_Changed_Once"),
                    "已入槽拼点保持原值，单次强化在下一次构造时才生效");

                To(scene, 50);
                LightSlash();
                To(scene, 80);
                Check(owner.PendingSlot?.SourceCard.Id == slash.Id && owner.PendingSlot.FinalValue == 15 &&
                    owner.GetAllModifiers().All(mod => mod.DefineId != "Zhan_Changed_Once"),
                    "斩击真实出手得到 12 + 3，单次强化消费");
                owner.AddModifier("Zhan_Changed", 2);
                To(scene, 100);
                LightSlash();
                To(scene, 130);
                Check(owner.PendingSlot?.SourceCard.Id == slash.Id && owner.PendingSlot.FinalValue == 14 &&
                    owner.GetAllModifiers().Any(mod => mod.DefineId == "Zhan_Changed"),
                    "持续强化在后续入槽中贡献 2 并保留");
                Check(scene.ReadPresentationEvents().Any(fact => fact.Damage is { HpDamage: 13 } damage &&
                    damage.SourceCard?.Id == slash.Id && damage.TargetNpcId == b.Id),
                    "目标斩击抗性在伤害阶段将 15 调整为 13");
                return Enumerable.Range(0, 4).Select(_ => scene.RandomIndex(100_000)).ToArray();

                void LightSlash()
                {
                    var cell = owner.Backpack.EmptyCells()[0];
                    owner.Backpack.PlaceMana(cell, ElementType.Jin);
                    Check(owner.Backpack.TryAssign(cell, slash), "通用费用的真实斩击可以用金灵元点亮");
                }

                void Read(int expected)
                {
                    int tick = scene.CurrentTick;
                    int events = scene.ReadPresentationEvents().Count;
                    var cache = slash.Stats.GetFinalCache().ToArray();
                    var modifiers = owner.GetAllModifiers().Select(mod => (mod.Id, mod.CurrentStack, mod.RemainingTime)).ToArray();
                    for (int repeat = 0; repeat < 3; repeat++)
                    {
                        var shown = projector.CopyNpc(owner);
                        var parent = shown.Cards.Single(card => card.Id == slash.ParentCardId);
                        Check(parent.Equipment?.Attack == expected && slash.GetEquipData().GetValue("Attack", 0) == expected,
                            $"绑定装备的只读快照提供 {expected}");
                    }
                    Check(scene.CurrentTick == tick && scene.ReadPresentationEvents().Count == events &&
                        slash.Stats.GetFinalCache().SequenceEqual(cache) &&
                        owner.GetAllModifiers().Select(mod => (mod.Id, mod.CurrentStack, mod.RemainingTime)).SequenceEqual(modifiers),
                        "重复读取保留 Tick、事件、属性缓存和 Buff");
                }
            }
            finally { scene.Cleanup(); }
        }
    }

    private static void ManaUseAndPending()
    {
        var a = NewNpc(); var b = NewNpc();
        var source1 = Place(a, "bp_attack", 2, 0); var source2 = Place(a, "bp_attack", 4, 0);
        var scene = Scene(a, b); var one = Card(scene, a, source1); var two = Card(scene, a, source2);
        // 两个真实源格在各自卡前，同一行依次分配；本行成功额度阻止第二张使用。
        one.Owner.Backpack.PlaceMana(new(1, 0), ElementType.Jin);
        one.Owner.Backpack.PlaceMana(new(3, 0), ElementType.Jin);
        To(scene, 10);
        var events = scene.DrainPresentationEvents();
        var assigned = events.Where(e => e.Kind == StagePresentationKind.ManaAssigned).ToArray();
        Check(assigned.Length == 2 && assigned[0].Card!.Id == one.Id && assigned[1].Card!.Id == two.Id, "同名实例按实际分配目标区分");
        Check(assigned[0].ManaAssigned!.SourceCell == new PresentationCell(1, 0) && assigned[1].ManaAssigned!.SourceCell == new PresentationCell(3, 0), "两个灵元真实零基源格");
        var used = events.Single(e => e.Kind == StagePresentationKind.CardUsed);
        Check(used.Tick == 10 && assigned[0].Sequence < used.Sequence && used.CardUsed!.Before.Count == 1 && used.CardUsed.After.Count == 0, "同 Tick 分配后使用清空保留顺序");
        Check(one.LitCount == 0 && two.LitCount == 1, "最终点亮与中间记录独立");
        Check(events.Single(e => e.Kind == StagePresentationKind.PendingChanged).ActionId == used.ActionId, "使用与真实入槽关联");
        Check(!events.Any(e => e.Kind == StagePresentationKind.CardApplied), "只待发不提前生效");
        one.Owner.Backpack.PlaceMana(new(5, 0), ElementType.Huo);
        Check(one.Owner.Backpack.AssignManaAt(new(5, 0), one.Owner.GetField()) == null, "不匹配灵元留格");
        Check(scene.ReadPresentationEvents().Count == 0, "未分配不伪造事件");
        // 移到尚未扫描的末行，用真扫描检查后招催出与轮末直击。
        var move = new APIContext { Scene = scene, Caster = one.Owner, SourceCard = two };
        move.Set("Domain", "Self");
        move.Set("Direction", "Down");
        APIMgr.Instance.Execute("SlideCard", move);
        To(scene, 50);
        Check(one.Owner.Backpack.GetCardPosition(two.Id)?.Y == 5 &&
            scene.ReadPresentationEvents().Count(e => e.Kind == StagePresentationKind.CardUsed && e.Card!.Id == two.Id) == 1
            && two.LitCount == 0 && one.ApplyCount == 1 && two.ApplyCount == 1, "满槽攻击末格只支付一次并催出前招，末行两招各生效一次");
        var later = scene.ReadPresentationEvents().Single(e => e.Kind == StagePresentationKind.CardUsed && e.Card!.Id == two.Id);
        Check(assigned[1].Card!.Center is { Y: 0 } && later.Card!.Center is { Y: 4 } &&
            assigned[1].Card!.Cells[0].Y == 0, "移动后仍保留两次事件各自的中心");
        Check(assigned[0].Card!.AssignedElements.Count == 1 && assigned[0].ManaAssigned!.After.Count == 1, "历史值不会被使用清空");
        scene.Cleanup();
    }
    private static void ContestsAndStraight()
    {
        foreach (var equal in new[] { true, false })
        {
            var a = NewNpc(); var b = NewNpc(); var ca = Place(a, "bp_attack", 1, 0); var cb = Place(b, "bp_attack", 1, 0);
            var scene = Scene(a, b); var one = Card(scene, a, ca); var two = Card(scene, b, cb);
            // 使用真实 Lua Contest；非平局在入槽后改拼点测试结算，不改生产数据。
            Light(one); Light(two);
            if (!equal)
            {
                Script(two, "Contest=function(self,ctx) self.m_Self:TryPushToPendingSlot(self.kind, self.element, 3) end");
                two.env["kind"] = ContestType.Zhan; two.env["element"] = ElementType.Jin;
            }
            To(scene, 10);
            var events = scene.DrainPresentationEvents();
            var contest = events.Single(e => e.Kind == StagePresentationKind.ContestResolved);
            Check(new[] { contest.Contest!.Left.Card.Id, contest.Contest.Right.Card.Id }.ToHashSet().SetEquals(new[] { one.Id, two.Id }), "真实双待发卡身份");
            Check(contest.Contest.Left.ActionId != null && contest.Contest.Right.ActionId != null, "双方独立使用关联");
            Check((contest.Contest.WinnerNpcId == null) == equal, "平局早返回与胜负均有记录");
            var applied = events.Where(e => e.Kind == StagePresentationKind.CardApplied && (e.Card!.Id == one.Id || e.Card.Id == two.Id)).ToArray();
            Check(applied.Length == 2 && applied.All(e => e.ContestId == contest.ContestId && e.Sequence > contest.Sequence), "赢家输家和平局双方 Apply 归属同一对拼");
            Check(one.Owner.PendingSlot == null && two.Owner.PendingSlot == null && events.Count(e => e.Kind == StagePresentationKind.PendingChanged) == 4, "同 Tick 双入槽双出槽，终态空");
            var damage = events.Where(e => e.Kind == StagePresentationKind.DamageResolved).ToArray();
            var winnerAction = contest.Contest.Left.NpcId == contest.Contest.WinnerNpcId ? contest.Contest.Left.ActionId : contest.Contest.Right.ActionId;
            Check(equal ? damage.Length == 0 : damage.Length == 1 && damage[0].ContestId == contest.ContestId && damage[0].ActionId == winnerAction, "延迟伤害保留对拼使用来源");
            scene.Cleanup();
        }
        {
            var a = NewNpc(); var b = NewNpc(); var ca = Place(a, "bp_attack", 1, 0);
            var scene = Scene(a, b); var one = Card(scene, a, ca); Light(one); To(scene, 50);
            var events = scene.DrainPresentationEvents();
            Check(!events.Any(e => e.Kind == StagePresentationKind.ContestResolved), "单方直击不伪造对手");
            Check(events.Any(e => e.Kind == StagePresentationKind.DamageResolved && e.ContestId == null), "直击伤害保留无对拼关联");
            scene.Cleanup();
        }
        {
            var a = NewNpc(); var b = NewNpc(); var ca = Place(a, "bp_attack", 1, 0); var cb = Place(b, "bp_attack", 1, 0);
            var cr = Place(a, "bp_attack", 1, 1);
            var scene = Scene(a, b); var one = Card(scene, a, ca); var two = Card(scene, b, cb); var refill = Card(scene, a, cr);
            Light(one); Light(two); Light(refill); To(scene, 20);
            var events = scene.DrainPresentationEvents(); var contest = events.Single(e => e.Contest != null);
            var newEntry = events.Single(e => e.Pending?.Entered == true && e.Card!.Id == refill.Id);
            Check(one.Owner.PendingSlot?.SourceCard == refill && newEntry.Sequence > contest.Sequence && newEntry.Tick > contest.Tick,
                "对拼清空槽位后，下一行扫描生成的独立待发完整保留");
            Check(!events.Any(e => e.Applied != null && e.Card!.Id == refill.Id), "补槽卡尚未生效不提前弹名");
            scene.Cleanup();
        }
    }
    private static void DamageAndPlacement()
    {
        var a = NewNpc(); var b = NewNpc(); var scene = Scene(a, b); var target = scene.GetCombatants()[b.Id];
        target.ChangeShield(7);
        target.ApplyDamage(new DamageInfo { Damage = 4 });
        target.ApplyDamage(new DamageInfo { Damage = 5 });
        var initial = scene.DrainPresentationEvents().Where(e => e.Damage != null).ToArray();
        Check(initial.Length == 2 && initial[0].Damage!.HpDamage == 0 && initial[0].Damage!.ShieldAbsorbed == 4, "全盾吸收独立事实");
        Check(initial[1].Damage!.HpDamage == 2 && initial[1].Damage!.ShieldAbsorbed == 3, "半盾吸收与实际扣血");
        Check(initial.All(e => e.Damage!.SourceNpcId == null && e.Damage.SourceCard == null), "无来源伤害合法");
        target.AddModifier("Zhan_DamageIn_Changed", -2);
        target.ApplyDamage(new DamageInfo { Damage = 5, damageType = DamageType.Zhan });
        var reduced = scene.DrainPresentationEvents().Single(e => e.Damage != null);
        Check(reduced.Damage!.HpDamage == 3, "DamageIn 减伤后的金额");
        target.RemoveModifier("Zhan_DamageIn_Changed");
        var oldHp = target.GetHp(); target.ApplyDamage(new DamageInfo { Damage = oldHp + 5 });
        var lethal = scene.ReadPresentationEvents().Single(e => e.Damage != null);
        Check(lethal.Damage!.HpBefore == oldHp && lethal.Damage.HpAfter == -5 && lethal.Damage.HpDamage == oldHp + 5, "超额扣血事实在恢复前保存");
        Check(target.GetHp() > 0 && !scene.ReadPresentationEvents().Any(e => e.CardAdded != null), "伤口请求时不提前发布入包");
        target.DealFieldChange();
        var wound = scene.DrainPresentationEvents().Single(e => e.CardAdded != null);
        Check(wound.Card!.Keywords.Contains("Wound") && wound.Card.Cells.Count == wound.Card.Size && wound.Card.Shape.Count == wound.Card.Size, "伤口成功实际占格完整");
        var regular = StageCard.CreateFromData(CardMgr.Instance.InstantiateFromDefine("bp_charge"));
        target.AddStageCard(regular); Check(scene.ReadPresentationEvents().Count == 0, "普通卡仅排队不报成功");
        target.DealFieldChange(); var added = scene.DrainPresentationEvents().Single(e => e.CardAdded != null);
        Check(added.Card!.Id == regular.Id && added.Card.Cells.Count == 3 && added.Card.ManaCost.Sum(c => c.Count) == 3, "通用多格卡完整值");
        target.RemoveStageCard(regular); target.DealFieldChange();
        Check(!target.Backpack.Placements.ContainsKey(regular.Id) && added.Card.Cells.Count == 3, "后续移除不污染历史值");
        foreach (var cell in target.Backpack.EmptyCells()) target.Backpack.PlaceMana(cell, ElementType.Shui);
        var blocked = StageCard.CreateFromData(CardMgr.Instance.InstantiateFromDefine("bp_focus"));
        target.AddStageCard(blocked);
        var rejected = false; try { target.DealFieldChange(); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected && !scene.ReadPresentationEvents().Any(e => e.CardAdded != null), "普通卡失败不发布成功落位");
        var replacement = target.AddWound("bp_wound_small"); target.DealFieldChange();
        var replace = scene.DrainPresentationEvents().Single(e => e.CardAdded != null);
        Check(replace.Card!.Id == replacement.Id && replace.CardAdded!.ReplacedMana.Count == 1 && replace.CardAdded.ReplacedMana[0].Element == ElementType.Shui.ToString(), "伤口替代真实灵元，不伪造吸收");
        scene.Cleanup();
    }
    private static void PassiveCardEntry()
    {
        var a = NewNpc(); var b = NewNpc(); var scene = Scene(a, b);
        To(scene, 1); scene.DrainPresentationEvents();
        var owner = scene.GetCombatants()[a.Id];
        var card = StageCard.CreateFromData(CardMgr.Instance.InstantiateFromDefine("card_monster_langya"));
        owner.AddStageCard(card);
        Check(scene.ReadPresentationEvents().Count == 0, "新被动卡请求时既不提前生效也不提前入包");
        owner.DealFieldChange();
        var events = scene.DrainPresentationEvents();
        var applied = events.Single(e => e.Applied != null && e.Card!.Id == card.Id);
        var added = events.Single(e => e.CardAdded != null && e.Card!.Id == card.Id);
        Check(applied.Sequence < added.Sequence && applied.Tick == 1 && added.Tick == 1 && !added.IsInitialization,
            "战中新被动卡 Start 的真实 Apply 事实先于入场流程完成后的 Added");
        Check(added.Card!.Phase == StageCardPhase.Active && BattlePresentationState.Copy(added.Card, 0).Phase == "Active",
            "新增被动卡的入场事实与回放均显示 Active");
        Check(applied.NpcId == owner.Id && added.NpcId == owner.Id && applied.Card!.DefineId == "card_monster_langya" && applied.Applied!.IsPassive,
            "真实新增被动卡的执行身份与入包所属者一致");
        Check(owner.GetAllModifiers().Any(m => m.DefineId == "Ci_Changed") && owner.Backpack.Placements[card.Id].Count == added.Card!.Cells.Count,
            "真实 Passive.Start 已提交强化，入包记录包含实际成功占格");
        Check(events.Count(e => e.CardAdded != null) == 1 && events.Count(e => e.Applied != null && e.Card!.Id == card.Id) == 1,
            "新被动卡一次生效与一次入包，关键词外层不重复提示");
        scene.Cleanup();
    }
    private static void PassiveOwnership()
    {
        var a = NewNpc(); var b = NewNpc(); var ca = Place(a, "bp_focus", 1, 0); var cb = Place(b, "bp_focus", 1, 0);
        CardMgr.Instance.KeywordSystem.Initialize(ca, ["Passive"]);
        var scene = Scene(a, b); var one = Card(scene, a, ca); var two = Card(scene, b, cb);
        Script(one, "Probe=function(self,ctx) local x=self.m_Owner:GetHp() end");
        one.CallLua("Probe"); Check(scene.ReadPresentationEvents().Count == 0, "空条件检查不生效");
        Script(one, "Probe=function(self,ctx) self.m_Owner:ChangeShield(0); self.m_Owner:RecoverHP(0); self.m_Owner.Backpack:Charge(0) end");
        one.CallLua("Probe"); Check(scene.ReadPresentationEvents().Count == 0, "零动作不弹名");
        Script(one, "Probe=function(self,ctx) self.m_Owner:ChangeShield(2); self.m_Owner:RecoverHP(1) end");
        one.CallLua("Probe", new APIContext { Caster = two.Owner, SourceCard = two, Scene = scene });
        var passive = scene.DrainPresentationEvents().Single();
        Check(passive.Kind == StagePresentationKind.CardApplied && passive.NpcId == one.Owner.Id && passive.Card!.Id == one.Id && passive.Applied!.IsPassive, "多动作一次生效，归属执行卡而非 ctx.SourceCard");
        Script(two, "Probe=function(self,ctx) self.m_Owner:ChangeShield(3) end");
        Script(one, "Probe=function(self,ctx) self.m_Owner:ChangeShield(1); self.other:CallLua('Probe',ctx); self.m_Owner:RecoverHP(1) end");
        one.env["other"] = two; one.CallLua("Probe");
        var nested = scene.DrainPresentationEvents();
        Check(nested.Count == 2 && nested.Select(e => e.Card!.Id).Distinct().Count() == 2 && nested.Select(e => e.EffectId).Distinct().Count() == 2, "嵌套两张同名卡各自一次独立生效");
        // 关键词路径独立于卡自身 Hook；直接实体动作也被标记。
        KeywordMgr.Instance.RegisterKeyword(new() { ID = "PresentationProbe", Script = "PresentationCoreChecks.cs" },
            (LuaTable)_lua.DoString("return {Probe=function(card,ctx) card.Owner.Backpack:AddHaste(2) end}")[0]);
        one.AddKeyword("PresentationProbe"); Script(one, "Probe=function(self,ctx) end"); one.CallLua("Probe");
        var keyword = scene.DrainPresentationEvents().Single();
        Check(keyword.Applied!.Origin == "Keyword:PresentationProbe:Probe", "关键词实际提交被观察");
        Script(one, "Probe=function(self,ctx) self.m_Owner:GetTarget():AddDamage(self.damage) end");
        one.RemoveKeyword("PresentationProbe");
        one.env["damage"] = new DamageInfo(one.Owner, one, two.Owner, two.Owner.GetHp() + 3);
        one.CallLua("Probe");
        var queued = scene.DrainPresentationEvents().Single();
        Check(queued.Applied!.IsPassive, "有效被动伤害请求计为一次生效");
        two.Owner.DealDamage(); two.Owner.DealFieldChange();
        var delayed = scene.DrainPresentationEvents();
        Check(delayed.Single(e => e.Damage != null).EffectId == queued.EffectId && delayed.Single(e => e.CardAdded != null).EffectId == queued.EffectId, "被动延迟伤害及伤口入包保留原生效ID");
        Script(one, "OnPassiveTick=function(self,ctx) self.m_Owner:ChangeShield(1) end");
        To(scene, 1);
        Check(scene.DrainPresentationEvents().Count(e => e.Card!.Id == one.Id && e.Applied?.Origin == "OnPassiveTick") == 1, "真实 Tick 直接被动回调覆盖");
        var triggerBuff = CardModifier.StatBuff("presentation-trigger", "AmountMaxAdd", 1);
        triggerBuff.ExpirePolicy = ExpirePolicy.TriggerBased; triggerBuff.RemoveTriggerId = "OnProbe";
        one.AddCardBuff(triggerBuff);
        scene.TriggerEvent("OnProbe", new APIContext { Caster = one.Owner, SourceCard = one, Scene = scene });
        Check(scene.DrainPresentationEvents().Single().Applied!.Origin == "CardBuffTrigger:OnProbe", "卡直接事件回调有实际效果时归属卡实例");
        scene.Cleanup();
    }
    private static void BufferLifecycle()
    {
        var a = NewNpc(); var b = NewNpc(); var source = Place(a, "bp_focus", 1, 0);
        var scene = Scene(a, b); var card = Card(scene, a, source); Light(card);
        var first = scene.ReadPresentationEvents(); var repeated = scene.ReadPresentationEvents();
        Check(first.Count == repeated.Count && first[0].Sequence == repeated[0].Sequence, "重复读取不消费或增序号");
        var drained = scene.DrainPresentationEvents(); Check(drained.Count == first.Count && scene.ReadPresentationEvents().Count == 0, "转交释放缓冲");
        To(scene, 10); var last = scene.ReadPresentationEvents();
        Check(last.Count > 0 && last[0].Sequence > first[^1].Sequence, "转交后序号单调");
        scene.EnablePresentationRecording(false); To(scene, 60);
        Check(scene.ReadPresentationEvents().Count == 0, "关闭即释放，关闭期间不积压");
        scene.EnablePresentationRecording(true); Script(card, "Probe=function(self,ctx) self.m_Owner:ChangeShield(1) end"); card.CallLua("Probe");
        Check(scene.ReadPresentationEvents().Single().Sequence > last[^1].Sequence, "重新启用不复用序号");
        scene.Cleanup(); Check(scene.ReadPresentationEvents().Count == 0, "清理释放观察历史");
    }
}
