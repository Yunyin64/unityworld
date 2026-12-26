-- 凡兽诀
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatQiXue(caller)
    return caller == self.m_Owner and 1 or 0
end

return card
