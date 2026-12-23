-- 尘起风生
local card = setmetatable({}, { __index = CardBase })

function card:OnManaDustCreated(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Charge(ctx, "Self", 2)
end

return card
