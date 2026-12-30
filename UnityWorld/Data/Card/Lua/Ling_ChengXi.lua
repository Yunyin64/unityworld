-- 乘隙诀
local card = setmetatable({}, { __index = CardBase })

function card:OnContestOverflow(event)
    if not (CheckContestOutcome(event, self.m_Owner, "Win", "Any", "Any")) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Target", "Defend_Changed_Once", -2, -1, 0)
end

return card
