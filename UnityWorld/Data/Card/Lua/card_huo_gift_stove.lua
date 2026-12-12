local card = setmetatable({}, { __index = CardBase })

-- 读发动时的位置，邻牌在结算中移走仍算借到火。
function card:OnUse(event)
    if event.Caster ~= self.m_Owner then return end
    if WasCardUsedOnSide(event, self.m_Self, "Left", "FaShu") then
        Charge(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", 4)
    end
end

return card
