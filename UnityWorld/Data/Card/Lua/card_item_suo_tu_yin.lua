-- 锁土印
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatAffinityTu(caller)
    return caller == self.m_Owner:GetTarget() and -3 or 0
end

return card
