-- 熔金化火
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatAffinityHuo(caller)
    return caller == self.m_Owner and 50 or 0
end

function card:OnModifierStatAffinityJin(caller)
    return caller == self.m_Owner and -30 or 0
end

return card
