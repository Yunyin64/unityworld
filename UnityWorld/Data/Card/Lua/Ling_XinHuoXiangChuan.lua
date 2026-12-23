-- 薪火相传
local card = setmetatable({}, { __index = CardBase })

function card:OnArtifactDeactivated(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Draw(ctx, "Self", 2)
end

return card
