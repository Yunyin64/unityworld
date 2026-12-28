using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

/// <summary>独立费用样例与正式结算入口的战斗回归。</summary>
public static class CombatManaRuleTests
{
    private const string Exhausted = "card_wound_mana_exhaustion";

    /// <summary>验证基础供灵、费用优先级、出手元素和卡牌归属。</summary>
    public static void Run()
    {
        Elements();
        foreach (int mp in new[] { 0, 2, 3 }) OpeningDraw(mp, 3);
        OpeningDraw(8, 3, planned: 8);
        OpeningDraw(0, 0);
        OpeningDraw(5, 0);
        HexManaTargets();
        ScanModeDraws();
        FeesAndPriority();
        DustTriggers(enabled: false);
        DustTriggers(enabled: true);
        RandomDustRemoval();
        ArtifactPower();
        Settlement();
        WoundSources();
        ResidentWoundPlacement();
        ResidentWoundFallback();
        WoundCoordinatesAndRetry();
        Console.WriteLine("COMBAT_MANA_RULES_OK");
    }

    private static void WoundSources()
    {
        var hit = new DamageInfo { Damage = 8, damageType = DamageType.Ci, ElementType = ElementType.Huo };
        var choices = new HashSet<string>();
        for (int index = 0; index < 2; index++)
            choices.Add(HealthMgr.Instance.ResolveWoundCardId(hit, 8, count =>
            {
                Check(count == 2, "火枪的火和刺各有一个候选");
                return index;
            }));
        Check(choices.SetEquals(["card_wound_huo", "card_wound_stab"]), "伤害等于体魄时火枪只会造成烧伤或流血");

        static int NoRoll(int count) => throw new InvalidOperationException("伤势来源唯一时不应随机选伤");
        Check(HealthMgr.Instance.ResolveWoundCardId(hit, 7, NoRoll) == "card_wound_severe", "伤害超过体魄时直接重伤");
        foreach (var (type, element, id) in new[]
        {
            (DamageType.None, ElementType.Huo, "card_wound_huo"),
            (DamageType.None, ElementType.Shui, "card_wound_shui"),
            (DamageType.None, ElementType.Jin, "card_wound_jin"),
            (DamageType.None, ElementType.Mu, "card_wound_mu"),
            (DamageType.None, ElementType.Tu, "card_wound_tu"),
            (DamageType.Zhan, ElementType.None, "card_wound_slash"),
            (DamageType.Ci, ElementType.None, "card_wound_stab"),
            (DamageType.Da, ElementType.None, "card_wound_crush"),
            (DamageType.SheJi, ElementType.None, "card_wound_pierce")
        })
        {
            hit.damageType = type;
            hit.ElementType = element;
            Check(HealthMgr.Instance.ResolveWoundCardId(hit, 8, NoRoll) == id, $"{type}/{element} 只生成 {id}");
        }

        var defender = Character();
        defender.Stats.SetBase("TiPo", 7);
        var scene = Start(defender, Character());
        try
        {
            var owner = scene.GetCombatants()[defender.Id];
            owner.ApplyDamage(new DamageInfo(owner, null, owner, owner.GetHp() - 2));
            owner.ChangeShield(6);
            owner.ApplyDamage(new DamageInfo(owner, null, owner, 8, DamageType.Ci, ElementType.Huo));
            owner.DealFieldChange();
            Check(owner.ShieldValue == 0 && owner.GetAllCards().Single(c => c.IsWound).DefineId == "card_wound_severe",
                "灵盾吸收六点，打空两点体力仍按盾前八点超过体魄七生成重伤");
        }
        finally { scene.Cleanup(); }
    }

