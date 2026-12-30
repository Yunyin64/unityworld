-- 镇元印
local card = setmetatable({}, { __index = CardBase })

function card:CheckAura(ctx)
    return CheckResourceBelowHalf(ctx, self.m_Owner, "Self", "MP")
end

function card:BuildAura(ctx)
    AddAuraStat(ctx, "Self", "ManaDrawCost", -1, "Flat")
    AddAuraEffect(ctx, "Self", "Tu_Changed", 1)
end

return card
