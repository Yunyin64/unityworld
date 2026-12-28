using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Data;

namespace UnityWorld.Tests
{
    /// <summary>逐 Tick 驱动真实场景、JSON 和 Lua 的行为断言。</summary>
    public static partial class BackpackCombatTests
    {
        private static int _count;
        private static void Check(bool condition, string message)
        {
            _count++;
            if (!condition) throw new InvalidOperationException("扫描战斗断言失败：" + message);
        }
        private static Npc Npc(int width = 6, int height = 5, int draw = 0,
            BackpackScanMode mode = BackpackScanMode.TopDown, BackpackCell mainCell = default)
        {
            var npc = BackpackModelTests.CreateNpc(width, height, mode: mode, mainCell: mainCell);
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(draw, "scan-test"));
            npc.Stats.SetBase("AffinityJin", 100);
            foreach (var name in new[] { "Mu", "Shui", "Huo", "Tu" }) npc.Stats.SetBase("Affinity" + name, 0);
            return npc;
        }
        private static Card Place(Npc npc, string def, int x, int y) => BackpackModelTests.Place(npc, def, x, y);
        private static CombatStage Scene(Npc a, Npc b, int max = 200, bool reverse = false, int seed = 4567)
        {
            var scene = new CombatStage();
            var entries = new[] { (a, CombatTeam.TeamA), (b, CombatTeam.TeamB) };
            scene.Init(seed, reverse ? entries.Reverse() : entries, max);
            scene.PreStart(); scene.Start();
            return scene;
        }
        private static void To(CombatStage scene, int tick)
        {
            while (!scene.IsFinished && scene.CurrentTick < tick) scene.Tick();
        }
        private static StageCard Card(CombatStage scene, Npc owner, Card source) => scene.GetCombatants()[owner.Id].GetField().Single(c => c.Id == source.Id);
        private static void Light(StageNpc npc, StageCard card, int count = -1)
        {
            if (count < 0) count = card.GetSize();
            for (int i = 0; i < count; i++)
            {
                // 预充灵元使用尾部空格，保留行序用例要扫描的前排资源格。
                var cell = npc.Backpack.EmptyCells()[^1];
                npc.Backpack.PlaceMana(cell, ElementType.Jin);
                Check(npc.Backpack.TryAssign(cell, card), "布置点亮状态");
            }
        }

        public static void Run()
        {
            _count = 0;
            ResponseManaAndRecall();
            PassiveLifecycle();
            RowOrder();
            ColumnOrder();
            RingQuota();
            DrawAndCarry();
            DustSupply(3, [3, 3, 3], enabled: false);
            DustSupply(3, [3, 0, 3]);
            DustSupply(4, [3, 1, 3]);
            DustSupply(6, [3, 3, 3]);
            DustUnderCards();
            SlotsAndTimeline();
            DeploymentLanding();
            ExplorationActions();
            RecallCards();
            RecallThenDeploy(canFit: true);
            RecallThenDeploy(canFit: false);
            RepeatedReserveTransitions();
            ReserveTransitions();
            using (var lua = new NLua.Lua())
            {
                lua["API"] = APIMgr.Instance;
                var dataDir = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
                lua.DoString(File.ReadAllText(Path.Combine(dataDir, "LuaScripts", "StageCard_Action.lua")));
                VerifyDeploySelection(lua);
            }
            VerifyReserveSelection();
            Wounds();
            FullBattles();
            CombatManaRuleTests.Run();
            Console.WriteLine($"BACKPACK_COMBAT_TESTS_OK assertions={_count}");
        }

        private static void ResponseManaAndRecall()
        {
            var npc = Npc();
            var first = Place(npc, "bp_focus", 1, 0);
            var second = Place(npc, "bp_focus", 2, 0);
            second.BaseData.ManaCost = new() { [ElementType.None] = 1 };
            var scene = Scene(npc, Npc());
            var card = Card(scene, npc, first);
            var other = Card(scene, npc, second);
            var owner = card.Owner;
            owner.Backpack.ManaDustEnabled = true;
            var position = owner.Backpack.GetCardPosition(card.Id)!.Value;
            int sp = owner.GetSp();
            // 只替换局内测试实例，复用凝神护体的真实 Lua 和普通装配入口。
            CardMgr.Instance.KeywordSystem.Initialize(card, ["Response", "FaShu"]);
            card.env["ResponseTrigger"] = "OnShieldExhausted";
            card.CallMainKeyword("OnCardPreStart", new APIContext { SourceCard = card, Caster = owner, Scene = scene });
            var source = new BackpackCell(3, 0);
            Check(owner.Backpack.PlaceMana(source, ElementType.Jin) &&
                owner.Backpack.AssignManaAt(source, owner.GetField()) == card && owner.Backpack.HasManaDust(source),
                "响应指定金优先于近处通用，原格留下软尘");
            Check(!card.TryChargeMana(ElementType.Jin) && other.LitCount == 0 && !card.HasScanOpportunity,
                "满灵不能超收，不提供末格入口");
            To(scene, 50);
            Check(card.LitCount == 1 && card.UseCount == 0 && owner.GetSp() == sp, "换轮保留满灵与占格");
            Check(card.StripAssignedMana(1, ElementType.Jin) == 1 && !card.HasActivationResources() &&
                card.TryChargeMana(ElementType.Jin), "剥离恢复真实缺口");
            Check(owner.TryRecall(card) && card.LitCount == 0 && owner.GetSp() == sp - 1, "召回清空待命并归还 SP");
            owner.ChangeShield(1);
            owner.ChangeShield(-1);
            Check(owner.TryDeploy(card, position) && card.LitCount == 0 && card.UseCount == 0 && owner.GetSp() == sp,
                "候补不响应，部署不带入旧蓄灵");
            scene.Cleanup();
        }

