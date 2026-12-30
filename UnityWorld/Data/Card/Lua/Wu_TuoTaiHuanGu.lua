-- 脱胎换骨
local card = setmetatable({}, { __index = CardBase })

function card:OnWoundHealed(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddStatBuff(ctx, "Self", "TiPo", 1, "Flat", "", false)
end

return card
