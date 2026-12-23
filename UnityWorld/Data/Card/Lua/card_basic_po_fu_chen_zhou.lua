-- 破釜沉舟
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local before = self.m_Owner.ShieldValue
    if before == 0 then return end
    ArmorBreak(ctx, "Self", before)
    local removed = before - self.m_Owner.ShieldValue
    if removed > 0 then AddNpcBuff(ctx, "Self", "Attack_Changed_Once", removed, -1, 0) end
end

return card
