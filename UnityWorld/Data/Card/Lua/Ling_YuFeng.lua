-- 御风诀
local card = setmetatable({}, { __index = CardBase })

function card:OnRoundStart(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Haste(ctx, "Self", 10)
end

return card
