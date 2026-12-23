-- 趁虚而入
local card = setmetatable({}, { __index = CardBase })

function card:OnShieldExhausted(event)
    if not (event.Caster == self.m_Owner:GetTarget()) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Attack_Changed_Once", 3, -1, 0)
end

return card
