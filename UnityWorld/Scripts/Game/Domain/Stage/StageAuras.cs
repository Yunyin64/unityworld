using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>光环要求指定对象的资源量严格低于上限的一半。</summary>
public sealed record ResourceBelowHalf(string Domain, string Resource);

public abstract partial class Stage
{
    // 不按 Tick 去重。同一 Tick 的不同批次可以跨过资源阈值。
    internal void RefreshAuras()
    {
        RefreshAuras(conditional: false);
        RefreshAuras(conditional: true);
    }

    // 常驻光环先更新资源上限，开场还要先补满，条件光环再读取这些值。
    private void RefreshAuras(bool conditional)
    {
        Dictionary<string, StageNpcModifier> desired = null;
        foreach (var owner in ActiveParticipants)
        {
            foreach (var card in owner.GetField())
            {
                if (!card.HasHook("BuildAura") || card.HasHook("CheckAura") != conditional || !card.HasFieldEffect)
                    continue;
                var values = card.EvaluateAura();
                if (values == null) continue;
                foreach (var modifier in values)
                    if (modifier.Owner.IsActive && modifier.HasValue)
                        (desired ??= new()).Add(modifier.StatSource, modifier);
            }
        }

        // 旧目标和败退角色也需要清理。在遍历结束后才改变持有的状态集合。
        foreach (var npc in OrderedParticipants)
            npc.RemoveStaleAuras(conditional, desired);
        if (desired == null) return;
        foreach (var modifier in desired.Values) modifier.Owner.ApplyAura(modifier);
    }
}

public partial class StageCard
{
    private List<StageNpcModifier> fixedAura;
    private StageNpc auraTarget;

    internal ResourceBelowHalf? AuraCondition { get; private set; }

    // 只有带缩放的脚本需要重新组装数值，固定光环可复用同一目标的构建结果。
    internal List<StageNpcModifier> EvaluateAura()
    {
        APIContext context = null;
        if (this.HasHook("CheckAura"))
        {
            context = CreateCtx();
            bool matches = this.CallLuaHook<bool>("CheckAura", env, context);
            AuraCondition = context.Get<ResourceBelowHalf>("AuraCondition");
            if (!matches) return null;
        }
        var target = Owner.GetTarget();
        if (fixedAura != null && target == auraTarget) return fixedAura;
        fixedAura = null;
        context ??= CreateCtx();
        this.CallLuaHook<object>("BuildAura", env, context);
        if (env["DynamicAura"] is not true)
        {
            fixedAura = context.SubmittedAuras;
            auraTarget = target;
        }
        return context.SubmittedAuras;
    }

    internal void ForgetAura(StageNpcModifier modifier)
    {
        if (fixedAura?.Exists(item => item.StatSource == modifier.StatSource) == true) fixedAura = null;
    }
}

public partial class StageNpc
{
    internal void RemoveStaleAuras(bool conditional, Dictionary<string, StageNpcModifier> desired)
    {
        List<StageNpcModifier> removed = null;
        foreach (var modifier in Modifiers)
        {
            var source = modifier.SourceCard;
            if (source == null || source.HasHook("CheckAura") != conditional) continue;
            if (desired == null || !desired.ContainsKey(modifier.StatSource))
                (removed ??= []).Add(modifier);
        }
        if (removed != null)
            foreach (var modifier in removed) RemoveAura(modifier);
    }

    internal void ApplyAura(StageNpcModifier submitted)
    {
        var modifier = Modifiers.Find(item => item.StatSource == submitted.StatSource);
        if (modifier == submitted) return;
        bool adding = modifier == null;
        modifier ??= submitted;
        if (!modifier.CommitAura(submitted)) return;
        if (!adding) Stats.RemoveModifiersBySource(modifier.StatSource);
        modifier.ApplyStats(Stats);
        if (adding)
        {
            Modifiers.Add(modifier);
            Scene.ObserveBuff(modifier);
        }
        else Scene.RecordBuff(modifier);
        Scene.RecordLimits(this);
    }

    private void RemoveAura(StageNpcModifier modifier)
    {
        Modifiers.Remove(modifier);
        modifier.SourceCard.ForgetAura(modifier);
        Stats.RemoveModifiersBySource(modifier.StatSource);
        Scene.RecordBuff(modifier, removed: true);
        Scene.RecordLimits(this);
        modifier.ReleaseAuraScript();
    }

    internal void ClearAuras()
    {
        foreach (var modifier in Modifiers.Where(m => m.SourceCard != null).ToArray()) RemoveAura(modifier);
    }
}