        private static void PassiveLifecycle()
        {
            var a = Npc(); var b = Npc(8, 3); var scene = Scene(a, b);
            var owner = scene.GetCombatants()[a.Id];
            var card = owner.GetField()[0];
            using var lua = new NLua.Lua();
            card.env = (NLua.LuaTable)lua.DoString("""
                return {
                    OnPassiveTick=function(self,ctx) self.ticks=(self.ticks or 0)+1 end,
                    OnTick=function(self,ctx) self.sceneTicks=(self.sceneTicks or 0)+1 end,
                    Tick=function(self,ctx) self.genericTick=true end
                }
                """)[0];
            card.ScanLuaHooks();
            var keyword = (NLua.LuaTable)lua.DoString("return {OnTick=function(card,ctx) card.env.keywordTicks=(card.env.keywordTicks or 0)+1 end}")[0];
            KeywordMgr.Instance.RegisterKeyword(new() { ID = "BackpackPassiveTest", Script = "BackpackCombatTests.cs" }, keyword);
            card.AddKeyword("BackpackPassiveTest");
            owner.AddModifier("Affinity_Jin_Up");
            var modifier = owner.GetAllModifiers().Single(mod => mod.DefineId == "Affinity_Jin_Up");
            modifier.env = (NLua.LuaTable)lua.DoString("return {OnTick=function(self,ctx) self.ticks=(self.ticks or 0)+1 end}")[0];
            modifier.ScanLuaHooks();

            var ticks = new List<int>();
            var listener = new DelegateEventListener((_, _, args) =>
            {
                if (args is APIContext ctx && ctx.Scene == scene && ctx.Caster == null)
                    ticks.Add(ctx.GetValue("Tick", 0));
            });
            EventMgr.Instance.RegisterEvent("backpack-scene-tick", "OnTick", ScopeKey.Global, listener);
            try
            {
                To(scene, 3);
                Check(ticks.SequenceEqual([1, 2, 3]) && Convert.ToInt32(card.env["sceneTicks"]) == 3,
                    "每个战斗 Tick 向 C# 和卡自身各派发一次公开 OnTick");
                Check(Convert.ToInt32(card.env["ticks"]) == 3 && Convert.ToInt32(card.env["keywordTicks"]) == 3 &&
                    Convert.ToInt32(modifier.env["ticks"]) == 3, "被动、关键词和 Modifier 的局部 Tick 各执行一次");
                Check(card.env["genericTick"] == null && card.CheckPhase(StageCardPhase.Active) && card.UseCount == 0, "被动卡不走旧Tick和主动出手流程");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnTick", ScopeKey.Global, listener);
                scene.Cleanup();
            }
        }

