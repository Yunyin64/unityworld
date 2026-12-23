-- 散锐灭元
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local target = self.m_Owner:GetTarget()
    if target then target:RemoveModifier("Element_Buff_Jin") end
end

return card
