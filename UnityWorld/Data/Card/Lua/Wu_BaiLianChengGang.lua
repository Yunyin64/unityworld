-- 百炼成钢
local card = setmetatable({}, { __index = CardBase })

function card:OnArtifactRenewed(event)
    if not (event.Caster == self.m_Owner and event.SourceCard ~= nil) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    ctx.CardTargets:Add(event.SourceCard)
    ChangeEquipmentStat(ctx, "Selected", "Attack", 1, 0)
end

return card