        private static void RowOrder()
        {
            // A/B 缺灵，C 满：前面缺灵不能占机会。
            var a = Npc(); var b = Npc(8, 3);
            var ca = Place(a, "bp_focus", 1, 0); var cb = Place(a, "bp_focus", 2, 0); var cc = Place(a, "bp_focus", 3, 0);
            var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            Light(npc, Card(scene, a, cc));
            To(scene, 9); Check(npc.ShieldValue == 0, "不足10Tick不扫描");
            To(scene, 10);
            Check(Card(scene, a, ca).UseCount == 0 && Card(scene, a, cb).UseCount == 0 && Card(scene, a, cc).UseCount == 1, "连续缺灵保留机会给右侧");
            Check(npc.ShieldValue == 2, "无拼点一次Apply");
            scene.Cleanup();

            // 只有拼点卡竞争同批机会。A 缺灵、B/C 满，B 使用，C 保持点亮。
            a = Npc();
            ca = Place(a, "bp_attack", 1, 0);
            cb = Place(a, "bp_attack", 2, 0);
            cc = Place(a, "bp_attack", 3, 0);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            Light(npc, Card(scene, a, cb)); Light(npc, Card(scene, a, cc));
            To(scene, 10);
            Check(Card(scene, a, cb).UseCount == 1 && Card(scene, a, cc).UseCount == 0 && Card(scene, a, cc).LitCount == 1, "左缺灵、右先满者使用，后满者保留");
            scene.Cleanup();

            // 左灵元先点亮右卡；本行机会用完仍继续扫描右灵元。
            a = Npc(); b = Npc(8, 3); ca = Place(a, "bp_focus", 2, 0); cb = Place(a, "bp_focus", 4, 0);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.Backpack.ManaDustEnabled = true;
            npc.Backpack.PlaceMana(new(1, 0), ElementType.Jin);
            npc.Backpack.PlaceMana(new(5, 0), ElementType.Jin);
            To(scene, 10);
            Check(Card(scene, a, ca).UseCount == 1 && Card(scene, a, cb).UseCount == 0, "左灵元先供右卡");
            Check(Card(scene, a, cb).LitCount == 1 && npc.Backpack.Mana.Values.All(e => e.Equals(ElementType.Dust)), "机会用完继续分配右灵元");
            To(scene, 50); Check(Card(scene, a, cb).UseCount == 0, "迟到补满本轮不追补");
            To(scene, 60); Check(Card(scene, a, cb).UseCount == 1, "下一轮再次扫完整才使用");
            scene.Cleanup();

            // 跨行卡最后一格才可用；旧关键词/Ready/CD 不能提前发动。
            a = Npc(); b = Npc(8, 3); ca = BackpackModelTests.Place(a, "bp_charge", 2, 1, BackpackRotation.Clockwise60);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id]; var active = Card(scene, a, ca);
            Light(npc, active);
            To(scene, 29); Check(active.UseCount == 0 && npc.PendingSlot == null, "点亮后等待扫描最后一格才发动");
            To(scene, 30); Check(active.UseCount == 1 && npc.PendingSlot?.SourceCard == active, "多行卡最后格入槽");
            To(scene, 50); Check(active.ApplyCount == 1, "旧关键词不覆盖入槽阶段，不重复Apply");
            active.Apply(); Check(active.ApplyCount == 1, "结算后重复Apply无效果");
            scene.Cleanup();

