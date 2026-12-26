-- 利爪
local card = setmetatable({}, { __index = CardBase })

function card:OnRoundStart(event)
    if event.Caster ~= self.m_Owner then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Ci_Changed", 1, -1, 0)
end

return card
