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
        // 正式狼牙只响应战斗开场。用独立被动验证战中落格后的立即生效。
        File.WriteAllText(Path.Combine(data, "Card", "Presentation.json"),
            """
            [
                {"ID":"observer_entry","DisplayName":"入场检查","SizeShape":"1","Keywords":["Passive"],"ManaCost":{}},
                {"ID":"observer_response","DisplayName":"响应检查","SizeShape":"1","Keywords":["Response","FaShu"],"ManaCost":{"Jin":1}}
            ]
            """);
        File.WriteAllText(Path.Combine(data, "Card", "Lua", "observer_response.lua"), """
            return {
                ResponseTrigger="OnShieldExhausted",
                ResponseCondition=function(self,event) return event.Caster == self.m_Owner end,
                Apply=function(self,ctx) self.m_Owner:ChangeShield(2) end
            }
            """);
        File.WriteAllText(Path.Combine(data, "Card", "Lua", "observer_entry.lua"), """
            local card = setmetatable({}, { __index = CardBase })
            function card:OnPassiveActivated(event)
                AddNpcBuff(event, "Self", "Ci_Changed", 1, -1, 0)
            end
            return card
            """);
        File.WriteAllText(Path.Combine(data, "Modifier", "CombatModifierDefines", "Observer.json"),
            """[{"ID":"observer_fade","DisplayName":"减层检查","MaxStack":3,"ExpirePolicy":"StackBased","RemoveTriggerId":"OnProbeFade"}]""");
        WorldMgr.Initialize(48031, fixture.FullName);
        try
        {
            WorldMgr.Start();
            ManaUseAndPending();
            ContestsAndStraight();
            InvalidStateStreams();
            ResourceChanges();
            ShieldResponses();
            ModifierChanges();
            DamageAndPlacement();
            PassiveCardEntry();
            PassiveOwnership();
            BufferLifecycle();
            FailedTick();
            CardChanges();
            Reposition();
            ResponseCardUse();
            StatAura();
            ModifierCallbacks();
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
    private static CombatStage Scene(Npc a, Npc b, bool observe = true, bool keepOpening = false)
    {
        var scene = new CombatStage();
        scene.Init(48031, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 2000);
        scene.EnablePresentationRecording(observe);
        scene.PreStart(); scene.Start();
        if (!keepOpening) scene.DrainPresentationEvents();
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
            var scene = Scene(a, b, observe);
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                var target = scene.GetCombatants()[b.Id];
                // 只借武修模板的摆位。临阵磨枪每次出招会额外加 1 攻，这里单独验证指定的 +4。
                Script(owner.GetField().Single(card => card.IsMainCard()), "");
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
                if (observe)
                    Check(scene.ReadPresentationEvents().Any(fact => fact.Damage is { HpDamage: 13 } damage &&
                        damage.SourceCard?.Id == slash.Id && damage.TargetNpcId == b.Id),
                        "目标斩击抗性在伤害阶段将 15 调整为 13");
                Check(owner.GetHp() > 0 && target.GetHp() > 0, "双方仍可完成限时装备修正的到期检查");
                To(scene, 200);
                Check(slash.GetEquipData().GetValue("Attack", 0) == 8, "武器临时强化在第四轮结束时还原");
                if (observe)
                {
                    Read(8);
                    var changes = scene.ReadPresentationEvents().SelectMany(e => e.Changes)
                        .OfType<StageEquipmentChange>().Where(c => c.EquipmentId == slash.ParentCardId);
                    Check(changes.Select(c => (c.Before?.Attack, c.After?.Attack))
                        .SequenceEqual(new (int?, int?)[] { (8, 12), (12, 8) }), "强化与到期分别交付一次");
                    var aura = owner.GetField().Single(card => card.IsMainCard());
                    Script(aura, "calls=0, OnModifierStatEquipmentAttack=function(self,query) self.calls=self.calls+1 return 2 end");
                    var bound = projector.CopyNpc(owner).Cards.Where(c => c.EquipmentId == slash.ParentCardId).ToArray();
                    Check(bound.Length >= 2 && bound.All(c => c.Equipment == null) && Convert.ToInt64(aura.env["calls"]) == 0,
                        "装备攻击依赖动态脚本时明确不可用，所有绑定招式都不另跑一次光环");
                }
                else Check(scene.ReadPresentationEvents().Count == 0, "不记录时不生成装备变化");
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
                        var forms = shown.Cards.Where(card => card.EquipmentId == parent.Id).ToArray();
                        Check(forms.Length >= 2 && forms.All(c => c.Equipment?.Attack == expected),
                            "同一武器和绑定招式共用实际攻击");
                        var actual = slash.GetEquipData().GetValue("Attack", 0);
                        Check(parent.Equipment?.Attack == expected && actual == expected,
                            $"绑定装备的只读快照应提供 {expected}，实际为 {parent.Equipment?.Attack}，招式读取 {actual}");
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
        var full = events.First(e => e.Changes.Any(c => c is StageCardChange<StageCardPhase> phase &&
            phase.CardId == one.Id && phase.After == StageCardPhase.Fulling));
        Check(assigned[0].Sequence < full.Sequence, "真实充入在先，不能在飞抵前亮出充满阶段");
        var used = events.Single(e => e.Kind == StagePresentationKind.CardUsed);
        Check(used.Tick == 10 && assigned[0].Sequence < used.Sequence && used.CardUsed!.Before.Count == 1 && used.CardUsed.After.Count == 0, "同 Tick 分配后使用清空保留顺序");
        Check(one.LitCount == 0 && two.LitCount == 1, "最终点亮与中间记录独立");
        Check(events.Single(e => e.Kind == StagePresentationKind.PendingChanged).ActionId == used.ActionId, "使用与真实入槽关联");
        Check(!events.Any(e => e.Kind == StagePresentationKind.CardApplied), "只待发不提前生效");
        one.Owner.Backpack.PlaceMana(new(5, 0), ElementType.Huo);
        scene.DrainPresentationEvents();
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
    private static void InvalidStateStreams()
    {
        var a = NewNpc();
        var scene = Scene(a, NewNpc());
        var actor = scene.GetCombatants()[a.Id];
        var projector = new BattleSnapshotProjector();
        projector.CaptureInitial(scene);
        var snapshot = projector.CopyCombat(scene, a.Id, null, null, null);
        var initial = new BattlePresentationFrame(BattlePresentationFrame.CurrentSchemaVersion, "faults", 0, true, snapshot, [], 0, 0);
        scene.Tick();
        actor.ChangeShield(3);
        actor.ChangeShield(4);
        var events = scene.DrainPresentationEvents().Select((e, i) => e with { Sequence = i + 1 }).ToArray();
        var frame = initial with { Tick = 1, IsInitialization = false, Snapshot = projector.CopyCombat(scene, a.Id, null, null, null),
            FirstSequence = 1, LastSequence = 2, Events = events };
        var valid = new PresentationStateChecks();
        valid.Accept(initial);
        valid.Accept(frame);
        // 重新编号避免只测到序号断裂。漏记、重放和换序都必须由前值或终值对照检出。
        void Reject(params StagePresentationEvent[] mutated)
        {
            var checks = new PresentationStateChecks();
            checks.Accept(initial);
            try
            {
                checks.Accept(frame with { Events = mutated.Select((e, i) => e with { Sequence = i + 1 }).ToArray(),
                    LastSequence = mutated.Length });
            }
            catch (InvalidOperationException error) when (error.Message.Contains("STATE_DIFF session=faults tick=1") &&
                error.Message.Contains($"npc={actor.Id}") && error.Message.Contains("field=Shield"))
            {
                Check(true, "损坏的事件流已定位到首个异常资源");
                return;
            }
            Check(false, "未检出护盾变化丢失、重复或逆序");
        }
        Reject(events[1]);
        Reject(events[0], events[0], events[1]);
        Reject(events[1], events[0]);
        scene.Cleanup();
    }

    private static void ResourceChanges()
    {
        var a = NewNpc();
        a.Stats.AddModifier("MpMax", StatModifier.Override(10, "resource-probe"));
        var scene = Scene(a, NewNpc());
        var other = Scene(NewNpc(), NewNpc());
        var actor = scene.GetCombatants()[a.Id];
        var projector = new BattleSnapshotProjector();
        projector.CaptureInitial(scene);
        scene.Tick();
        other.Tick();
        Check(other.ReadPresentationEvents().Count == 0, "另一场空步没有上场的变化");
        actor.RecoverMP(10);
        actor.ChangeShield(0);
        actor.ChangeTarget(actor.GetTarget());
        Check(scene.ReadPresentationEvents().Count == 0, "回满、同目标和零盾不产生变化");

        using var records = new BattleRecordCollector(scene);
        records.Subscribe();
        actor.ReduceMP(2);
        actor.RecoverMP(5);
        actor.AddStatBuff("MpMax", 7, ModifierType.ClampMax, "cap");
        actor.CheckDefeated();
        actor.ChangeShield(4);
        actor.ChangeShield(-9);
        var frame = projector.TakeCombatFrame(scene, projector.CopyCombat(scene, a.Id, null, null, null), "resources");
        var json = System.Text.Json.JsonSerializer.Serialize(frame, BattleJson.Options);
        var copy = System.Text.Json.JsonSerializer.Deserialize<BattlePresentationFrame>(json, BattleJson.Options)!;
        var changes = copy.Events.SelectMany(e => e.Changes).OfType<StageValueChange>().ToArray();
        Check(copy.SchemaVersion == 3 && changes.Where(c => c.Field == "Mp").Select(c => (c.Before, c.After))
            .SequenceEqual(new (int?, int?)[] { (10, 8), (8, 10), (10, 7) }), "v3 往返保留回满和上限截断");
        Check(records.Records.Count(r => r.Name == "OnMPChanged") == 2, "只在正常扣蓝、回蓝各派发一次");
        actor.ChangeShield(1);
        Check(changes.Where(c => c.Field == "Shield").Select(c => c.After).SequenceEqual(new int?[] { 4, 0 }) &&
            frame.Events.SelectMany(e => e.Changes).OfType<StageValueChange>().Last().After == 0,
            "获得和消耗互不抵消，后续改值不影响已交付帧");
        Check(other.ReadPresentationEvents().Count == 0, "两场交错写入互不影响");
        scene.Cleanup();
        other.Cleanup();
    }

    private static void ShieldResponses()
    {
        var a = NewNpc();
        var b = NewNpc();
        var source = Place(b, "bp_attack", 1, 0);
        var method = Place(a, "Ling_SuiYuHuiLing", 1, 0);
        var item = Place(a, "card_item_ni_lin", 2, 0);
        a.Stats.AddModifier("HpMax", StatModifier.Override(5, "hp-probe"));
        a.Stats.AddModifier("MpMax", StatModifier.Override(10, "mp-probe"));
        var scene = Scene(a, b, keepOpening: true);
        var actor = scene.GetCombatants()[a.Id];
        var attack = Card(scene, b, source);
        actor.ChangeShield(4);
        actor.ReduceMP(1);
        var projector = new BattleSnapshotProjector();
        projector.CaptureInitial(scene);
        BattlePresentationFrame Frame() => projector.TakeCombatFrame(scene,
            projector.CopyCombat(scene, a.Id, null, null, null), "shield");
        var player = new BattlePresentationPlayer();
        player.Submit(Frame());
        scene.Tick();
        actor.AddDamage(new DamageInfo(attack.Owner, attack, actor, 9));
        actor.AddDamage(new DamageInfo(attack.Owner, attack, actor, 1));
        actor.DealDamage();
        actor.DealFieldChange();
        var action = Frame();
        var facts = action.Events;
        var hits = facts.Where(f => f.Damage != null).ToArray();
        Check(hits.Length == 2 && hits[0].Damage is { HpBefore: 5, HpAfter: 0, ShieldAbsorbed: 4 } &&
            hits[1].Damage is { HpBefore: > 0, HpDamage: 1 }, "同卡两击独立，先归零恢复再受第二击");
        var mp = facts.Single(f => f.Changes.Any(c => c is StageValueChange { Field: "Mp", Before: 9, After: 10 }));
        var wound = facts.Single(f => f.CardAdded != null);
        var restored = facts.Single(f => f.Changes.Any(c => c is StageValueChange { Field: "Shield", Before: 0, After: 4 }));
        Check(mp.CauseSequence == hits[0].Sequence && restored.CauseSequence == wound.Sequence &&
            mp.Sequence < hits[1].Sequence && hits[1].Sequence < wound.Sequence &&
            facts.Single(e => e.Applied != null && e.Card!.Id == method.Id).EffectId == mp.EffectId &&
            facts.Single(e => e.Applied != null && e.Card!.Id == item.Id).EffectId == restored.EffectId,
            "碎玉回灵诀和逆鳞归属执行卡，分别跟随破盾和实际落格");
        static bool ShieldCycle(IEnumerable<StagePresentationEvent> stream) =>
            stream.SelectMany(f => f.Changes).OfType<StageValueChange>().Where(c => c.Field == "Shield")
                .Select(c => (c.Before, c.After)).SequenceEqual(new (int?, int?)[] { (4, 0), (0, 4) });
        var withoutShield = facts.Select(f => f == restored || f == hits[0] ? f with { Changes = [] } : f);
        Check(actor.ShieldValue == 4 && ShieldCycle(facts) && !ShieldCycle(withoutShield),
            "移除两笔盾值、保留命中和相同终态时，过程检查仍然能发现差异");
        var shown = new Dictionary<long, NpcSnapshot>();
        player.CueApplied += c => shown.Add(c.Event.Sequence, player.DisplaySnapshot.Participants.Single(n => n.Id == a.Id));
        player.Submit(action);
        player.Update(10);
        Check(player.IsIdle && player.Diagnostic == null && shown[hits[0].Sequence] is { Hp: 0, Shield: 0, Mp: 9 } &&
            shown[mp.Sequence] is { Shield: 0, Mp: 10 } && shown[wound.Sequence].Shield == 0 &&
            shown[wound.Sequence].Cards.Any(c => c.Id == wound.Card!.Id) && shown[restored.Sequence].Shield == 4,
            "大步跨过整条真实响应链，破盾、回灵、伤口落格、逆鳞回盾依次可见");
        Check(facts.Zip(facts.Skip(1)).All(p => p.First.Sequence + 1 == p.Second.Sequence) &&
            facts.All(f => f.CauseSequence == null || f.CauseSequence < f.Sequence), "前因在先，所有记录连续");
        scene.Cleanup();
    }

    private static void ModifierChanges()
    {
        var a = NewNpc();
        var scene = Scene(a, NewNpc());
        var actor = scene.GetCombatants()[a.Id];
        scene.Tick();
        void Add(int rounds)
        {
            var ctx = new APIContext { Scene = scene, Caster = actor };
            ctx.Set("Domain", "Self");
            ctx.Set("BuffId", "Ci_Changed");
            ctx.Set("Stacks", 3);
            ctx.Set("DurationRounds", rounds);
            StageBaseFunc.AddNpcBuff(ctx);
        }

        Add(1);
        Add(2);
        var pair = actor.GetAllModifiers().Where(m => m.DefineId == "Ci_Changed").ToArray();
        Check(pair.Length == 2 && pair[0].ObservationId != pair[1].ObservationId, "不同轮数的同名状态分别登记");
        pair[0].CurrentStack = 2;
        pair[0].CurrentStack = 2;
        pair[0].Consume();
        actor.ModifierTick();
        actor.AddModifier("Zhan_Changed", -4, 3);
        var signed = actor.GetAllModifiers().Single(m => m.DefineId == "Zhan_Changed");
        signed.Tick();
        signed.RemainingTime = 3;
        To(scene, 50);
        var changes = scene.DrainPresentationEvents().SelectMany(e => e.Changes).OfType<StageBuffChange>().ToArray();
        var first = changes.Where(c => (c.Before ?? c.After)!.ObservationId == pair[0].ObservationId).ToArray();
        Check(first.Length == 3 && first[0].After?.Stacks == 3 && first[1].After?.Stacks == 2 && first[2].After == null,
            "同层无重复，消费和物理移除只消失一次");
        Check(changes.Any(c => c.Before?.RemainingRounds == 2 && c.After?.RemainingRounds == 1) &&
            changes.Any(c => c.Before?.RemainingTime == 2 && c.After is { RemainingTime: 3, Stacks: -4 }) &&
            changes.Count(c => c.Before?.ObservationId == signed.ObservationId && c.After == null) == 1,
            "换轮、负层数刷新和计时到期均有独立变化");
        scene.Cleanup();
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
        Check(initial[0].Changes.Single() is StageValueChange { Field: "Shield", Before: 7, After: 3 } &&
            initial[1].Changes.Single() is StageValueChange { Field: "Shield", Before: 3, After: 0 },
            "扣盾与扣血随同一笔命中，不产生第二笔扣盾");
        Check(initial.All(e => e.Damage!.SourceNpcId == null && e.Damage.SourceCard == null), "无来源伤害合法");
        using var log = new BattleRecordCollector(scene);
        log.Subscribe();
        target.ApplyHeal(20);
        target.ApplyHeal(20);
        Check(log.Records.Count(r => r.Name == "OnHeal") == 1 &&
            scene.DrainPresentationEvents().Single(e => e.Changes.Count > 0).Changes.Single() is
                StageValueChange { Field: "Hp", Before: 18, After: 20 }, "实际治疗只交付一次，满血不触发");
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
        var resolved = scene.DrainPresentationEvents();
        var wound = resolved.Single(e => e.CardAdded != null);
        Check(log.Records.Count(r => r.Name == "OnHeal") == 1, "系统恢复不冒充治疗");
        var recovery = resolved.Single(e => e.Changes.Any(c => c is StageValueChange { Field: "Hp", Before: -5 }));
        Check(recovery.CauseSequence == lethal.Sequence && wound.CauseSequence == lethal.Sequence &&
            lethal.Sequence < recovery.Sequence && recovery.Sequence < wound.Sequence &&
            wound.Changes.Single() is StageValueChange { Field: "Sp" } sp && sp.After == target.GetSp(),
            "系统回血和延迟伤口均关联本次扣血，入包才改变 SP");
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
        var card = StageCard.CreateFromData(CardMgr.Instance.InstantiateFromDefine("observer_entry"));
        owner.AddStageCard(card);
        Check(scene.ReadPresentationEvents().Count == 0, "新被动卡请求时既不提前生效也不提前入包");
        owner.DealFieldChange();
        var events = scene.DrainPresentationEvents();
        var applied = events.Single(e => e.Applied != null && e.Card!.Id == card.Id);
        var added = events.Single(e => e.CardAdded != null && e.Card!.Id == card.Id);
        Check(added.Sequence < applied.Sequence && applied.Tick == 1 && added.Tick == 1 && !added.IsInitialization,
            "战中新被动卡先落格，Start 引发的实际生效排在它之后");
        Check(applied.Card!.Phase == StageCardPhase.Active && BattlePresentationState.Copy(applied.Card, 0).Phase == "Active",
            "新增被动卡在生效时展示实际的 Active 阶段");
        Check(applied.NpcId == owner.Id && added.NpcId == owner.Id && applied.Card!.DefineId == "observer_entry" && applied.Applied!.IsPassive,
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
        Script(one, "Probe=function(self,ctx) self.m_Owner:ChangeShield(2); self.m_Owner:RecoverHP(1); self.m_Owner:AddModifier('Ci_Changed', 1, -1) end");
        one.CallLua("Probe", new APIContext { Caster = two.Owner, SourceCard = two, Scene = scene });
        var effects = scene.DrainPresentationEvents();
        var passive = effects.Single(e => e.Applied != null);
        Check(effects.Single(e => e.Changes.Any(change => change is StageBuffChange)).EffectId == passive.EffectId,
            "同一卡组合加盾、治疗和加状态，共用一次生效来源");
        Check(passive.Kind == StagePresentationKind.CardApplied && passive.NpcId == one.Owner.Id && passive.Card!.Id == one.Id && passive.Applied!.IsPassive, "多动作一次生效，归属执行卡而非 ctx.SourceCard");
        Script(two, "Probe=function(self,ctx) self.m_Owner:ChangeShield(3) end");
        Script(one, "Probe=function(self,ctx) self.m_Owner:ChangeShield(1); self.other:CallLua('Probe',ctx); self.m_Owner:RecoverHP(1) end");
        one.env["other"] = two; one.CallLua("Probe");
        var nested = scene.DrainPresentationEvents().Where(e => e.Applied != null).ToList();
        Check(nested.Count == 2 && nested.Select(e => e.Card!.Id).Distinct().Count() == 2 && nested.Select(e => e.EffectId).Distinct().Count() == 2, "嵌套两张同名卡各自一次独立生效");
        // 关键词路径独立于卡自身 Hook；直接实体动作也被标记。
        KeywordMgr.Instance.RegisterKeyword(new() { ID = "PresentationProbe", Script = "PresentationCoreChecks.cs" },
            (LuaTable)_lua.DoString("return {Probe=function(card,ctx) card.Owner.Backpack:AddHaste(2) end}")[0]);
        one.AddKeyword("PresentationProbe"); Script(one, "Probe=function(self,ctx) end"); one.CallLua("Probe");
        var keyword = scene.DrainPresentationEvents().Single(e => e.Applied != null);
        Check(keyword.Applied!.Origin == "Keyword:PresentationProbe:Probe", "关键词实际提交被观察");
        Script(one, "Probe=function(self,ctx) self.m_Owner:GetTarget():AddDamage(self.damage) end");
        one.RemoveKeyword("PresentationProbe");
        one.env["damage"] = new DamageInfo(one.Owner, one, two.Owner, two.Owner.GetHp() + 3);
        one.CallLua("Probe");
        var queued = scene.DrainPresentationEvents().Single(e => e.Applied != null);
        Check(queued.Applied!.IsPassive, "有效被动伤害请求计为一次生效");
        two.Owner.DealDamage(); two.Owner.DealFieldChange();
        var delayed = scene.DrainPresentationEvents();
        Check(delayed.Single(e => e.Damage != null).EffectId == queued.EffectId && delayed.Single(e => e.CardAdded != null).EffectId == queued.EffectId, "被动延迟伤害及伤口入包保留原生效ID");
        Script(one, "OnPassiveTick=function(self,ctx) self.m_Owner:ChangeShield(1) end");
        To(scene, 1);
        Check(scene.DrainPresentationEvents().Count(e => e.Card?.Id == one.Id && e.Applied?.Origin == "OnPassiveTick") == 1, "真实 Tick 直接被动回调覆盖");
        var triggerBuff = CardModifier.StatBuff("presentation-trigger", "AmountMaxAdd", 1);
        triggerBuff.ExpirePolicy = ExpirePolicy.TriggerBased; triggerBuff.RemoveTriggerId = "OnProbe";
        one.AddCardBuff(triggerBuff);
        scene.TriggerEvent("OnProbe", new APIContext { Caster = one.Owner, SourceCard = one, Scene = scene });
        Check(scene.DrainPresentationEvents().Single(e => e.Applied != null).Applied!.Origin == "CardBuffTrigger:OnProbe", "卡直接事件回调有实际效果时归属卡实例");
        scene.Cleanup();
    }
    private static void FailedTick()
    {
        var a = NewNpc();
        Place(a, "bp_attack", 2, 0);
        var scene = Scene(a, NewNpc());
        var pack = scene.GetCombatants()[a.Id].Backpack;
        pack.PlaceMana(new(1, 0), ElementType.Jin);
        var error = new InvalidOperationException("观察器故障注入");
        pack.ManaTargetDistance = (_, _) => throw error;
        var committed = new List<int>();
        try
        {
            scene.RunToEnd(() =>
            {
                committed.Add(scene.CurrentTick);
                scene.DrainPresentationEvents();
            });
            throw new InvalidOperationException("扫描没有触发故障注入");
        }
        catch (InvalidOperationException failure) when (ReferenceEquals(error, failure))
        {
            Check(scene.CurrentTick == 10 && committed.SequenceEqual(Enumerable.Range(0, 10)) &&
                !scene.PresentationRecordingEnabled && scene.ReadPresentationEvents().Count == 0,
                "失败步不回调，保留完整步并清理未交付事件");
        }
    }

    private static void CardChanges()
    {
        var a = NewNpc();
        var source = Place(a, "bp_soul_reserve_pair", 2, 0);
        var scene = Scene(a, NewNpc());
        var card = Card(scene, a, source);
        int empty = 0;
        var listener = new DelegateEventListener((_, _, args) =>
        {
            if (args is APIContext ctx && ReferenceEquals(ctx.Scene, scene) && ctx.SourceCard == card) empty++;
        });
        EventMgr.Instance.RegisterEvent("AmmoProbe", "OnAmmoExhausted", ScopeKey.Global, listener);
        Light(card);
        Check(card.Freeze() && !card.Freeze() && card.CurrentAmount == 3, "冻结只成功一次，开场为满弹");
        card.ConsumeAmount(4);
        card.ConsumeAmount();
        Check(card.RefillAmount(2) == 2 && card.RefillAmount(0) == 0, "耗尽后按实际数量回填");
        To(scene, 10);
        EventMgr.Instance.RemoveEvent("OnAmmoExhausted", ScopeKey.Global, listener);
        var changes = scene.DrainPresentationEvents().SelectMany(e => e.Changes).OfType<StageCardChange>()
            .Where(c => c.CardId == card.Id).ToArray();
        Check(card.UseCount == 0 && card.ApplyCount == 0 && !card.IsFrozen &&
            changes.OfType<StageCardChange<bool>>().Select(c => c.After).SequenceEqual([true, false]),
            "末格只解冻一次，当次不发动");
        Check(changes.OfType<StageCardChange<int?>>().Where(c => c.Field == "CurrentAmount")
            .Select(c => (c.Before, c.After)).SequenceEqual(new (int?, int?)[] { (3, 0), (0, 2) }) &&
            empty == 1, $"余弹真实前后值和耗尽通知都不重复，收到 {empty} 次耗尽");
        var extra = CardModifier.StatBuff("capacity", "AmountMaxAdd", 2);
        card.AddCardBuff(extra);
        Check(card.ReadAmmoCapacity() == 5 && card.GetAmountMax() == 5 && card.CurrentAmount == 2,
            "卡牌局部修正同时影响真实弹药上限和显示，不凭空补发弹药");
        card.RemoveCardBuff(extra.Id);
        var limits = scene.DrainPresentationEvents().SelectMany(e => e.Changes)
            .OfType<StageCardChange<int?>>().Where(c => c.Field == "AmmoCapacity");
        Check(limits.Select(c => (c.Before, c.After)).SequenceEqual(new (int?, int?)[] { (3, 5), (5, 3) }),
            "同一实例的弹药上限加成与移除各记录一次");
        var strip = new APIContext { Scene = scene, Caster = card.Owner, SourceCard = card };
        strip.Set("Domain", "Self");
        strip.Set("Element", "Jin");
        strip.Set("Amount", 1);
        StageBaseFunc.StripCardMana(strip);
        Check(card.LitCount == 1 && card.TryChargeMana(ElementType.Jin) && !card.TryChargeMana(ElementType.Jin),
            "剥离一枚后可直接补回，已满不能再充");
        var charged = scene.DrainPresentationEvents();
        var supply = charged.SelectMany(e => e.Changes).OfType<StageCardChange<IReadOnlyList<string>>>().ToArray();
        Check(supply.Select(c => (c.Before.Count, c.After.Count)).SequenceEqual([(2, 1), (1, 2)]) &&
            charged.All(e => e.ManaAssigned == null), "无源供能不复制飞行，不重复扣除");
        scene.Cleanup();
    }

    private static void Reposition()
    {
        var a = NewNpc();
        var one = Place(a, "bp_focus", 1, 0);
        var other = Place(a, "bp_focus", 4, 0);
        var scene = Scene(a, NewNpc());
        var card = Card(scene, a, one);
        var actor = card.Owner;
        scene.Tick();
        var first = actor.Backpack.GetCardPosition(one.Id)!.Value;
        var second = actor.Backpack.GetCardPosition(other.Id);
        Check(actor.SlideStageCard(card, StageCardSlideType.Down) &&
            !actor.SlideStageCard(card, StageCardSlideType.Down), "滑到最下端，重复请求无合法落点");
        var move = scene.DrainPresentationEvents().SelectMany(e => e.Changes).OfType<StageCardChange<StageCardPosition>>().Single();
        Check(move.CardId == one.Id && move.Before.Center == new PresentationCell(first.X - 1, first.Y - 1) &&
            move.After.Center.Y == 4 && move.Before.Rotation == move.After.Rotation &&
            actor.Backpack.GetCardPosition(other.Id) == second, "只记录移动实例的最终位置和原朝向，另一同名牌未动");
        int sp = actor.GetSp();
        Check(actor.TryRecall(card) && !actor.TryRecall(card) &&
            actor.TryDeploy(card, first) && !actor.TryDeploy(card, first), "同一步召回再部署，失败请求不改变状态");
        var actions = scene.DrainPresentationEvents().Where(e => e.CardAdded != null || e.LeavesBackpack).ToArray();
        Check(actions.Length == 2 && actions[0].LeavesBackpack && actions[0].Card?.Center == move.After.Center &&
            actions[1].CardAdded != null && actions[1].Card?.Center == move.Before.Center &&
            actions.All(e => e.Card!.Id == one.Id) &&
            actions.SelectMany(e => e.Changes).OfType<StageValueChange>().Select(v => v.After)
                .SequenceEqual(new int?[] { sp - 1, sp }), "同一实例先释放占格，再按真实摆位回到场上");
        scene.Cleanup();
    }

    private static void ResponseCardUse()
    {
        var a = NewNpc();
        var source = Place(a, "observer_response", 1, 0);
        var scene = Scene(a, NewNpc());
        var card = Card(scene, a, source);
        var owner = card.Owner;
        scene.Tick();
        Light(card);
        owner.ChangeShield(1);
        scene.DrainPresentationEvents();
        owner.ChangeShield(-1);
        var facts = scene.DrainPresentationEvents();
        var used = facts.Single(f => f.CardUsed != null);
        var applied = facts.Single(f => f.Applied != null);
        Check(card.UseCount == 1 && card.ApplyCount == 1 && owner.ShieldValue == 2 &&
            used.Card is { UseCount: 1, ApplyCount: 0 } && applied.Card is { UseCount: 1, ApplyCount: 1 } &&
            used.ActionId == applied.ActionId && facts.SelectMany(f => f.Changes).OfType<StageCardChange<int?>>()
                .Single(c => c.Field == "ApplyCount") is { Before: 0, After: 1 }, "事件发动同一次支付和生效只计一次");
        scene.Cleanup();
    }

    private static void StatAura()
    {
        var a = NewNpc();
        var ring = Place(a, "card_item_chu_ling_jie", 2, 0);
        var scene = Scene(a, NewNpc());
        var card = Card(scene, a, ring);
        var actor = card.Owner;
        var projector = new BattleSnapshotProjector();
        projector.CaptureInitial(scene);
        Check(actor.GetMp() == 35 && projector.CopyNpc(actor).MpMax == 35, "真实储灵戒使开场 MP 上限从 30 提到 35");
        // 记录读取次数。光环只在正式求值运行，反复读面板不能再次执行脚本。
        Script(card, "calls=0, OnModifierStatMpMax=function(self, who) self.calls=self.calls+1 return 5 end");
        actor.CheckDefeated();
        long calls = Convert.ToInt64(card.env["calls"]);
        for (int repeat = 0; repeat < 10; repeat++)
            Check(projector.CopyNpc(actor).MpMax == 35, "快照保留已求出的光环贡献");
        Check(calls > 0 && Convert.ToInt64(card.env["calls"]) == calls, "重复观察没有额外执行光环");
        scene.DrainPresentationEvents();
        Check(actor.TryRecall(card), "撤下储灵戒");
        var values = scene.DrainPresentationEvents().SelectMany(e => e.Changes).OfType<StageValueChange>().ToArray();
        Check(values.Any(c => c is { Field: "MpMax", Before: 35, After: 30 }) &&
            values.Any(c => c is { Field: "Mp", Before: 35, After: 30 }) &&
            projector.CopyNpc(actor) is { Mp: 30, MpMax: 30 }, "上限恢复时按实际值截断资源");
        scene.Cleanup();
    }

    private static void ModifierCallbacks()
    {
        var a = NewNpc();
        var scene = Scene(a, NewNpc());
        var actor = scene.GetCombatants()[a.Id];
        scene.Tick();
        actor.AddModifier("Ci_Changed", 1);
        var first = actor.GetAllModifiers().Single(m => m.DefineId == "Ci_Changed");
        first.env = (LuaTable)_lua.DoString("""
            return { OnRemove=function(self,ctx) self.m_Owner:AddModifier("Ci_Changed", 2, -1) end }
            """)[0];
        first.env["m_Owner"] = actor;
        first.ScanLuaHooks();
        actor.RemoveModifier("Ci_Changed");
        var second = actor.GetAllModifiers().Single(m => m.DefineId == "Ci_Changed");
        StageBuffChange[] Drain() => scene.DrainPresentationEvents().SelectMany(e => e.Changes).OfType<StageBuffChange>().ToArray();
        var rebuilt = Drain();
        Check(first.ObservationId != second.ObservationId && rebuilt.Length == 3 &&
            rebuilt[1].Before?.ObservationId == first.ObservationId && rebuilt[1].After == null &&
            rebuilt[2].After?.ObservationId == second.ObservationId && rebuilt[2].After?.Stacks == 2,
            "先失效再执行移除回调，重建的同名实例保留新身份");
        actor.AddModifier("observer_fade", 2);
        actor.AddModifier("observer_fade", 2);
        actor.AddModifier("observer_fade", 2);
        scene.TriggerEvent("OnProbeFade", new APIContext { Scene = scene, Caster = actor });
        Check(Drain().Select(c => c.After?.Stacks).SequenceEqual(new int?[] { 2, 3, 2 }),
            "叠层按上限截断，已满无变化，再由触发器减一层");
        const string fire = "Element_Buff_Huo";
        actor.AddModifier("ElementImmunity_" + fire);
        actor.AddModifier(fire, 2);
        Check(Drain() is [{ Before: null, After.Stacks: 1 }, { Before.Stacks: 1, After: null }] &&
            actor.GetAllModifiers().All(m => m.DefineId != fire), "免疫拦下整笔，只有免疫状态出现和消失");
        actor.AddModifier(fire, 2);
        actor.AddModifier(fire);
        var ctx = new APIContext { Scene = scene, Caster = actor };
        ctx.Set("Domain", "Self");
        ctx.Set("Element", "Huo");
        ctx.Set("Count", 1);
        StageBaseFunc.RemoveElementBuff(ctx);
        Check(Drain().Select(c => c.After?.Stacks).SequenceEqual(new int?[] { 2, 3, 2 }), "五行叠层与祛灵逐次交付");
        foreach (int threshold in new[] { 5, 3, 4 })
        {
            ctx.Set("Amount", threshold);
            CombatBaseFunc.AddShieldCharge(ctx);
        }
        Check(Drain().Select(c => c.After?.Stacks).SequenceEqual(new int?[] { 5, 3 }), "护盾阈值只记录真正降低的那一次");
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
        Check(scene.ReadPresentationEvents().First().Sequence > last[^1].Sequence, "重新启用不复用序号");
        scene.Cleanup(); Check(scene.ReadPresentationEvents().Count == 0, "清理释放观察历史");
    }
}