            // 同行三格卡：夹在首格与末格之间的灵元必须先参与点亮。
            a = Npc(); b = Npc(8, 3);
            var horizontal = a.GainCard("bp_charge");
            horizontal.BaseData.Shape = [new(0, 0), new(2, 0), new(3, 0)];
            a.PlaceBackpackCard(horizontal.Id, 2, 1);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id]; active = Card(scene, a, horizontal);
            Light(npc, active, 2); npc.Backpack.PlaceMana(new(2, 0), ElementType.Jin);
            To(scene, 10);
            Check(active.UseCount == 1 && npc.PendingSlot?.SourceCard == active, "同一行多格卡只在末格判断，先处理中间灵元");
            Check(!active.CanAcceptMana(ElementType.Jin), "待发期间不接收下一次点亮资源");
            scene.Cleanup();
        }

        private static void ColumnOrder()
        {
            var a = Npc(mode: BackpackScanMode.LeftToRight);
            var spell = Place(a, "bp_focus", 1, 2);
            foreach (bool earlier in new[] { true, false })
            {
                var scene = Scene(a, Npc());
                try
                {
                    var owner = scene.GetCombatants()[a.Id];
                    owner.Backpack.ManaDustEnabled = true;
                    var source = new BackpackCell(1, earlier ? 1 : 3);
                    owner.Backpack.PlaceMana(source, ElementType.Jin);
                    To(scene, 20);
                    var card = Card(scene, a, spell);
                    Check(owner.Backpack.HasManaDust(source) && card.UseCount == (earlier ? 1 : 0) &&
                        card.LitCount == (earlier ? 0 : 1), "同一列中，先扫灵元可发动，后扫不追补");
                }
                finally { scene.Cleanup(); }
            }

            var stone = a.GainCard("card_item_lingshi", 3);
            a.PlaceBackpackCardInternal(stone.Id, 1, 0);
            var first = Place(a, "bp_attack", 1, 1);
            var last = Place(a, "bp_attack", 1, 3);
            var fight = Scene(a, Npc());
            try
            {
                var owner = fight.GetCombatants()[a.Id];
                var crystal = Card(fight, a, stone);
                var later = Card(fight, a, spell);
                var opener = Card(fight, a, first);
                var waiting = Card(fight, a, last);
                owner.ReduceMP(10);
                int mp = owner.GetMp();
                crystal.TryChargeMana(ElementType.Jin);
                later.TryChargeMana(ElementType.Jin);
                Light(owner, opener);
                Light(owner, waiting);
                To(fight, 20);
                Check(crystal.GetStack() == 2 && crystal.UseCount == 1 && owner.GetMp() == mp + 5 &&
                    later.UseCount == 1 && later.LitCount == 0 && owner.ShieldValue == 2, "同列灵石仅支付一份，非拼点法术也正常发动");
                Check(opener.UseCount == 1 && opener.LitCount == 0 && waiting.UseCount == 0 && waiting.LitCount == 1,
                    "同列只有首张拼点牌出招，灵石和辅助均不改变这次机会");
                crystal.TryChargeMana(ElementType.Jin);
                Check(later.TryChargeMana(ElementType.Jin), "同列法术为下一轮重新蓄灵");
                crystal.Freeze();
                To(fight, 80);
                Check(!crystal.IsFrozen && crystal.GetStack() == 2 && crystal.LitCount == 1 && crystal.UseCount == 1 &&
                    owner.GetMp() == mp + 5 && later.UseCount == 2 && later.LitCount == 0,
                    "下一轮灵石冻结保留份数且不回复，法术再次独立发动");
                Check(opener.UseCount == 1 && waiting.UseCount == 1 && waiting.LitCount == 0, "同列等待的拼点牌下一轮成功出手");
            }
            finally { fight.Cleanup(); }
        }

        private static void RingQuota()
        {
            // 资格、支付和末格结果在同一份测试 Lua 生命周期中计数。
            using var lua = new NLua.Lua();
            var hooks = (NLua.LuaTable)lua.DoString("""
                local state = { allow=false, checks=0, paid=0, results="" }
                state.Lifecycle = {
                    CanCommitScan=function() state.checks=state.checks+1; return state.allow end,
                    OnScanCommitted=function() state.paid=state.paid+1 end,
                    OnScanEnd=function(card,ctx,ok) state.results=state.results..(ok and "Y" or "N") end
                }
                return state
                """)[0];
            var keyword = new KeywordDefine { ID = "ScanQuotaTest", IsMain = true, Script = "Active.lua" };
            GameDataMgr.Instance.Keywords.AddDefine(keyword, nameof(BackpackCombatTests));
            KeywordMgr.Instance.RegisterKeyword(keyword, hooks);
            var a = Npc(5, 5, mode: BackpackScanMode.Outward, mainCell: new(2, 2));
            var first = Place(a, "bp_attack", 1, 1);
            CardMgr.Instance.KeywordSystem.Initialize(first, [keyword.ID, "Contest"]);
            var second = Place(a, "bp_focus", 2, 1);
            CardMgr.Instance.KeywordSystem.Initialize(second, ["FaBao"]);
            var last = Place(a, "bp_focus", 1, 2);
            var competing = Place(a, "bp_attack", 3, 2);
            var scene = Scene(a, Npc());
            var probe = Card(scene, a, first);
            Check(probe.HasScanOpportunity && probe.HasActiveAbility, "自定义主词按实际末格入口蓄灵");
            var artifact = Card(scene, a, second);
            var frozen = Card(scene, a, last);
            var waiting = Card(scene, a, competing);
            var events = new List<string>();
            var listener = new DelegateEventListener((name, _, payload) =>
            {
                if (((APIContext)payload).SourceCard == probe) events.Add(name);
            });
            foreach (string name in new[] { "OnManaUsed", "OnUse" })
                EventMgr.Instance.RegisterEvent("ring-quota", name, ScopeKey.Global, listener);
            try
            {
                probe.TryChargeMana(ElementType.Jin);
                artifact.TryChargeMana(ElementType.Jin);
                To(scene, 20);
                Check(probe.LitCount == 1 && probe.UseCount == 0 && events.Count == 0 &&
                    artifact.UseCount == 1 && artifact.Phase == StageCardPhase.Active, "资格失败不扣费，同圈法宝接着激活");
                hooks["allow"] = true;
                artifact.TryChargeMana(ElementType.Jin);
                artifact.Freeze();
                frozen.TryChargeMana(ElementType.Jin);
                frozen.Freeze();
                waiting.TryChargeMana(ElementType.Jin);
                To(scene, 60);
                Check(probe.UseCount == 1 && probe.LitCount == 0 && Convert.ToInt32(hooks["checks"]) == 2 &&
                    Convert.ToInt32(hooks["paid"]) == 1 && Equals(hooks["results"], "NY") &&
                    events.SequenceEqual(["OnManaUsed", "OnUse"]), "自定义主词一败一成，只扣费和派发用卡事件各一次");
                Check(waiting.UseCount == 0 && waiting.LitCount == 1 && artifact.UseCount == 1 && !artifact.IsFrozen &&
                    artifact.Phase != StageCardPhase.Active && artifact.LitCount == 1 && !frozen.IsFrozen &&
                    frozen.UseCount == 0 && frozen.LitCount == 1, "同圈出招机会已用仍处理冻结法宝到期和后续解冻");
            }
            finally
            {
                foreach (string name in new[] { "OnManaUsed", "OnUse" })
                    EventMgr.Instance.RemoveEvent(name, ScopeKey.Global, listener);
                scene.Cleanup();
                KeywordMgr.Instance.RegisterKeyword(keyword, KeywordMgr.Instance.GetKeyword("Active"));
            }
        }

        private static void DustSupply(int free, int[] expected, bool enabled = true)
        {
            var a = Npc(draw: 3);
            a.Stats.AddModifier("SpMax", StatModifier.Override(29, "软尘布局验收"));
            // 6×5 背包，第一个格是主功法，其余按真实卡牌占格，只留末尾几个供灵位。
            for (int i = 1; i < 30 - free; i++) Place(a, "bp_focus", i % 6, i / 6);
            var scene = Scene(a, Npc());
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                owner.Backpack.ManaDustEnabled = enabled;
                var actual = new List<int> { owner.Backpack.Mana.Count };
                int mp = owner.GetMp();
                for (int round = 2; round <= 3; round++)
                {
                    To(scene, (round - 1) * scene.TicksPerRow * owner.Backpack.Height);
                    actual.Add(mp - owner.GetMp());
                    mp = owner.GetMp();
                    Check(owner.Backpack.Mana.Values.Count(e => e.IsBasic) == actual[^1] && !owner.GetField().Any(c => c.IsWound),
                        "当轮只为实际落格扣 MP，软尘占满时没有耗灵伤");
                }
                Check(actual.SequenceEqual(expected), $"留 {free} 格，前三轮实补 {string.Join("、", actual)}");
                Console.WriteLine($"DUST_SUPPLY free={free} draws={string.Join(",", actual)} enabled={enabled}");
            }
            finally { scene.Cleanup(); }
        }

        private static void DustUnderCards()
        {
            var a = Npc();
            var moving = Place(a, "bp_focus", 1, 1);
            var receiver = BackpackModelTests.Place(a, "bp_charge", 4, 3, BackpackRotation.Clockwise60);
            var scene = Scene(a, Npc());
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                owner.Backpack.ManaDustEnabled = true;
                var card = Card(scene, a, moving);
                var cells = new BackpackCell[] { new(1, 0), new(3, 1), new(5, 1) };
                foreach (var cell in cells)
                {
                    owner.Backpack.PlaceMana(cell, ElementType.Jin);
                    Check(owner.Backpack.TryAssign(cell, Card(scene, a, receiver)), "先在沿途、终点和伤口位置落尘");
                }
                Check(owner.SlideStageCard(card, StageCardSlideType.Right) && owner.Backpack.CardAt(cells[2]) == card.Id,
                    "卡滑过尘格，可停在带尘的终点");
                var empty = owner.Backpack.EmptyCells();
                var wound = owner.AddWound("bp_wound_small");
                owner.DealFieldChange();
                Check(empty.Contains(owner.Backpack.GetCardCells(wound.Id).Single()) &&
                    cells.All(owner.Backpack.HasManaDust), "伤口优先落在无资源的空格，原有软尘保留");
                card.TryChargeMana(ElementType.Jin);
                To(scene, 20);
                Check(cells.All(c => !owner.Backpack.HasManaDust(c)) && card.UseCount == 1, "扫过覆盖位置清尘，格上的牌照常发动");
            }
            finally { scene.Cleanup(); }
        }

        private static void DrawAndCarry()
        {
            var a = Npc(); var b = Npc(8, 3); var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            var empty = npc.Backpack.EmptyCells();
            foreach (var cell in empty.Skip(2)) npc.Backpack.PlaceMana(cell, ElementType.Huo);
            var mp = npc.GetMp(); npc.DrawMana(5);
            Check(npc.GetMp() == mp - 2 && npc.Backpack.EmptyCells().Count == 0 && npc.Backpack.Mana.Values.Count(e => e.Equals(ElementType.Jin)) == 2, "计划5只有2格生成2且扣2MP");
            mp = npc.GetMp(); npc.DrawMana(5); Check(npc.GetMp() == mp, "满背包0生成0成本");
            scene.Cleanup();
            a = Npc(); b = Npc(8, 3); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.ReduceMP(npc.GetMp() - 1); npc.DrawMana(5);
            Check(npc.GetMp() == 0 && npc.Backpack.Mana.Count == 1, "MP不足只生成可支付数量"); scene.Cleanup();

            a = Npc(draw: 5); b = Npc(8, 3, draw: 5); scene = Scene(a, b);
            npc = scene.GetCombatants()[a.Id]; var other = scene.GetCombatants()[b.Id];
            Check(npc.Backpack.Mana.Count == 5 && other.Backpack.Mana.Count == 5, "开场抽取落格");
            To(scene, 20); Check(npc.Backpack.Mana.Count == 5 && other.Backpack.Mana.Count == 5, "没有独立抽取CD");
            To(scene, 30); Check(npc.Backpack.Mana.Count == 5 && other.Backpack.Mana.Count == 10, "短轮只补自己");
            To(scene, 50); Check(npc.Backpack.Mana.Count == 10 && other.Backpack.Mana.Count == 10, "长轮只补自己");
            var trace = scene.TraceLog.ToArray(); scene.Cleanup();
            var replay = Scene(a, b, reverse: true); To(replay, 50);
            Check(trace.SequenceEqual(replay.TraceLog), "相同种子布局可重放且交换注册顺序结果不变"); replay.Cleanup();

            a = Npc(); b = Npc(8, 3); var c = BackpackModelTests.Place(a, "bp_charge", 2, 1, BackpackRotation.Clockwise60); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            var card = Card(scene, a, c); Light(npc, card, 2);
            npc.Backpack.PlaceMana(new(3, 4), ElementType.Huo);
            To(scene, 50); Check(card.LitCount == 2 && npc.Backpack.Mana.ContainsKey(new(3, 4)) && card.UseCount == 0, "2/3与无目标灵元跨轮保留");
            Light(npc, card, 1); To(scene, 80); Check(card.UseCount == 1 && card.LitCount == 0, "补至3/3后再次完整扫描使用，开始下次点亮"); scene.Cleanup();
        }

        private static void SlotsAndTimeline()
        {
            var a = Npc(8, 3); var b = Npc();
            var ac = Place(a, "bp_attack", 2, 0); var bc = Place(b, "bp_guard", 2, 0);
            var scene = Scene(a, b); var na = scene.GetCombatants()[a.Id]; var nb = scene.GetCombatants()[b.Id];
            Light(na, Card(scene, a, ac)); Light(nb, Card(scene, b, bc)); var hp = nb.GetHp();
            To(scene, 10); Check(na.PendingSlot == null && nb.PendingSlot == null && nb.GetHp() == hp - 2, "每行切换双方有数据即拼，不等轮末");
            Check(Card(scene, a, ac).ApplyCount == 1 && Card(scene, b, bc).ApplyCount == 1, "配对双方各Apply一次"); scene.Cleanup();

            // A轮末槽空不能令B直击；B等自己的50Tick。
            scene = Scene(a, b); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
            Light(nb, Card(scene, b, bc)); To(scene, 30);
            Check(nb.PendingSlot != null && nb.Backpack.Round == 1 && nb.Backpack.Row == 3 && na.Backpack.Round == 2, "A空槽轮末不清B、不重置B");
            To(scene, 50); Check(nb.PendingSlot == null && Card(scene, b, bc).ApplyCount == 1, "B自己的轮末强制唯一待发"); scene.Cleanup();

            // 攻击和防御都能交接。新防招用掉本行出招机会，右侧攻击等待，辅助照常结算。
            foreach (string opening in new[] { "bp_attack", "bp_guard" })
            {
                a = Npc(); b = Npc(8, 3); ac = Place(a, opening, 2, 0);
                var followup = Place(a, "bp_guard", 2, 1);
                var next = Place(a, "bp_attack", 3, 1);
                var effect = Place(a, "bp_focus", 4, 1);
                scene = Scene(a, b); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
                var oldCard = Card(scene, a, ac);
                var newGuard = Card(scene, a, followup);
                var later = Card(scene, a, next);
                var support = Card(scene, a, effect);
                Light(na, oldCard); Light(na, newGuard); Light(na, later); Light(na, support); hp = nb.GetHp();
                int damage = opening == "bp_attack" ? 6 : 0;
                To(scene, 20);
                Check(nb.GetHp() == hp - damage && oldCard.ApplyCount == 1 && newGuard.UseCount == 1 &&
                    newGuard.ApplyCount == 0 && ReferenceEquals(na.PendingSlot?.SourceCard, newGuard),
                    "新格让旧攻击直击或旧防御收招，然后接班");
                Check(later.UseCount == 0 && later.LitCount == 1 && support.UseCount == 1 && support.LitCount == 0 &&
                    na.ShieldValue == 2, "新防招只阻止后续出招，不影响同批辅助");
                To(scene, 50);
                Check(nb.GetHp() == hp - damage && na.PendingSlot == null && newGuard.ApplyCount == 1, "轮末剩余防御只收招一次");
                To(scene, 70);
                Check(later.UseCount == 1 && later.LitCount == 0 && na.PendingSlot?.SourceCard == later &&
                    support.UseCount == 1 && na.ShieldValue == 2, "右侧攻击保留的灵元在下次扫描可用，辅助不会重复结算");
                scene.Cleanup();
            }

            a = Npc(8, 3); b = Npc(); scene = Scene(a, b, 151); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
            foreach (var tick in new[] { 10, 20, 30, 40, 50, 60, 150 })
            {
                To(scene, tick);
                Check(na.Backpack.Round == tick / 30 + 1 && na.Backpack.Row == tick / 10 % 3, $"短轮时间线{tick}");
                Check(nb.Backpack.Round == tick / 50 + 1 && nb.Backpack.Row == tick / 10 % 5, $"长轮时间线{tick}");
            }
            Check(scene.TraceLog.Count(l => l.Contains("本方新轮")) == 8, "150Tick双方各自轮末不重复"); scene.Cleanup();

            // 150Tick同时扫到末行攻击：先配对，不再分别直击。
            a = Npc(8, 3); b = Npc();
            ac = Place(a, "bp_attack", 2, 2); bc = Place(b, "bp_guard", 2, 4);
            scene = Scene(a, b, 151); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
            To(scene, 149); Light(na, Card(scene, a, ac)); Light(nb, Card(scene, b, bc)); hp = nb.GetHp();
            To(scene, 150);
            Check(nb.GetHp() == hp - 2 && na.PendingSlot == null && nb.PendingSlot == null, "同Tick双轮末先配对一次而非两次直击");
            Check(Card(scene, a, ac).ApplyCount == 1 && Card(scene, b, bc).ApplyCount == 1 && !scene.TraceLog.Any(l => l.StartsWith("Tick=150 ") && l.Contains("轮末强制")), "末行已配对数据不重复Apply或强制结算");
            scene.Cleanup();
        }

        private static void RandomWoundPlacement()
        {
            // 首行是 功法 □ □ 挡 □ □，下一行只留散格。横向重伤只有两个完整落点。
            var a = Npc(6, 2);
            Place(a, "bp_focus", 3, 0);
            foreach (int column in new[] { 1, 3, 5 }) Place(a, "bp_focus", column, 1);
            var b = Npc();
            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 8; seed++)
            {
                var random = new SoulData(seed);
                int x = random.Random(0, 2) == 0 ? 1 : 4;
                int next = random.Random(0, 100000);
                foreach (bool covered in new[] { false, true })
                foreach (bool record in new[] { false, true })
                {
                    var scene = Scene(a, b, seed: seed);
                    try
                    {
                        scene.EnablePresentationRecording(record);
                        var owner = scene.GetCombatants()[a.Id];
                        var bag = owner.Backpack;
                        if (covered)
                        {
                            bag.ManaDustEnabled = true;
                            bag.PlaceMana(new(1, 0), ElementType.Jin);
                            bag.PlaceMana(new(4, 0), ElementType.Dust);
                        }
                        var wound = owner.AddWound("bp_wound_wide");
                        owner.DealFieldChange();
                        var cells = bag.GetCardCells(wound.Id);
                        seen.Add(cells[0].X);
                        Check(cells.SequenceEqual([new BackpackCell(x, 0), new BackpackCell(x + 1, 0)]) &&
                            scene.RandomIndex(100000) == next, "每个完整位置一票，开关录像都只抽一次");
                        if (covered)
                            Check(bag.Mana.Count == 1 && bag.Mana.ContainsKey(new(x == 1 ? 4 : 1, 0)),
                                "灵元与软尘同池随机，只移除落点上的资源");
                    }
                    finally { scene.Cleanup(); }
                }
            }
            Check(seen.SetEquals([1, 4]), "不同种子覆盖左右两个落点");
        }

        private static void Wounds()
        {
            RandomWoundPlacement();
            var a = Npc(); var b = Npc(8, 3); var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            npc.Backpack.ManaDustEnabled = true;
            var open = npc.Backpack.EmptyCells();
            var dust = open[new SoulData(4567).Random(0, open.Count)];
            foreach (var cell in open) npc.Backpack.PlaceMana(cell, cell == dust ? ElementType.Dust : ElementType.Jin);
            var before = npc.Backpack.Mana.Count; var wound = npc.AddWound("bp_wound_small"); npc.DealFieldChange();
            Check(npc.Backpack.Mana.Count == before - 1 && npc.GetSp() == 2 &&
                npc.Backpack.GetCardCells(wound.Id).SequenceEqual([dust]) && !npc.Backpack.Mana.ContainsKey(dust),
                "没有纯空格时，单格伤口按本场种子抽中软尘并清除");
            Check(wound.env != null && wound.Phase == StageCardPhase.Active && wound.ApplyCount == 0 && wound.Ticks.ContainsKey("Main"), "空被动伤口初始化并占格，无开场Apply");
            Check(npc.Backpack.GetCardPosition(wound.Id) == BackpackCoordinates.ToPosition(npc.Backpack.Placements[wound.Id][0]), "动态伤口位置归本场布局");
            var wide = npc.AddWound("bp_wound_wide"); npc.DealFieldChange(); var cells = npc.Backpack.Placements[wide.Id];
            Check(cells.Count == 2 && cells[0].Y == cells[1].Y && cells[1].X == cells[0].X + 1 && npc.Backpack.Mana.Count == before - 3, "多格伤口保持完整形状");
            Check(cells.All(c => !npc.Backpack.Mana.ContainsKey(c)), "被替代灵元不再存在"); scene.Cleanup();

            a = Npc(); b = Npc(8, 3); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.Backpack.PlaceMana(new(1, 0), ElementType.Jin);
            wide = npc.AddWound("bp_wound_wide"); npc.DealFieldChange();
            cells = npc.Backpack.Placements[wide.Id];
            Check(cells.Count == 2 && cells[0].Y == cells[1].Y && cells[1].X == cells[0].X + 1 &&
                npc.Backpack.Mana.ContainsKey(new(1, 0)), "优先完整纯空位，保留更靠左的灵元"); scene.Cleanup();

            a = Npc(3, 4);
            for (int y = 1; y < 4; y++) Place(a, "bp_focus", 1, y);
            b = Npc(8, 3); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.Backpack.PlaceMana(new(2, 0), ElementType.Jin);
            before = npc.Backpack.Mana.Count; wide = npc.AddWound("bp_wound_wide"); npc.DealFieldChange();
            Check(npc.Backpack.Placements[wide.Id].SequenceEqual(new BackpackCell[] { new(1, 0), new(2, 0) }) && npc.Backpack.Mana.Count == before - 1, "一空格加一灵元可放完整两格伤口，仅替代一个灵元"); scene.Cleanup();

            // 人为构造违反设计保证的碎片化数据：明确拒绝，不能伪装成拆格成功。
            a = Npc();
            a.Stats.SetBase("ShenShi", 16);
            for (int y = 0; y < 5; y++) for (int x = 0; x < 6; x++)
                if (x % 2 == 1) Place(a, "bp_focus", x, y);
            Check(BackpackModelTests.TryCreateBackpack(a.GetBackpackSnapshot(), a.GetStageCardSnapshot(), out var fragmented).Success,
                "创建用于测试碎片空位的背包");
            var whole = CardMgr.Instance.InstantiateFromDefine("bp_wound_wide");
            Check(fragmented.EmptyCells().Count >= 2 && fragmented.FindPlacement(whole, true) == null, "格数够但形状不合仍判定无完整位置");
            var invalidRejected = false;
            try { fragmented.Insert(whole, true); } catch (InvalidOperationException) { invalidRejected = true; }
            Check(invalidRejected && !fragmented.Placements.ContainsKey(whole.Id), "违背设计保证报错，原子不拆格");

            a = Npc(); b = Npc(8, 3); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id]; var attacker = scene.GetCombatants()[b.Id];
            npc.ApplyDamage(new DamageInfo(attacker, attacker.GetField()[0], npc, npc.GetHp())); npc.DealFieldChange(); npc.CheckDefeated();
            Check(npc.IsActive && npc.GetHp() == (int)(npc.GetHpMax() * npc.GetStat("HpZeroRecoverRate")) && npc.GetSp() > 1, "HP归零加伤口恢复，不直接判负");
            while (npc.GetSp() <= npc.GetSpMax()) { npc.AddWound("bp_wound_small"); npc.DealFieldChange(); }
            npc.CheckDefeated(); Check(!npc.IsActive && npc.Backpack.EmptyCells().Count > 0, "尚有空间但SP超限败退");
            var row = npc.Backpack.Row; var round = npc.Backpack.Round; To(scene, 20);
            Check(npc.Backpack.Row == row && npc.Backpack.Round == round, "败退者停止扫描"); scene.Cleanup();
        }

        private static void FullBattles()
        {
            var longBackpack = (Width: 6, Height: 5);
            var shortBackpack = (Width: 8, Height: 3);
            foreach (var (attacker, defender) in new[] { (longBackpack, shortBackpack), (shortBackpack, longBackpack) })
            {
                var a = Npc(attacker.Width, attacker.Height, draw: 5);
                var b = Npc(defender.Width, defender.Height, draw: 5);
                b.Stats.SetBase("ShenShi", 1);
                var card = Place(a, "bp_attack", 5, 0);
                // 局内快照只选出战及候补，世界持卡还包含未上场的行为卡。
                var keywords = card.GetKeywords().ToArray();
                var before = NpcMgr.Instance.CardSystem.GetData(b.Id).CloneSelection();
                var layout = b.GetBackpackSnapshot().PlacedCards;
                var scene = new CombatStage(); scene.Init(8765, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 1000);
                var result = scene.Run();
                Check(result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.TeamA && result.GetValue<CombatEndReason>("EndReason") == CombatEndReason.AllDefeated,
                    $"完整战斗SP败退 {attacker.Width}×{attacker.Height}");
                Check(result.Get<List<CombatantResult>>("Combatants").Single(c => c.NpcId == b.Id).IsDefeated, "结果正确记录败退");
                Check(b.GetFieldIds().SequenceEqual(before.Field) && b.GetReserveIds().SequenceEqual(before.Reserve) &&
                    b.GetAllCardIds().SequenceEqual(before.AllCardIds) && card.GetKeywords().SequenceEqual(keywords) &&
                    b.GetBackpackSnapshot().PlacedCards.Select(c => (c.CardId, c.Position, c.Rotation))
                        .SequenceEqual(layout.Select(c => (c.CardId, c.Position, c.Rotation))), "完整战斗不改世界卡与布局");
            }
        }
    }
}
