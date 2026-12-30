-- 涤尘拳。一次移除多层时，按实际减少量积攒本卡的下次拼点。
local card = setmetatable({}, { __index = CardBase })

function card:OnElementStackChanged(event)
    if event.Caster ~= self.m_Owner then return end
    if not CheckElementStackChange(event, "AnyDebuff", "Decrease") then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddCardStatBuff(ctx, "Self", "ContestValueAdd", -event:GetObject("Delta"), "UntilUse")
end

function card:Contest(ctx)
    Attack(ctx, "Tu", "Da", 2)
end

return card
