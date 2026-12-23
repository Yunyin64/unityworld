-- 强水护腕
local card = setmetatable({}, { __index = CardBase })

function card:OnRoundStart(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Shui_Changed_Once", 2, -1, 0)
end

return card
