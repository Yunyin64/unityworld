local card = setmetatable({}, { __index = CardBase })

function card:OnAttack(event)
    if event.Caster ~= self.m_Owner then return end
    self.attacks = (self.attacks or 0) + 1
    if self.attacks < 3 then return end
    self.attacks = 0
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Attack_Changed_Once", 5, -1)
end

return card
