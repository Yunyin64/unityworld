local card = setmetatable({}, { __index = CardBase })

function card:OnHeal(event)
    if event.Caster == self.m_Owner then
        GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 3)
    end
end

return card
