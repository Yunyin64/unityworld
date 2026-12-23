-- 临阵磨枪
local card = setmetatable({}, { __index = CardBase })

function card:OnUse(event)
    if not (event.Caster == self.m_Owner and event.SourceCard ~= nil and event.SourceCard.IsZhaoShi) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    ctx.CardTargets:Add(event.SourceCard)
    ChangeEquipmentStat(ctx, "Selected", "Attack", 1, 0)
end

return card
