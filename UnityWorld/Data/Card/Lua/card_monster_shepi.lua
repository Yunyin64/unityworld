local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    GainShield(ctx, "Self", 4)
end

return card
