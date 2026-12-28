-- 灵御
local card = setmetatable({}, { __index = CardBase })

function card:OnUse(event)
    if event.Caster ~= self.m_Owner or not event.SourceCard.IsFaShu then return end
    GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 1)
end

return card
