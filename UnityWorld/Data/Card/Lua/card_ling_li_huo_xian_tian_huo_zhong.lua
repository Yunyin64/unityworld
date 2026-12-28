-- 先天火种
local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    AddElementBuff(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", "Huo", false, 5)
end

return card
