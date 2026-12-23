-- 隔岸观火
local card = setmetatable({}, { __index = CardBase })

function card:OnElementStackChanged(event)
    if not (event.Caster == self.m_Owner:GetTarget() and CheckElementStackChange(event, "Element_Debuff_Huo", "Increase")) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddElementBuff(ctx, "Self", "Huo", false, 1)
end

return card
