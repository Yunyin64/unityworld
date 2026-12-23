-- 碎玉回灵诀
local card = setmetatable({}, { __index = CardBase })

function card:OnShieldExhausted(event)
    if not (event.Caster == self.m_Owner) then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    RecoverMP(ctx, "Self", 2)
end

return card