    private static void ResidentWoundPlacement()
    {
        var definitions = CardDefineMgr.Instance.Query(define => define.Keywords?.Contains("Wound") == true);
        Check(definitions.Count(define => define.Keywords.Contains("Resident")) == 12 &&
            definitions.Where(define => define.Keywords.Contains("Fixed")).Select(define => define.ID).ToHashSet()
                .SetEquals(["bp_wound_wide", "card_wound_severe"]) &&
            CardDefineMgr.Instance.Get(Exhausted).Keywords.SequenceEqual(["Passive", "Wound", "Temp"]),
            "重伤固定，普通伤口常驻，灵力耗尽临时");

        // 用主功法提供真实的 21 格，保留原位一对空格和一个孤立空格。
        var npc = BackpackModelTests.CreateNpc(7, 3);
        npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "费用验收"));
        npc.Stats.SetBase("ShenShi", 20);
        var manager = NpcMgr.Instance;
        var layout = manager.BackpackSystem.GetData(npc.Id);
        var first = new BackpackCell(1, 0);
        var second = new BackpackCell(2, 0);
        var blockerOrigin = new BackpackCell(5, 2);
        var empty = new HashSet<BackpackCell> { first, second, new(0, 2) };
        Card blocker = null;
        foreach (var cell in layout.Cells.Values.Where(cell => !cell.IsMainCard && !empty.Contains(cell)))
        {
            var held = Fixture(npc, "wound-placement-fill", "1", new(), ["Passive"], cell.X, cell.Y);
            if (cell == blockerOrigin) blocker = held;
        }
        Check(npc.GetFieldSize() == 18 && npc.GetSpMax() == 20, "待装配用例初始为 18/20");

        var listener = new DelegateEventListener((_, _, args) =>
        {
            var ctx = (APIContext)args;
            if (ctx.Caster.Id != npc.Id || ctx.Caster.Backpack.Round != 1) return;
            var wound = ctx.Caster.AddWound("bp_wound_wide");
            ctx.Caster.DealFieldChange();
            Check(ctx.Caster.Backpack.GetCardPosition(wound.Id) == BackpackCoordinates.ToPosition(first),
                "重伤以完整卡形占据唯一原位");
            npc.PlaceBackpackCardInternal(blocker.Id, first.X, first.Y);
        });
        EventMgr.Instance.RegisterEvent("resident-settle", "OnRoundStart", ScopeKey.Global, listener);
        var opponent = Character();
        try { CombatMgr.Instance.RunCombat(npc, opponent); }
        finally { EventMgr.Instance.RemoveEvent("OnRoundStart", ScopeKey.Global, listener); }

        var woundCard = npc.GetAllCards().Single(card => card.DefineId == "bp_wound_wide");
        layout = manager.BackpackSystem.GetData(npc.Id);
        Check(layout.PendingWounds[woundCard.Id] == first && npc.GetBackpackCardPosition(woundCard.Id) == null,
            "战后保留待装配重伤，原位被占、只有散格时不顶掉已有卡");
        var validation = npc.ValidateBackpackLayout();
        Check(!validation.Success && validation.Issues.Any(issue => issue.Contains("常驻卡尚未装配")) &&
            CombatMgr.Instance.RunCombat(npc, opponent) == null, "漏装重伤应禁止直接进战并记录原因");

        var draftCards = manager.CardSystem.GetData(npc.Id).CloneSelection();
        var draftLayout = layout.Clone();
        NpcSystemBackpack.SetPosition(draftLayout, blocker, BackpackCoordinates.ToPosition(blockerOrigin));
        Check(manager.BackpackSystem.SaveDraft(npc, draftCards, draftLayout, [], replenishWounds: true).Success &&
            npc.GetBackpackCardPosition(woundCard.Id) == BackpackCoordinates.ToPosition(first) &&
            npc.GetFieldSize() == 20, "候选腾位后自动补进原位并提交至 20/20");
        var next = Start(npc, opponent);
        try
        {
            var combatNpc = next.GetCombatants()[npc.Id];
            var wound = combatNpc.GetField().Single(card => card.Id == woundCard.Id);
            Check(!combatNpc.SlideStageCard(wound, StageCardSlideType.Down), "直接请求不能移动固定重伤");
            var ctx = new APIContext { Caster = combatNpc, SourceCard = wound, Scene = next };
            ctx.Set("Direction", "Down");
            foreach (var domain in new[] { "Self", "Selected" })
            {
                ctx.CardTargets = [wound];
                ctx.Set("Domain", domain);
                StageBaseFunc.SlideCard(ctx);
                Check(ctx.GetValue("MovedCount", -1) == 0, "位移 Action 排除指定的固定重伤");
            }
            ctx.Set("Domain", "Self");
            ctx.Set("Size", 2);
            ctx.Set("Exact", true);
            StageBaseFunc.RemoveRandomWound(ctx);
            combatNpc.DealFieldChange();
            Check(!combatNpc.GetField().Contains(wound), "固定重伤仍可作为治愈目标");
        }
        finally { next.Cleanup(); }

        // 挪开孤立空格旁边的卡，空出横两格，结算可以把 SP 由 19 推到 21。
        npc.UnassignCard(blocker.Id);
        var neighbor = npc.GetBackpackSnapshot().PlacedCards.Single(entry => entry.Position == new BackpackPosition(2, 3));
        npc.PlaceBackpackCardInternal(neighbor.CardId, blockerOrigin.X, blockerOrigin.Y);
        var oversp = new DelegateEventListener((_, _, args) =>
        {
            var ctx = (APIContext)args;
            if (ctx.Caster.Id != npc.Id || ctx.Caster.Backpack.Round != 1) return;
            ctx.Caster.AddWound("bp_wound_wide");
            ctx.Caster.DealFieldChange();
        });
        Check(npc.GetFieldSize() == 19, "超限结算用例初始为 19/20");
        EventMgr.Instance.RegisterEvent("resident-oversp", "OnRoundStart", ScopeKey.Global, oversp);
        try { CombatMgr.Instance.RunCombat(npc, opponent); }
        finally { EventMgr.Instance.RemoveEvent("OnRoundStart", ScopeKey.Global, oversp); }
        Check(npc.GetFieldSize() == 21 && manager.BackpackSystem.GetData(npc.Id).PendingWounds.Count == 0,
            "装齐的重伤以 21/20 提交，不因超限丢失卡位");
        validation = npc.ValidateBackpackLayout();
        Check(!validation.Success && validation.Issues.Any(issue => issue.Contains("SP 容量错误")) &&
            CombatMgr.Instance.RunCombat(npc, opponent) == null, "超限角色应禁止直接进战并记录原因");
    }

    private static void ResidentWoundFallback()
    {
        var npc = Character();
        var blocker = Fixture(npc, "resident-fallback-blocker", "1", new(), ["Passive"], 1, 0);
        var light = npc.GainCard("bp_wound_small");
        var heavy = npc.GainCard("bp_wound_wide");
        var twin = npc.GainCard("bp_wound_small");
        var manager = NpcMgr.Instance;
        var layout = manager.BackpackSystem.GetData(npc.Id);
        // 模拟合包后的主包偏移，待回填坐标允许在主包原点左侧或上方。
        layout.MainOrigin = new(1, 1);
        layout.PendingWounds.Add(light.Id, new(0, -1));
        layout.PendingWounds.Add(heavy.Id, new(1, -1));
        layout.PendingWounds.Add(twin.Id, new(3, -1));
        // 此处人为移动原点和裁格，直接检查回填算法。合法配装的保存由 ResidentWoundPlacement 验证。
        Check(NpcSystemBackpack.PlacePendingWounds(manager.CardSystem.GetData(npc.Id), layout, count => npc.Soul.Random(0, count)),
            "原位冲突时可以自动补放");
        Check(npc.GetBackpackCardPosition(heavy.Id) == new BackpackPosition(3, 1) &&
            npc.GetBackpackCardPosition(twin.Id) == new BackpackPosition(5, 1) &&
            npc.GetBackpackCardPosition(blocker.Id) == new BackpackPosition(2, 1) &&
            npc.GetBackpackCardPosition(light.Id) != null, "随机补位使用剩余空间，优先保住其他伤口的原位");

        // 内部行 2 相对原主包是行 1，L3 上端在 (0,1)，作为中心的底边拐角在 (1,2)。
        var irregular = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "wound-hex-restore", SizeShape = "L3", Keywords = ["Passive", "Wound"]
        });
        var shifted = Character();
        shifted.GainCard(irregular);
        layout = manager.BackpackSystem.GetData(shifted.Id);
        layout.MainOrigin = new(1, 1);
        layout.PendingWounds.Add(irregular.Id, new(1, 2));
        Check(NpcSystemBackpack.PlacePendingWounds(manager.CardSystem.GetData(shifted.Id), layout, count => shifted.Soul.Random(0, count)) &&
            layout.PlacedCards.Single(p => p.CardId == irregular.Id).OccupiedCells.SequenceEqual([new(1, 2), new(2, 3), new(3, 3)]),
            "主包向右下平移后按原锚点完整回填异形伤口");

        var crowded = Character();
        var first = crowded.GainCard("bp_wound_wide");
        var second = crowded.GainCard("bp_wound_wide");
        layout = manager.BackpackSystem.GetData(crowded.Id);
        foreach (var cell in layout.Cells.Keys.Where(cell => cell.Y != 0 || cell.X > 2).ToArray())
            layout.Cells.Remove(cell);
        layout.PendingWounds.Add(first.Id, null);
        layout.PendingWounds.Add(second.Id, null);
        Check(NpcSystemBackpack.PlacePendingWounds(manager.CardSystem.GetData(crowded.Id), layout, count => crowded.Soul.Random(0, count)) &&
            crowded.GetBackpackCardPosition(first.Id) == new BackpackPosition(2, 1) &&
            manager.BackpackSystem.GetData(crowded.Id).PendingWounds.ContainsKey(second.Id),
            "唯一合法位置只补放一张，另一张继续待装配");
    }

    private static void WoundCoordinatesAndRetry()
    {
        var npc = Character();
        var other = Character();
        var participants = new[] { (npc, CombatTeam.TeamA), (other, CombatTeam.TeamB) };
        var scene = new CombatStage();
        scene.Init(4711, participants, 1);
        scene.PreStart();
        scene.Start();
        BackpackPosition firstPosition;
        BackpackPosition secondPosition;
        try
        {
            var owner = scene.GetCombatants()[npc.Id];
            owner.Backpack.ManaDustEnabled = true;
            // 仅首行留纯空位，两张伤口随机入场后第一张一定能向下滑移。
            foreach (var cell in owner.Backpack.EmptyCells().Where(cell => cell.Y > 0))
                owner.Backpack.PlaceMana(cell, ElementType.Dust);
            var first = owner.AddWound("bp_wound_small");
            var second = owner.AddWound("bp_wound_small");
            owner.DealFieldChange();
            Check(owner.SlideStageCard(first, StageCardSlideType.Down), "普通伤口可在战斗内移动");
            firstPosition = owner.Backpack.GetCardPosition(first.Id).Value;
            secondPosition = owner.Backpack.GetCardPosition(second.Id).Value;
            scene.Tick();
        }
        finally { scene.Cleanup(); }

        var result = scene.GetResult();
        var outcomes = result.Get<List<CombatantResult>>("Combatants");
        outcomes.RemoveAll(outcome => outcome.NpcId == other.Id);
        outcomes.Add(new CombatantResult
        {
            NpcId = other.Id, Team = CombatTeam.TeamB,
            Consumption = [new StageConsumptionResult(-1, 1, 0, 0)]
        });
        int before = CardMgr.Instance.Count;
        string issue = result.CommitToWorld(participants, scene.RandomIndex);
        Check(issue.Contains("-1") && CardMgr.Instance.Count == before && npc.GetAllCards().All(card => !card.IsWound),
            "后一个参战者持卡已变化，指出冲突卡且不为前一个参战者创建伤口");
        outcomes.RemoveAll(outcome => outcome.NpcId == other.Id);

        // 前两张伤口已创建，第三张在随机补位时中断，三张都必须撤销。
        outcomes.Add(new CombatantResult
        {
            NpcId = other.Id, Team = CombatTeam.TeamB,
            GainedWounds = [new StageWoundResult(1, "bp_wound_small", null)]
        });
        var interrupted = new InvalidOperationException("补位中断");
        try
        {
            result.CommitToWorld(participants, _ => throw interrupted);
            throw new InvalidOperationException("补位异常应原样传出");
        }
        catch (InvalidOperationException error) when (ReferenceEquals(error, interrupted)) { }
        Check(CardMgr.Instance.Count == before && npc.GetAllCards().Concat(other.GetAllCards()).All(card => !card.IsWound),
            "补位中断不提交任何背包，并注销所有新伤口");
        outcomes.RemoveAll(outcome => outcome.NpcId == other.Id);
        Check(result.CommitToWorld(participants, scene.RandomIndex) == "" &&
            result.CommitToWorld(participants, scene.RandomIndex) == "", "修复输入后可重试，重复提交不会失败");
        var settled = npc.GetAllCards().Where(card => card.DefineId == "bp_wound_small").ToArray();
        Check(settled.Length == 2 && settled.Select(card => npc.GetBackpackCardPosition(card.Id)).ToHashSet()
            .SetEquals([firstPosition, secondPosition]), "重试一次结算两张同名新伤，并保存不同的战末坐标");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("灵元规则：" + message);
    }

    private static Npc Character(int draw = 0)
    {
        var npc = BackpackModelTests.CreateNpc();
        npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(draw, "费用验收"));
        return npc;
    }

    private static Card Fixture(Npc npc, string id, string shapeId, Dictionary<string, int> cost,
        List<string> keywords, int x, int y)
    {
        var card = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = id, SizeShape = shapeId, Keywords = keywords, ManaCost = cost
        });
        npc.GainCard(card);
        npc.PlaceBackpackCardInternal(card.Id, x, y);
        return card;
    }

    private static CombatStage Start(Npc a, Npc b, bool record = false)
    {
        var scene = new CombatStage();
        scene.Init(4711, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 180);
        scene.EnablePresentationRecording(record);
        scene.PreStart();
        scene.Start();
        return scene;
    }

    private static bool Charge(StageNpc owner, StageCard card, ElementType element)
    {
        var cell = owner.Backpack.EmptyCells()[0];
        owner.Backpack.PlaceMana(cell, element);
        return owner.Backpack.TryAssign(cell, card);
    }

    private static void DustTriggers(bool enabled)
    {
        var a = Character();
        var receiver = Fixture(a, "dust-test-receiver", "1", new() { ["Jin"] = 20 }, ["Active", "FaShu"], 5, 0);
        var scene = Start(a, Character(), record: !enabled);
        using var lua = new NLua.Lua();
        try
        {
            bool configured = GlobalSettingMgr.Instance!.GetBool("ManaDustEnabled");
            Check(scene.GetCombatants().Values.All(actor => actor.Backpack.ManaDustEnabled == configured),
                "双方建盘均读取全局灵尘开关");
            var owner = scene.GetCombatants()[a.Id];
            owner.Backpack.ManaDustEnabled = enabled;
            var card = owner.GetField().Single(c => c.Id == receiver.Id);
            var observer = owner.GetField().Single(c => c.Id == owner.Backpack.MainCardId);
            observer.env = (NLua.LuaTable)lua.DoString("""
                return { history = "", OnManaCharged = function(self, ctx)
                    self.history = self.history .. "C"
                    if self.refill then ctx.Caster:DrawMana(1) end
                end, OnManaDustCreated = function(self, ctx)
                    assert(ctx.Caster == self.owner and ctx.SourceCard == self.receiver)
                    assert(ctx:GetObject("ChargedElement") == "Jin" and ctx:GetObject("CellY") == 0)
                    self.history = self.history .. "+" .. ctx:GetObject("CellX")
                    ctx.Caster:DrawMana(1)
                end, OnManaDustCleared = function(self, ctx)
                    assert(ctx.Caster == self.owner and ctx.SourceCard == nil and ctx:GetObject("CellY") == 0)
                    local x = ctx:GetObject("CellX")
                    self.history = self.history .. "-" .. x
                    if x == 1 then ctx.Caster:DrawMana(1) end
                end }
                """)[0];
            observer.env["owner"] = owner;
            observer.env["receiver"] = card;
            observer.ScanLuaHooks();
            Check(card.TryChargeMana(ElementType.Jin) && Equals(observer.env["history"], "C"), "直接供能仅有充入事件");
            var first = new BackpackCell(1, 0);
            var second = new BackpackCell(2, 0);
            if (!enabled)
            {
                Check(!owner.Backpack.PlaceMana(first, ElementType.Dust), "关闭灵尘时不能直接放入尘格");
                observer.env["refill"] = true;
            }
            foreach (var cell in owner.Backpack.EmptyCells())
                owner.Backpack.PlaceMana(cell, cell == first || cell == second ? ElementType.Jin : ElementType.Huo);
            int mp = owner.GetMp();
            owner.Backpack.Charge(scene.TicksPerRow);
            scene.Tick();
            if (!enabled)
            {
                // 其余格全部填满，每次充灵回调只能补进刚腾出的源格。
                Check(card.LitCount == 3 && owner.GetMp() == mp - 2 &&
                    owner.Backpack.Mana[first].IsBasic && owner.Backpack.Mana[second].IsBasic,
                    "关闭灵尘后充灵回调可立即复用原格，补回的灵元不在同一次扫描中再分配");
                var events = scene.DrainPresentationEvents();
                Check(events.Count(e => e.ManaAssigned != null) == 2 && events.All(e => e.ManaRemoved == null),
                    "两枚灵元各播一次飞行，不额外播放消散");
                owner.Backpack.RemoveMana(int.MaxValue, null, scene.Soul);
                Check(Equals(observer.env["history"], "CCC"), "关闭灵尘后只触发充灵，不触发落尘或清尘");
                return;
            }
            Check(Equals(observer.env["history"], "CC+1C+2") && owner.GetMp() == mp
                && owner.Backpack.HasManaDust(first) && owner.Backpack.HasManaDust(second), "两个源格独立落尘，回调内不能补回原格");
            owner.Backpack.Charge(scene.TicksPerRow * owner.Backpack.Height);
            scene.Tick();
            Check(Equals(observer.env["history"], "CC+1C+2-1-2") && owner.GetMp() == mp - 1
                && owner.Backpack.Mana.ContainsKey(first) && !owner.Backpack.HasManaDust(first), "清尘回调立即补入，当次扫格不再次分配");
            owner.Backpack.RemoveMana(int.MaxValue, null, scene.Soul);
            owner.Backpack.Charge(scene.TicksPerRow * owner.Backpack.Height);
            scene.Tick();
            Check(Equals(observer.env["history"], "CC+1C+2-1-2"), "减灵和重复扫空格均不触发落尘、清尘");
        }
        finally { scene.Cleanup(); }
    }

    private static void RandomDustRemoval()
    {
        var a = Character();
        var receiver = Fixture(a, "dust-removal-receiver", "1", new() { ["None"] = 3 }, ["Active", "FaShu"], 5, 0);
        var scene = Start(a, Character());
        var cleared = new List<BackpackCell>();
        var listener = new DelegateEventListener((_, _, args) =>
        {
            var notice = (APIContext)args;
            var cell = new BackpackCell(notice.GetValue("CellX", -1), notice.GetValue("CellY", -1));
            Check(notice.Caster.Id == a.Id && !notice.Caster.Backpack.HasManaDust(cell), "清尘通知在对应尘格移除后发出");
            cleared.Add(cell);
        });
        EventMgr.Instance.RegisterEvent("dust-removal", "OnManaDustCleared", ScopeKey.Global, listener);
        try
        {
            var owner = scene.GetCombatants()[a.Id];
            var bag = owner.Backpack;
            bag.ManaDustEnabled = true;
            var card = owner.GetField().Single(c => c.Id == receiver.Id);
            var cells = bag.EmptyCells().Take(3).ToArray();
            var ctx = new APIContext { Caster = owner, SourceCard = card, Scene = scene };
            ctx.Set("Domain", "Self");
            ctx.Set("Amount", 1);
            ctx.Set("Element", "None");
            scene.EnablePresentationRecording(true);
            bag.PlaceMana(cells[0], ElementType.Jin);
            Check(bag.TryAssign(cells[0], card) && !bag.TryAssign(cells[0], card)
                && ElementType.GetElementType("Dust").Equals(bag.Mana[cells[0]])
                && scene.DrainPresentationEvents().All(e => e.ManaRemoved == null), "充能产生已注册的扩展尘，只播飞行");
            bag.PlaceMana(cells[1], ElementType.Dust);
            bag.PlaceMana(cells[2], ElementType.Huo);

            // 每次恢复同一盘面，验证实际 ReduceMana 的三个格子都可命中，不依赖固定抽取顺序。
            var hits = new HashSet<BackpackCell>();
            for (int i = 0; i < 48 && hits.Count < 3; i++)
            {
                cleared.Clear();
                StageBaseFunc.ReduceMana(ctx);
                var fact = scene.DrainPresentationEvents().Single(e => e.ManaRemoved != null);
                var lost = cells.Single(c => !bag.Mana.ContainsKey(c));
                var element = lost == cells[2] ? ElementType.Huo : ElementType.Dust;
                Check(fact.NpcId == a.Id && fact.ManaRemoved.Cell == new PresentationCell(lost.X, lost.Y)
                    && fact.ManaRemoved.Element == element.ToString(), "只为实际命中的那一格记录消散");
                Check(element.Equals(ElementType.Dust) ? cleared.SequenceEqual([lost]) : cleared.Count == 0,
                    "随机减灵只为命中的尘触发一次清尘");
                hits.Add(lost);
                bag.PlaceMana(lost, element);
            }
            Check(hits.SetEquals(cells), "一火两尘均可被随机减灵抽中");
            ctx.Set("Element", "Huo");
            StageBaseFunc.ReduceMana(ctx);
            Check(scene.DrainPresentationEvents().Single(e => e.ManaRemoved != null).ManaRemoved.Element == "Huo"
                && bag.Mana.Count == 2, "指定火只移除火");
            ctx.Set("Element", "None");
            ctx.Set("MaxAmount", 2);
            owner.ReduceMP(2);
            var mp = owner.GetMp();
            StageBaseFunc.Convert(ctx);
            Check(owner.GetMp() == mp && bag.Mana.Count == 2 && scene.DrainPresentationEvents().All(e => e.ManaRemoved == null),
                "盘面只剩尘时回收不会扣尘或回蓝");
            ctx.Set("Element", "Dust");
            ctx.Set("Amount", 3);
            cleared.Clear();
            StageBaseFunc.ReduceMana(ctx);
            Check(cleared.Count == 2 && cleared.ToHashSet().SetEquals(cells.Take(2))
                && !bag.Mana.Any() && scene.DrainPresentationEvents().Count(e => e.ManaRemoved?.Element == "Dust") == 2,
                "点名软尘按实际数量移除，每格一次消散");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnManaDustCleared", ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }

    private static void Elements()
    {
        // 下标是木火土金水的位集，预期值独立列出以防算法和测试使用同一个推导。
        var cycle = new[] { ElementType.Mu, ElementType.Huo, ElementType.Tu, ElementType.Jin, ElementType.Shui };
        string[] expected = {
            "None", "Mu", "Huo", "Huo", "Tu", "Mu", "Tu", "Tu",
            "Jin", "Jin", "Huo", "Huo", "Jin", "Jin", "Jin", "Jin",
            "Shui", "Mu", "Shui", "Huo", "Tu", "Mu", "Tu", "Tu",
            "Shui", "Mu", "Shui", "Huo", "Shui", "Mu", "Shui", "Tu"
        };
        for (int mask = 0; mask < expected.Length; mask++)
        {
            var costs = cycle.Where((_, i) => (mask & (1 << i)) != 0).ToDictionary(e => e, _ => 1);
            costs[ElementType.None] = 9;
            Check(ElementType.FromManaCost(costs).ToString() == expected[mask]
                && ElementType.FromManaCost(costs.Reverse().ToDictionary()).ToString() == expected[mask], $"五行组合 {mask}");
        }
        Check(ElementType.FromManaCost(new Dictionary<ElementType, int>()).Equals(ElementType.None), "空费用");
        var unequal = cycle.ToDictionary(e => e, _ => 1);
        unequal[ElementType.Mu] = 2;
        Check(ElementType.FromManaCost(unequal).Equals(ElementType.Mu), "五色独高取木");
    }

    private static void OpeningDraw(int mp, int free, int planned = 5)
    {
        var a = Character(planned);
        var b = Character();
        var before = new DelegateEventListener((_, _, args) =>
        {
            var owner = ((APIContext)args).Caster;
            if (owner.Id != a.Id || owner.Backpack.Round != 1) return;
            owner.ReduceMP(owner.GetMp() - mp);
            foreach (var cell in owner.Backpack.EmptyCells().Skip(free))
                owner.Backpack.PlaceMana(cell, ElementType.Tu);
        });
        EventMgr.Instance.RegisterEvent("mana-rule-open", "OnBaseManaDraw", ScopeKey.Global, before);
        try
        {
            var scene = Start(a, b, record: true);
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                int due = Math.Min(planned, free);
                int wounds = due > mp ? 1 : 0;
                int generated = Math.Min(mp, due);
                var exhaustion = owner.GetField().Where(c => c.DefineId == Exhausted).ToArray();
                Check(owner.GetMp() == mp - generated && owner.GetSp() == 1 + wounds
                    && exhaustion.Length == wounds, "开场空格/余额边界");
                Check(exhaustion.All(card => CardMgr.Instance.GetById(card.Id) == null), "发伤口时只创建战斗实例");
                Check(owner.Backpack.EmptyCells().Count == free - generated - wounds, "只扣实际生成数，伤口占一格");
                var payments = scene.DrainPresentationEvents().Where(e => e.Kind == StagePresentationKind.ManaDrawPaid).ToArray();
                Check(generated == 0 ? payments.Length == 0 : payments.Length == 1 && payments[0].IsInitialization &&
                    payments[0].NpcId == a.Id && payments[0].ManaDrawMp == generated,
                    "开场按实扣只报一笔补灵，零支付和预先扣蓝不产生补灵飘字");
                if (mp == 0 && free == 3)
                {
                    owner.DrawMana(5);
                    owner.DealFieldChange();
                    Check(owner.GetSp() == 2, "主动抽灵本身不致伤");
                    while (owner.Backpack.Round < 2) scene.Tick();
                    Check(owner.GetSp() == 3, "下一轮有空格而无 MP 再得一个伤口");
                }
            }
            finally { scene.Cleanup(); }
        }
        finally { EventMgr.Instance.RemoveEvent("OnBaseManaDraw", ScopeKey.Global, before); }
    }

    private static void HexManaTargets()
    {
        var npc = Character();
        var edge = BackpackModelTests.Place(npc, "bp_soul_reserve_pair", 0, 1);
        var far = BackpackModelTests.Place(npc, "bp_focus", 3, 3);
        var left = BackpackModelTests.Place(npc, "bp_focus", 1, 3);
        var right = BackpackModelTests.Place(npc, "bp_focus", 2, 3);
        var scene = Start(npc, Character());
        try
        {
            var actor = scene.GetCombatants()[npc.Id];
            var bag = actor.Backpack;
            bag.ManaDustEnabled = true;
            var source = new BackpackCell(2, 2);
            StageCard Find(Card card) => actor.GetField().Single(c => c.Id == card.Id);
            BackpackCell Center(Card card) => BackpackCoordinates.ToCell(bag.GetCardPosition(card.Id)!.Value);
            Check(bag.ManaTargetDistance(source, Center(edge)) == 2 &&
                bag.ManaTargetDistance(source, Center(far)) == 2 &&
                bag.GetCardCells(edge.Id).Any(cell => BackpackCoordinates.Distance(cell, source) == 1) &&
                bag.SelectManaTarget(source, ElementType.Jin, [Find(far), Find(edge)]).Id == far.Id &&
                bag.SelectManaTarget(source, ElementType.Jin, [Find(edge), Find(left)]).Id == left.Id,
                "长牌边格更近仍按中心排序，同距取下方，中心更近者优先");
            bag.PlaceMana(source, ElementType.Jin);
            Check(bag.AssignManaAt(source, actor.GetField()).Id == left.Id && bag.HasManaDust(source) &&
                Find(right).LitCount == 0, "两个同距候选取左方，源格留尘");
        }
        finally { scene.Cleanup(); }
    }

    private static void ScanModeDraws()
    {
        // 同一对角色和同一个种子，只改主功法扫法，排除亲和与角色顺序的影响。
        var npc = BackpackModelTests.CreateNpc(5, 5, mainCell: new(2, 2));
        var other = Character();
        npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(3, "扫法补灵"));
        var method = NpcSystemBackpack.GetMainDefinition(npc.GetStageCardSnapshot());
        string Draw(BackpackScanMode mode)
        {
            method.ScanMode = mode;
            var scene = Start(npc, other, record: true);
            try
            {
                var owner = scene.GetCombatants()[npc.Id];
                var bag = owner.Backpack;
                int mp = owner.GetMp();
                var first = string.Join(" ", bag.Mana);
                int ticks = mode == BackpackScanMode.Outward ? 40 : 50;
                while (scene.CurrentTick < ticks - 1) scene.Tick();
                Check(owner.GetMp() == mp && bag.Round == 1, "首轮结束前不提前补灵");
                scene.Tick();
                Check(bag.Round == 2 && owner.GetMp() == mp - 3 && bag.Mana.Count == 6, "各扫法按本方实际轮长补灵");
                Check(scene.DrainPresentationEvents().Where(e => e.Kind == StagePresentationKind.ManaDrawPaid)
                    .Select(e => (e.Tick, e.NpcId, e.ManaDrawMp)).SequenceEqual([(0, npc.Id, 3), (ticks, npc.Id, 3)]),
                    "三种扫法均在开场和下一轮开始各记录一次实扣");
                return first + " / " + string.Join(" ", bag.Mana) + " / " + string.Join(" ", bag.RemoveMana(3, null, scene.Soul));
            }
            finally { scene.Cleanup(); }
        }
        var rows = Draw(BackpackScanMode.TopDown);
        var columns = Draw(BackpackScanMode.LeftToRight);
        var rings = Draw(BackpackScanMode.Outward);
        Check(columns == rows && rings == rows, $"同盘随机落格与移除顺序应一致。行 {rows} 列 {columns} 圈 {rings}");
    }

    private static void FeesAndPriority()
    {
        var a = Character();
        var b = Character();
        var mixed = Fixture(a, "fee-mixed", "1", new() { ["Huo"] = 1, ["None"] = 1 }, ["Active", "FaShu"], 0, 1);
        var generic = Fixture(a, "fee-generic", "1", new() { ["None"] = 1 }, ["Active", "FaShu"], 1, 0);
        var cheap = Fixture(a, "fee-large", "3", new() { ["Huo"] = 1 }, ["Active", "FaShu"], 2, 3);
        var costly = Fixture(a, "fee-small", "1", new() { ["Mu"] = 2 }, ["Active", "FaShu"], 2, 2);

        var scene = Start(a, b);
        var paid = new List<APIContext>();
        var listener = new DelegateEventListener((_, _, args) =>
        {
            var ctx = (APIContext)args;
            if (ctx.SourceCard.Id == mixed.Id) paid.Add(ctx);
        });
        EventMgr.Instance.RegisterEvent("generic-payment", "OnManaUsed", ScopeKey.Global, listener);
        try
        {
            var owner = scene.GetCombatants()[a.Id];
            StageCard Find(Card c) => owner.GetField().Single(current => current.Id == c.Id);
            var source = new BackpackCell(2, 0);
            Check(owner.Backpack.SelectManaTarget(source, ElementType.Huo, [Find(generic), Find(cheap)]) == Find(cheap),
                "远处缺火先于近处通用");
            Check(Charge(owner, Find(cheap), ElementType.Huo)
                && owner.Backpack.SelectManaTarget(source, ElementType.Huo, [Find(generic), Find(cheap)]) == Find(generic),
                "指定色填满之后才考虑通用");
            Check(Charge(owner, Find(costly), ElementType.Mu) && !Find(costly).HasActivationResources()
                && Charge(owner, Find(costly), ElementType.Mu), "一格卡可接收两枚木");
            var card = Find(mixed);
            Check(Charge(owner, card, ElementType.Mu) && !card.CanAcceptMana(ElementType.Mu)
                && Charge(owner, card, ElementType.Huo) && card.HasActivationResources(), "木先填通用，火留给本色");
            var ctx = new APIContext { Caster = owner, SourceCard = card, Scene = scene };
            ctx.Set("Domain", "Self"); ctx.Set("Element", "Huo"); ctx.Set("Amount", 1);
            StageBaseFunc.StripCardMana(ctx);
            Check(!card.CanAcceptMana(ElementType.Tu) && Charge(owner, card, ElementType.Huo), "剥离火后只剩指定火缺口");
            Check(owner.GetSp() == 7 && Find(cheap).HasActivationResources(), "SP 仍按各卡真实体量");
            while (scene.CurrentTick < 30) scene.Tick();
            Check(Find(costly).UseCount == 1 && Find(cheap).UseCount == 0, "一格高费卡在本行发动");
            scene.Tick();
            while (scene.CurrentTick < 40) scene.Tick();
            Check(Find(cheap).UseCount == 1 && Find(cheap).LitCount == 0, "三格低费卡等到末格才发动并清空");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnManaUsed", ScopeKey.Global, listener);
            scene.Cleanup();
        }
        Check(paid.Count == 1 && paid[0].GetValue("PaidHuo", 0) == 1 && paid[0].GetValue("PaidMu", 0) == 1
            && paid[0].GetValue("PaidNone", 0) == 0, "通用费用不覆盖实际支付的火、木");
    }

    private static void ArtifactPower()
    {
        var a = Character();
        var b = Character();
        var generic = Fixture(a, "power-generic", "1", new() { ["None"] = 1 }, ["FaBao"], 1, 3);
        var exact = Fixture(a, "power-exact", "1", new() { ["Huo"] = 1 }, ["FaBao"], 2, 3);
        ElementType Replay()
        {
            var scene = Start(a, b);
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                owner.AddModifier("ArtifactPower_Huo", 1);
                while (owner.Backpack.Round < 2) scene.Tick();
                var card = owner.GetField().Single(c => c.Id == generic.Id);
                Check(card.LitCount == 0 && owner.GetField().Single(c => c.Id == exact.Id).AssignedElements.Single().Equals(ElementType.Huo),
                    "直接供能优先给指定火");
                owner.RemoveModifier("ArtifactPower_Huo");
                owner.AddModifier("ArtifactPower_None", 2);
                while (owner.Backpack.Round < 3) scene.Tick();
                return card.AssignedElements.Single();
            }
            finally { scene.Cleanup(); }
        }
        var color = Replay();
        Check(color.IsBasic && color.Equals(Replay()), "不限色法宝供能按真实五行可重放");
    }

    private static void Settlement()
    {
        var a = Character(4);
        var b = Character();
        var oldWound = Fixture(a, "ordinary-wound", "1", new(), ["Passive", "Wound", "Resident"], 1, 0);
        var oldWoundPosition = a.GetBackpackCardPosition(oldWound.Id);
        var tempSpell = new CardDefine
        {
            ID = "temp-spell", SizeShape = "1", Keywords = ["Active", "FaShu", "Temp"], ManaCost = new() { ["Huo"] = 1 }
        };
        const System.Reflection.BindingFlags nonPublic = System.Reflection.BindingFlags.NonPublic;
        var createTemp = typeof(StageCard).GetMethod("CreateFromDefine", nonPublic | System.Reflection.BindingFlags.Static)!;
        a.Stats.SetBase("ShenShi", 4);
        Check(!APIMgr.Instance.Contains("DestroyCard")
            && typeof(StageCard).GetMethod("DestroyCard") == null, "销毁请求仅由关键词回调返回");
        using var probeLua = new NLua.Lua();
        using var ownHook = (NLua.LuaTable)probeLua.DoString(
            "return { OnLeave = function(self, ctx) self.called = true; return true end }")[0];
        StageCard survivingWound = null!;
        int earlyId = -1;
        int stayedId = -1;
        var opening = new DelegateEventListener((_, _, args) =>
        {
            var ctx = (APIContext)args;
            var owner = ctx.Caster;
            if (owner.Id != a.Id || owner.Backpack.Round != 1) return;
            owner.ReduceMP(owner.GetMp());
            var ordinary = owner.GetField().Single(c => c.Id == oldWound.Id);
            ordinary.env = ownHook;
            ordinary.ScanLuaHooks();
            ctx.Set("Domain", "Self"); ctx.Set("Size", 1); ctx.Set("Exact", true);
            StageBaseFunc.RemoveRandomWound(ctx);
            var temp = (StageCard)createTemp.Invoke(null, [tempSpell])!;
            var stayed = (StageCard)createTemp.Invoke(null, [tempSpell])!;
            earlyId = temp.Id;
            stayedId = stayed.Id;
            owner.AddStageCard(temp);
            owner.AddStageCard(stayed);
            owner.DealFieldChange();
            Check(CardMgr.Instance.GetById(earlyId) == null && CardMgr.Instance.GetById(stayedId) == null,
                "临时法术入场时没有世界实例");
            owner.RemoveStageCard(temp);
            owner.DealFieldChange();
            Check(!owner.GetField().Contains(temp) && !owner.Backpack.Placements.ContainsKey(earlyId)
                && owner.GetAllCards().Contains(temp), "离场先释放占格，实例留到下一 Tick 清理");
            owner.HandleHpZero(new DamageInfo(owner, null, owner, 1));
            owner.DealFieldChange();
            var newWound = owner.GetField().Single(c => c.IsWound);
            Check(newWound.DefineId != Exhausted && CardMgr.Instance.GetById(newWound.Id) == null,
                "普通轻伤直接创建为战斗实例");
            StageBaseFunc.RemoveRandomWound(ctx);
            owner.DealFieldChange();
            survivingWound = owner.AddWound(newWound.DefineId);
            owner.DealFieldChange();
        });
        EventMgr.Instance.RegisterEvent("mana-settle", "OnRoundStart", ScopeKey.Global, opening);
        try
        {
            var held = a.GetAllCardIds().ToArray();
            var trial = Start(a, b);
            try
            {
                var owner = trial.GetCombatants()[a.Id];
                var exhausted = owner.GetField().Single(c => c.DefineId == Exhausted);
                Check(owner.GetSp() == owner.GetSpMax() && owner.IsActive, "首张临时伤口在场时计入 SP");
                trial.Tick();
                Check(!owner.GetAllCardIds().Contains(earlyId) && owner.GetAllCards().All(c => c.Id != earlyId),
                    "下一 Tick 从本场卡组清除临时实例和编号");
                Check(ownHook["called"] is true && owner.GetAllCardIds().Contains(oldWound.Id)
                    && owner.GetAllCards().Any(c => c.Id == oldWound.Id), "普通卡离场后仍保留战斗实例");
                while (!trial.IsFinished) trial.Tick();
                Check(owner.Status == CombatantStatus.Defeated, "新增临时伤口先触发 SP 判负");
                Check(owner.GetAllCards().All(c => !c.IsTemp)
                    && !owner.GetAllCardIds().Contains(stayedId) && !owner.GetAllCardIds().Contains(exhausted.Id)
                    && !owner.Backpack.Placements.ContainsKey(stayedId) && !owner.Backpack.Placements.ContainsKey(exhausted.Id),
                    "战末清除仍在场的临时实例、编号和占格");
            }
            finally { trial.Cleanup(); }
            Check(held.SequenceEqual(a.GetAllCardIds()) && a.GetWeeklyWoundLoss() == 1 &&
                CardMgr.Instance.WoundSystem.GetData(survivingWound.Id) == null, "试战不改持有、备战或伤损");
            var result = CombatMgr.Instance.RunCombat(a, b);
            var retained = a.GetAllCards().Where(c => c.IsWound).ToArray();
            Check(retained.Length == 2 && retained.Contains(oldWound)
                && Equals(a.GetBackpackCardPosition(oldWound.Id), oldWoundPosition)
                && CardMgr.Instance.GetById(oldWound.Id) == oldWound,
                "在战中治愈的旧伤仍由世界角色持有并保留原卡位");
            var fresh = retained.Single(card => card != oldWound);
            Check(fresh.DefineId == survivingWound.DefineId && fresh.Id != survivingWound.Id
                && CardMgr.Instance.GetById(survivingWound.Id) == null,
                "两张同定义新伤治愈一张，世界只新建一张");
            foreach (int id in new[] { earlyId, stayedId })
                Check(!a.GetAllCardIds().Contains(id) && a.GetBackpackCardPosition(id) == null
                    && CardMgr.Instance.GetById(id) == null, "临时卡未带回世界");
            Func<int, int> unexpectedRandom = _ => throw new InvalidOperationException("重复结算不应重新抽取位置");
            Check(result.CommitToWorld([(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], unexpectedRandom) == "" &&
                a.GetAllCards().Count(c => c.IsWound) == 2 && a.GetWeeklyWoundLoss() == 2 &&
                a.HealthData.WoundLossWeeks == 0, "重复提交伤口不翻倍，战斗本身不额外扣健康");
        }
        finally { EventMgr.Instance.RemoveEvent("OnRoundStart", ScopeKey.Global, opening); }
    }
}
