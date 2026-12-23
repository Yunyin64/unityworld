-- 结缘环
local card = setmetatable({}, { __index = CardBase })

function card:OnModifierStatJiYuan(caller)
    return caller == self.m_Owner and 1 or 0
end

return card
