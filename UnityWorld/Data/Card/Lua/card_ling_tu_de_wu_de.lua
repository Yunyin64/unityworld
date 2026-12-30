-- 武德。只看本次正式对拼的胜方招式。
local card = setmetatable({}, { __index = CardBase })

function card:OnContestOverflow(event)
    if not CheckContestOutcome(event, self.m_Owner, "Win", "Attack", "Any") then return end
    AddElementBuff(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", "Tu", false, 1)
end

return card
