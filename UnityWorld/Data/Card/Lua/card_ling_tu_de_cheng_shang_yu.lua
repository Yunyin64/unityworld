-- 承伤玉。每段伤害通过抗性后才有扣层机会。
local card = setmetatable({}, { __index = CardBase })

function card:OnBeforeDamage(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    if ConsumeElementStacks(ctx, self.m_Owner, "Element_Buff_Tu", 1, true) > 0 then
        ScaleIncomingDamage(ctx, 50)
    end
end

return card
