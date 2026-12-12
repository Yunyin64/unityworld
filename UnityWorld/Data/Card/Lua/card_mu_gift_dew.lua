local card = setmetatable({}, { __index = CardBase })

function card:OnDamage(event)
    if event.Caster == self.m_Owner then
        Haste(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 5)
    end
end

return card
