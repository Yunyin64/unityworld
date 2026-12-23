-- 追风靴
local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Haste(ctx, "Self", 20)
end

return card
