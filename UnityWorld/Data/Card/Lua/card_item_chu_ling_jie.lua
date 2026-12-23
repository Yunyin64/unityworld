-- 储灵戒
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatMpMax(caller)
    return caller == self.m_Owner and 5 or 0
end

return card
