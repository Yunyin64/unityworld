-- 厚德载物。每段重读层数，不持有额外的抗性状态。
local card = setmetatable({}, { __index = CardBase })

function card:ModifyDamageIn(ctx)
    local hit = ctx:GetObject("DamageInfo")
    hit.Damage = hit.Damage - CountElementStacks(ctx, self.m_Owner, "Self", "Element_Buff_Tu")
end

return card
