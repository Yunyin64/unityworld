-- 厚土。招架与格挡分开结算。
local card = setmetatable({}, { __index = CardBase })

function card:OnContestOverflow(event)
    if not CheckContestOutcome(event, self.m_Owner, "Win", "Block", "Any") then return end
    GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", event:GetObject("Overflow"))
end

return card
