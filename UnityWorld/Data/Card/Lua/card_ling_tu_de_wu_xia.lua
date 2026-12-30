-- 五霞。一次施法只看一次实付记录，通用费用也按实际颜色计数。
local card = setmetatable({}, { __index = CardBase })

function card:OnManaUsed(event)
    if event.Caster ~= self.m_Owner then return end
    local kinds = ReadManaUsed(event, "FaShu", "Kinds")
    if kinds > 0 then
        GainShield(event:CreateContextFromCard(self.m_Self, event.Scene), "Self", kinds)
    end
end

return card
