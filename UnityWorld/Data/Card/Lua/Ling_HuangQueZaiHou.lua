-- 黄雀在后
local card = setmetatable({}, { __index = CardBase })

function card:OnManaDraw(event)
    if not (event.Caster == self.m_Owner:GetTarget()) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Charge(ctx, "Self", 10)
end

return card
