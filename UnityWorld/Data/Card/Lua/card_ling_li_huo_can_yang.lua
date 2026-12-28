-- 残阳
local card = setmetatable({}, { __index = CardBase })

function card:OnCardScanned(event)
    if event.Caster ~= self.m_Owner or event.SourceCard.DefineId ~= "card_wound_mana_exhaustion" then return end
    GenerateMana(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", "Huo", 1)
end

return card
