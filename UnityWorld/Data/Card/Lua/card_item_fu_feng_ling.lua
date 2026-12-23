-- 缚风铃
local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    Slow(ctx, "Target", 20)
end

return card
