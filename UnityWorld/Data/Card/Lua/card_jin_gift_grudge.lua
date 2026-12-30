local card = setmetatable({}, { __index = CardBase })

-- 平局与无人接招均不记仇。
function card:OnContestOverflow(event)
    if CheckContestOutcome(event, self.m_Owner, "Lose", "Any", "Any") then
        local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
        AddNpcBuff(ctx, "Self", "Attack_Changed_Once", 3, -1)
    end
end

return card
