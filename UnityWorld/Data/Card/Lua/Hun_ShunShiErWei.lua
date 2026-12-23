-- 顺势而为
local card = setmetatable({}, { __index = CardBase })

function card:OnDisplaceOtherCard(event)
    if not (event.Caster == self.m_Owner and event:GetObject("MovedCard").Owner.Team ~= self.m_Owner.Team) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Charge(ctx, "Self", 10)
end

return card
