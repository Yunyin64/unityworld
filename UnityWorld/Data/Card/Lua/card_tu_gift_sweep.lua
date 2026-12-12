local card = setmetatable({}, { __index = CardBase })

-- 同一场内逐格累计，未满三格的余数带到下一轮。
function card:OnManaDustCleared(event)
    if event.Caster ~= self.m_Owner then return end
    self.swept = (self.swept or 0) + 1
    if self.swept < 3 then return end
    self.swept = 0
    GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 2)
end

return card
