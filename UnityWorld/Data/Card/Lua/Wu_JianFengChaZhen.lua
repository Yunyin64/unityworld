-- 见缝插针
local card = setmetatable({}, { __index = CardBase })

function card:OnHeal(event)
    if not (event.Caster == self.m_Owner:GetTarget()) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddElementBuff(ctx, "Target", "Jin", true, 1)
end

return card
