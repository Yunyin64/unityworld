-- 锁水印
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatAffinityShui(caller)
    return caller == self.m_Owner:GetTarget() and -3 or 0
end

return card
