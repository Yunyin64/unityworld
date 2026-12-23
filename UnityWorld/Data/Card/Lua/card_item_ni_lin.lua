-- 逆鳞
local card = setmetatable({}, { __index = CardBase })

function card:OnWoundGained(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    GainShield(ctx, "Self", 4)
end

return card
