using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

public partial class StageNpcModifier
{
    // 只有来源卡维持的实例持有此引用，普通状态仍由正式定义创建。
    internal StageCard SourceCard { get; private set; }
    internal List<(string BuffId, int Amount)> Effects { get; private set; }

    internal static StageNpcModifier CreateDynamic() => new()
    {
        Duration = -1, ExpirePolicy = ExpirePolicy.Never, CurrentStack = 1,
        StatModifiers = [], Effects = []
    };

    // 直到提交才绑定受益者。同一卡对同一目标显式提交的几枚状态各有自己的属性来源。
    internal void SetAuraSource(StageCard source, StageNpc owner, int index)
    {
        SourceCard = source;
        Owner = owner;
        SourceId = source.Id.ToString();
        DisplayName = source.DisplayName;
        DefineId = "aura:" + source.DefineId;
        Id = StatSource = $"aura:{source.Id}:{owner.Id}:{index}";
    }

    internal bool HasValue => StatModifiers.Any(item => item.Value != 0) || Effects.Any(item => item.Amount != 0);

    // 首次挂载直接使用 Lua 提交的实例。缩放变化时保留在场实例及它的观察编号。
    internal bool CommitAura(StageNpcModifier submitted)
    {
        bool hooksChanged = Effects.Count != 0;
        if (!ReferenceEquals(this, submitted))
        {
            hooksChanged = !Effects.SequenceEqual(submitted.Effects);
            if (!hooksChanged && StatModifiers.SequenceEqual(submitted.StatModifiers)) return false;
            StatModifiers = submitted.StatModifiers;
            Effects = submitted.Effects;
        }
        auraValue = null;
        if (hooksChanged) BindDynamicHooks();
        return true;
    }

    private void BindDynamicHooks()
    {
        ReleaseAuraScript();
        if (Effects.Count == 0) return;
        env = LuaMgr.Instance.LoadAuraScript(this);
        this.ScanLuaHooks();
    }

    internal void ReleaseAuraScript()
    {
        foreach (var hook in LuaHooks.Values) hook.Dispose();
        LuaHooks.Clear();
        env?.Dispose();
        env = null;
    }

    // 同一份效果在数值变化前共用值副本，避免重复读取产生虚假的状态变化。
    private StageAuraValue? auraValue;
    internal StageAuraValue AuraValue => auraValue ??= StageAuraValue.From(this);
}
