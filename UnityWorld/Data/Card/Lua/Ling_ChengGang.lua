-- 乘罡诀
local card = setmetatable({}, { __index = CardBase })

function card:OnContestOverflow(event)
    if not (CheckContestOutcome(event, self.m_Owner, "Win", "Any", "Any")) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    GainShield(ctx, "Self", 2)
end

return card
