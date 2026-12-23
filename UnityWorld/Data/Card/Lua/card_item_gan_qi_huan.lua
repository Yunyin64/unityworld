-- 感气环
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatQiGan(caller)
    return caller == self.m_Owner and 1 or 0
end

return card
