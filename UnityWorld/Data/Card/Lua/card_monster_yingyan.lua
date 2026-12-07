local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Ci_DamageOut_Changed", 2, -1)
end

return card
