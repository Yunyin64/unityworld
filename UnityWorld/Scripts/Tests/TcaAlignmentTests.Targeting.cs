using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifySelectors(Lua lua, CombatNpc owner, CombatNpc opponent)
    {
        var ctx = new APIContext { Scene = owner.Scene, Caster = owner, SourceCard = owner.GetField()[0] };
        using var select = lua.GetFunction("SelectCards");
        var all = (List<CombatCard>)select.Call(ctx, "All")[0];
        Check(all.SequenceEqual(owner.GetField()), "选中全部己方场上卡");
        all.Clear();
        Check(owner.GetField().Count > 1, "修改结果不会修改场上列表");
        var enemies = (List<CombatCard>)select.Call(ctx, "TargetAll")[0];
        Check(enemies.SequenceEqual(opponent.GetField()), "对手全选只返回该对手场上卡");
        var random = (List<CombatCard>)select.Call(ctx, "TargetRandom")[0];
        Check(random.Count == 1 && enemies.Contains(random[0]), "随机选取一张真实对手卡");
        var picked = random[0];
        random.Clear();
        Check(APIMgr.Instance.GetTargetCard("Selected", ctx).SequenceEqual([picked]),
            "选中的随机卡交给动作使用，无需再随机且不受返回副本影响");
        ctx.Caster = null;
        Check(((List<CombatCard>)select.Call(ctx, "TargetAll")[0]).Count == 0
            && APIMgr.Instance.GetTargetCard("Selected", ctx).Count == 0, "空目标清除之前的选中目标");
    }

    private static void VerifyWoundSelection(Lua lua, CombatNpc owner)
    {
        var ctx = new APIContext { Caster = owner, Scene = owner.Scene };
        using var remove = lua.GetFunction("RemoveRandomWound");
        var small = owner.AddWound("bp_wound_small");
        owner.DealFieldChange();
        remove.Call(ctx, "Self", 2, true);
        owner.DealFieldChange();
        Check(owner.GetField().Contains(small), "精确移除 2 格伤口时保留 1 格伤口");
        var listenerCard = owner.GetField().First(card => !card.GetKeywords().Contains("Wound"));
        string condition = ConditionDefineMgr.Instance.Get("cond_source_has_keyword").LuaTemplate.Replace("{Keyword}", "Wound");
        using var checkWound = (LuaFunction)lua.DoString("return function(ctx) return " + condition + " end")[0];
        bool checkedLeave = false;
        var listener = new DelegateEventListener((_, _, args) =>
        {
            var left = (APIContext)args;
            if (left.SourceCard != small) return;
            var query = left.CreateContextFromCard(listenerCard, owner.Scene);
            Check(query.SourceCard == listenerCard && (bool)checkWound.Call(query)[0] && (bool)checkWound.Call(left)[0],
                "监听者在自己的执行上下文中检查的仍是离场伤势卡");
            checkedLeave = true;
        });
        EventMgr.Instance.RegisterEvent("tca-source-wound", "OnCardLeave", ScopeKey.Global, listener);
        try
        {
            remove.Call(ctx, "Self", 2, false);
            owner.DealFieldChange();
            Check(checkedLeave && !(bool)checkWound.Call(new APIContext { SourceCard = small })[0] &&
                !(bool)checkWound.Call(new APIContext { EventId = 1, EventName = "OnDamage" }
                    .CreateContextFromCard(small, owner.Scene))[0], "无事件及无卡来源的伤害都不会拿本卡代替事件来源");
        }
        finally { EventMgr.Instance.RemoveEvent("OnCardLeave", ScopeKey.Global, listener); }
        Check(!owner.GetField().Contains(small), "至多 2 格的移除可选择 1 格伤口");
    }
}
