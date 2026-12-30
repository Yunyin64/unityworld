-- 地脉灵枢。位移事件的 Caster 是被移动卡的持有者。
local card = setmetatable({}, { __index = CardBase })

function card:OnCardDisplaced(event)
    if event.Caster ~= self.m_Owner then return end
    RecoverMP(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 1)
end

return card
