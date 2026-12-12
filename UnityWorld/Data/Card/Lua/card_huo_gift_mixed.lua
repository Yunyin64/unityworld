local card = setmetatable({}, { __index = CardBase })

-- 通用费用按实际支付的五行计色。
function card:OnManaUsed(event)
    if event.Caster == self.m_Owner and CheckManaUsed(event, "Kinds", 2) then
        GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 4)
    end
end

return card
