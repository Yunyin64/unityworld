-- 锁火印
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatAffinityHuo(caller)
    return caller == self.m_Owner:GetTarget() and -3 or 0
end

return card
