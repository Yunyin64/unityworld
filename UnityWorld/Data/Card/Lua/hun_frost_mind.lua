-- 后继有人
local card = setmetatable({}, { __index = CardBase })

function card:OnFlexible(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Deploy(ctx, "Random", "FaShu", "Random")
end

return card
