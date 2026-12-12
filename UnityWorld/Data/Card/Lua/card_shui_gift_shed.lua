local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 2)
end

function card:OnShieldExhausted(event)
    if event.Caster == self.m_Owner then
        Charge(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 8)
    end
end

return card
