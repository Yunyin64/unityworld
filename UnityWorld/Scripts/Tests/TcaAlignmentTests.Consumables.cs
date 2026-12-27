using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyAmmoInstances()
    {
        VerifyResponseAmmo();
        var definition = new CardDefine { ID = "bp_focus", SizeShape = "1", AmountMax = 3, Keywords = ["Active", "FaShu", "Amount"] };
        var worldCard = CardMgr.Instance.InstantiateFromDefine(definition);
        worldCard.Stats.AddModifier("AmountMaxAdd", StatModifier.Flat(1, "world-ammo-test"));
        var first = StageCard.CreateFromData(worldCard);
        var second = StageCard.CreateFromData(CardMgr.Instance.InstantiateFromDefine(definition));
        first.AddCardBuff(CardModifier.StatBuff("ammo-test", "AmountMaxAdd", 1));
        first.ConsumeAmount(2);
        first.ConsumeAmount(-1);
        Check(first.CurrentAmount == 2 && first.GetAmountMax() == 5 && second.CurrentAmount == 3,
            "同名卡各有余弹，有效上限含修正，非正扣量无效");
        first.ConsumeAmount(int.MaxValue);
        Check(first.IsAmount && !first.HasAmount && first.RefillAmount(int.MaxValue) == 5 &&
            first.RefillAmount(1) == 0 && StageCard.CreateFromData(worldCard).CurrentAmount == 4,
            "空弹可补至上限，新战斗从满弹开始");
        definition.Keywords = ["Active", "FaShu"];
        var plain = StageCard.CreateFromData(CardMgr.Instance.InstantiateFromDefine(definition));
        plain.ConsumeAmount();
        Check(!plain.IsAmount && plain.CurrentAmount == -1 && plain.RefillAmount(3) == 0,
            "普通卡不产生弹药");
    }

    private static void VerifyResponseAmmo()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var world = BackpackModelTests.Place(a, "bp_focus", 1, 0);
        world.AddKeyword("Amount");
        world.BaseData.AmountMax = 1;
        var scene = new CombatStage();
        scene.Init(7341, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 100);
        scene.PreStart();
        scene.Start();
        var owner = scene.GetCombatants()[a.Id];
        var card = owner.GetField().Single(c => c.Id == world.Id);
        CardMgr.Instance.KeywordSystem.Initialize(card, ["Response", "FaShu", "Amount"]);
        card.env["ResponseTrigger"] = "OnShieldExhausted";
        void BreakShield()
        {
            owner.ChangeShield(1);
            owner.ChangeShield(-owner.ShieldValue);
        }
        card.TryChargeMana(ElementType.Jin);
        card.Freeze();
        BreakShield();
        Check(card.CurrentAmount == 1 && card.LitCount == 1 && card.UseCount == 0, "冻结错过事件不扣弹");
        card.Thaw();
        BreakShield();
        Check(card.CurrentAmount == 0 && card.ApplyCount == 1 && owner.ShieldValue == 2, "响应支付最后一发，完成本次效果");
        card.TryChargeMana(ElementType.Jin);
        BreakShield();
        Check(card.RefillAmount(1) == 1 && card.LitCount == 1 && card.CurrentAmount == 1 && card.UseCount == 1,
            "空弹不能响应，补弹不重放旧破盾");
        BreakShield();
        Check(card.UseCount == 2 && card.CurrentAmount == 0, "新事件允许再次支付");
        scene.Cleanup();
    }

    private static void VerifyAmmoScan(Lua lua, bool flexible)
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        a.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "ammo-scan"));
        b.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "ammo-scan"));
        var world = BackpackModelTests.Place(a, "bp_focus", 1, 0);
        CardMgr.Instance.KeywordSystem.Initialize(world, ["FaBao", "Amount"]);
        if (flexible) world.AddKeyword("Flexible");
        world.BaseData.AmountMax = 3;
        var right = BackpackModelTests.Place(a, "bp_focus", 2, 0);
        right.BaseData.StackMax = 3;
        var attack = BackpackModelTests.Place(a, "bp_attack", 1, 1);
        attack.AddKeyword("Amount");
        attack.BaseData.AmountMax = 1;
        var scene = new CombatStage();
        using var refill = lua.GetFunction("RefillAmmo");
        using var empty = lua.GetFunction("CheckAmmoExhausted");
        using var keyword = lua.GetFunction("HasKeyword");
        var exits = new List<(int Card, bool Freed)>();
        var lastAmmo = new List<int>();
        var leave = new DelegateEventListener((_, _, args) =>
        {
            var ctx = (APIContext)args;
            exits.Add((ctx.SourceCard.Id, ctx.Caster.Backpack.GetCardCells(ctx.SourceCard.Id).Count == 0 &&
                !ctx.Caster.GetField().Contains(ctx.SourceCard)));
        });
        var spent = new DelegateEventListener((_, _, args) => lastAmmo.Add(((APIContext)args).SourceCard.Id));
        EventMgr.Instance.RegisterEvent("ammo-flex", "OnFlexible", ScopeKey.Global, leave);
        EventMgr.Instance.RegisterEvent("ammo-empty", "OnAmmoExhausted", ScopeKey.Global, spent);
        scene.Init(7358, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 300);
        try
        {
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            StageCard Find(Card original) => owner.GetField().Single(card => card.Id == original.Id);
            var artifact = Find(world);
            var spell = Find(attack);
            void Charge(StageCard card)
            {
                var cell = owner.Backpack.EmptyCells()[0];
                var element = card.GetManaCost().Keys.Single();
                owner.Backpack.PlaceMana(cell, element);
                Check(owner.Backpack.TryAssign(cell, card), "匹配灵元可交给在场卡");
            }
            void To(int tick)
            {
                while (!scene.IsFinished && scene.CurrentTick < tick) scene.Tick();
            }
            var query = new APIContext { Caster = owner, SourceCard = artifact, Scene = scene };
            using var script = (LuaTable)lua.DoString("return {OnAmmoProbe = function(self,ctx) self.hits = (self.hits or 0) + 1 end}")[0];
            artifact.env = script;
            artifact.ScanLuaHooks();
            Check(!Find(right).HasConsume, "只配置 StackMax 不会在战斗中派生 Consume");
            Charge(spell);
            spell.Freeze();
            foreach (int tick in new[] { 10, 60, 110 })
            {
                Charge(artifact);
                To(tick);
                Check(artifact.Phase == StageCardPhase.Active && artifact.CurrentAmount == 2 - (tick - 10) / 50,
                    "激活或成功续期只支付一发，最后一发保持 Active");
                if (tick == 10)
                {
                    for (int i = 0; i < 3; i++) scene.TriggerEvent("OnAmmoProbe", query);
                    Check(Convert.ToInt32(script["hits"]) == 3 && artifact.CurrentAmount == 2,
                        "法宝激活期内每次响应卡面效果都不再扣弹");
                    To(20);
                    Check(spell.CurrentAmount == 1 && spell.LitCount == 1 && spell.UseCount == 0, "冻结扫描不扣弹");
                }
                if (tick == 60)
                {
                    To(70);
                    Check(owner.PendingSlot?.SourceCard == spell && spell.CurrentAmount == 0, "法术入槽付一发");
                }
            }
            Check(spell.ApplyCount == 1, "零弹仍打完最后一击");
            Charge(artifact);
            Charge(Find(right));
            Check((bool)empty.Call(query, artifact)[0] && !(bool)empty.Call(query, Find(right))[0] &&
                (bool)keyword.Call(query, artifact, "Amount")[0] && !(bool)keyword.Call(query, Find(right), "Amount")[0],
                "空弹、无弹药机制、关键词条件均针对显式传入的卡");
            artifact.AddKeyword("ModProbe");
            Check((bool)keyword.Call(query, artifact, "ModProbe")[0] && !(bool)keyword.Call(query, spell, "ModProbe")[0],
                "Mod 关键词条件区别本卡与事件来源");
            artifact.RemoveKeyword("ModProbe");
            Check(lastAmmo.Count(id => id == artifact.Id) == 1 && exits.Count == 0,
                "最后一次续期只报弹药耗尽，仍在场");
            if (flexible)
            {
                refill.Call(query, "Self", 1);
                Check(!(bool)empty.Call(query, artifact)[0] && artifact.LitCount == 1, "补弹立即解除空弹，蓄灵保留");
                To(160);
                Check(artifact.Phase == StageCardPhase.Active && artifact.CurrentAmount == 0 &&
                    lastAmmo.Count(id => id == artifact.Id) == 2 && exits.Count == 0, "到期前补一发，继续完整维持一期");
                Charge(artifact);
                To(210);
                Check(exits.SequenceEqual([(artifact.Id, true)]) && Find(right).UseCount == 1,
                    "灵活法宝失活后实际离场，右侧卡能取得本行额度");
                return;
            }
            To(160);
            Check(artifact.LitCount == 1 && artifact.Phase == StageCardPhase.Fulling &&
                Find(right).UseCount == 1, "空弹法宝续期失败，保留点亮并给同行右侧卡留出额度");
            Check(artifact.RefillAmount(1) == 1 && artifact.Phase == StageCardPhase.Fulling, "补弹不直接激活法宝");
            To(210);
            Check(artifact.UseCount == 4 && artifact.CurrentAmount == 0 && artifact.Phase == StageCardPhase.Active,
                "补弹后的下一次成功扫描可再激活");
            owner.RemoveStageCard(artifact);
            owner.DealFieldChange();
            owner.AddStageCard(artifact);
            owner.DealFieldChange();
            Check(artifact.CurrentAmount == 0 && owner.GetField().Contains(artifact), "同场重入不会重新装满");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnFlexible", ScopeKey.Global, leave);
            EventMgr.Instance.RemoveEvent("OnAmmoExhausted", ScopeKey.Global, spent);
            scene.Cleanup();
        }
    }

    private static void VerifyRemovalOrder(Lua lua)
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        // 两格法术：事件监听时可直接核实两个格子和 2 SP 都已腾出。
        var source = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "bp_attack", SizeShape = "2", ManaCost = new() { ["Jin"] = 2 },
            Keywords = ["Active", "FaShu", "Amount", "Flexible"], AmountMax = 1
        });
        a.GainCard(source);
        a.PlaceBackpackCardInternal(source.Id, 1, 1);
        var listener = BackpackModelTests.Place(a, "bp_focus", 4, 3);
        var scene = new CombatStage();
        scene.Init(7360, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 30);
        var reasons = new List<string>();
        var releases = new List<(int Sp, int Cells)>();
        var leave = new DelegateEventListener((_, _, args) => reasons.Add(((APIContext)args).GetStringValue("RemovalReason")));
        var flexible = new DelegateEventListener((_, _, args) =>
        {
            var ctx = (APIContext)args;
            releases.Add((ctx.Caster.GetSp(), ctx.Caster.Backpack.GetCardCells(ctx.SourceCard.Id).Count));
        });
        EventMgr.Instance.RegisterEvent("removal-order", "OnCardLeave", ScopeKey.Global, leave);
        EventMgr.Instance.RegisterEvent("flex-order", "OnFlexible", ScopeKey.Global, flexible);
        try
        {
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            var card = owner.GetField().Single(c => c.Id == source.Id);
            var ctx = new APIContext { Caster = owner, SourceCard = card, Scene = scene };
            // 与实卡脚本走同一场上事件分派；从 Lua 观察离场后的格子与 SP。
            var watcher = owner.GetField().Single(c => c.Id == listener.Id);
            using var watchScript = (LuaTable)lua.DoString("""
                return { OnFlexible = function(self, ctx)
                    self.sp = ctx.Caster:GetSp()
                    self.cells = ctx.Caster.Backpack:GetCardCells(ctx.SourceCard.Id).Count
                end }
                """)[0];
            watcher.env = watchScript;
            watcher.ScanLuaHooks();
            using var remove = lua.GetFunction("RemoveCard");
            int remainingSp = owner.GetSp() - 2;
            Check(owner.Backpack.GetCardCells(card.Id).Count == 2, "两格测试卡实际占两格");
            remove.Call(ctx, "Self", "Effect");
            card.ConsumeAmount();
            owner.DealFieldChange();
            Check(reasons.SequenceEqual(["Effect"]) && releases.Count == 0 && watchScript["sp"] == null,
                "外部移除先入队时，即使灵活也提交了请求，仍只报告普通离场");
            owner.AddStageCard(card);
            owner.DealFieldChange();
            card.RefillAmount(1);
            card.ConsumeAmount();
            remove.Call(ctx, "Self", "Effect");
            Check(releases.Count == 0 && owner.GetSp() > remainingSp, "灵活的离场请求尚未释放 SP");
            owner.DealFieldChange();
            Check(reasons.SequenceEqual(["Effect", "Flexible"]) && releases.SequenceEqual([(remainingSp, 0)]) &&
                Convert.ToInt32(watchScript["sp"]) == remainingSp && Convert.ToInt32(watchScript["cells"]) == 0,
                "灵活先提交时只触发一次，监听者可使用已经腾出的格子和 SP");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnCardLeave", ScopeKey.Global, leave);
            EventMgr.Instance.RemoveEvent("OnFlexible", ScopeKey.Global, flexible);
            scene.Cleanup();
        }
    }

    private static void VerifyLastArtifactAtTimeout()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var source = BackpackModelTests.Place(a, "bp_focus", 1, 0);
        CardMgr.Instance.KeywordSystem.Initialize(source, ["FaBao", "Amount", "Flexible"]);
        source.BaseData.AmountMax = 1;
        var scene = new CombatStage();
        scene.Init(7362, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 11);
        try
        {
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            var card = owner.GetField().Single(c => c.Id == source.Id);
            var cell = owner.Backpack.EmptyCells()[0];
            var element = card.GetManaCost().Keys.Single();
            owner.Backpack.PlaceMana(cell, element);
            owner.Backpack.TryAssign(cell, card);
            while (scene.CurrentTick < 10) scene.Tick();
            Check(card.Phase == StageCardPhase.Active && card.CurrentAmount == 0 && owner.GetField().Contains(card),
                "最后一发激活后仍占位并生效");
            scene.Tick();
            Check(scene.IsFinished && !owner.GetField().Contains(card), "战斗在下次扫描前结束，灵活法宝完成离场");
        }
        finally { scene.Cleanup(); }
    }

    private static void VerifyDefeatedPending()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var source = BackpackModelTests.Place(a, "bp_attack", 1, 0);
        source.AddKeyword("Amount");
        source.AddKeyword("Flexible");
        source.BaseData.AmountMax = 1;
        var scene = new CombatStage();
        scene.Init(7361, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 100);
        var owner = scene.GetCombatants()[a.Id];
        var opponent = scene.GetCombatants()[b.Id];
        var defeats = new List<(StageNpc Caster, bool Finished, bool PendingCancelled)>();
        int? hpAtWound = null;
        var listener = new DelegateEventListener((_, _, args) =>
        {
            if (args is not APIContext ctx || ctx.Scene != scene) return;
            defeats.Add((ctx.Caster, scene.IsFinished, owner.PendingSlot == null));
            opponent.AddDamage(new DamageInfo(null, null, opponent, opponent.GetHp()));
        });
        var woundListener = new DelegateEventListener((_, _, args) =>
        {
            if (args is not APIContext ctx || ctx.Scene != scene || ctx.Caster != opponent) return;
            hpAtWound = opponent.GetHp();
            opponent.AddDamage(new DamageInfo(null, null, opponent, 1));
        });
        EventMgr.Instance.RegisterEvent("tca-defeated-pending", "OnDefeated", ScopeKey.Global, listener);
        EventMgr.Instance.RegisterEvent("tca-defeated-wound-follow-up", "OnWoundGained", ScopeKey.Global, woundListener);
        try
        {
            scene.PreStart();
            scene.Start();
            var card = owner.GetField().Single(c => c.Id == source.Id);
            var cell = owner.Backpack.EmptyCells()[0];
            var element = card.GetManaCost().Keys.Single();
            owner.Backpack.PlaceMana(cell, element);
            owner.Backpack.TryAssign(cell, card);
            while (scene.CurrentTick < 10) scene.Tick();
            Check(owner.PendingSlot?.SourceCard == card && owner.GetField().Contains(card), "耗尽后待发期间仍占场");
            owner.Stats.AddModifier("SpMax", StatModifier.Override(1, "defeat-test"));
            scene.Tick();
            Check(!owner.IsActive && owner.PendingSlot == null && card.ApplyCount == 0 &&
                !owner.GetField().Contains(card), "败退取消待发，交给原卡灵活收尾，不伪造 Apply");
            Check(defeats.SequenceEqual([(owner, false, true)]), "最后一名敌人取消待发后、战果锁定前只发一次败退事件");
            Check(scene.IsFinished && hpAtWound > 1 && opponent.GetHp() == hpAtWound - 1,
                "败退回调造成的伤口和伤口回调追加的伤害都在战果锁定前结算");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnDefeated", ScopeKey.Global, listener);
            EventMgr.Instance.RemoveEvent("OnWoundGained", ScopeKey.Global, woundListener);
            scene.Cleanup();
        }

        VerifyOpeningDefeats();
    }

    private static void VerifyOpeningDefeats()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var scene = new CombatStage();
        scene.Init(7361, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 100);
        var first = scene.GetCombatants()[a.Id];
        var second = scene.GetCombatants()[b.Id];
        var defeats = new List<(int NpcId, int Tick, bool BothDefeated)>();
        var listener = new DelegateEventListener((_, _, args) =>
        {
            if (args is APIContext ctx && ctx.Scene == scene)
                defeats.Add((ctx.Caster.Id, scene.CurrentTick, !first.IsActive && !second.IsActive));
        });
        EventMgr.Instance.RegisterEvent("tca-opening-defeats", "OnDefeated", ScopeKey.Global, listener);
        try
        {
            scene.PreStart();
            first.Stats.AddModifier("SpMax", StatModifier.Override(0, "defeat-test"));
            second.Stats.AddModifier("SpMax", StatModifier.Override(0, "defeat-test"));
            scene.Start();
            scene.Tick();
            Check(defeats.SequenceEqual([(Math.Min(first.Id, second.Id), 0, true), (Math.Max(first.Id, second.Id), 0, true)]),
                "开场同批败退先提交双方状态，再按角色顺序各通知一次");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnDefeated", ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }

}
