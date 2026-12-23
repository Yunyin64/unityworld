-- 散炎灭元
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local target = self.m_Owner:GetTarget()
    if target then target:RemoveModifier("Element_Buff_Huo") end
end

return card
