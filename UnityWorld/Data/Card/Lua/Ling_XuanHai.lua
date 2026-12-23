-- 玄海诀
local card = setmetatable({}, { __index = CardBase })

function card:OnRoundStart(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddElementBuff(ctx, "Self", "Shui", false, 1)
end

return card
