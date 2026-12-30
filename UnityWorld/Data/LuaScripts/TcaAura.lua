-- 每次 BuildAura 都有独立的 ctx。只合并本次按同一目标拼装的 TCA 效果。
-- Apply 只提交引用，所有片段写完、BuildAura 返回后才挂载。
function GetOrCreateAuraModifier(ctx, domain)
    local key = "TcaAura." .. domain
    local modifier = ctx:GetObject(key)
    if modifier == nil then
        modifier = CreateAuraModifier(ctx)
        ctx:Set(key, modifier)
        ApplyAuraModifier(ctx, domain, modifier)
    end
    return modifier
end

function AddAuraStat(ctx, domain, statId, amount, modifierType)
    local modifier = GetOrCreateAuraModifier(ctx, domain)
    AddModifierStat(ctx, modifier, statId, amount, modifierType)
end

function AddAuraEffect(ctx, domain, buffId, amount)
    local modifier = GetOrCreateAuraModifier(ctx, domain)
    AddModifierEffect(ctx, modifier, buffId, amount)
end
