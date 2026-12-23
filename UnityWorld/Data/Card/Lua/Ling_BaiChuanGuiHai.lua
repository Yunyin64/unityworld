-- 百川归海
local card = setmetatable({}, { __index = CardBase })

function card:OnManaCharged(event)
    if not (event.Caster == self.m_Owner and CheckManaCharged(event, "Any", "FaShu", true)) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    GainShield(ctx, "Self", 1)
end

return card
