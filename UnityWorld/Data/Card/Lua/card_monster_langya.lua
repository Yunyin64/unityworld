-- 狼牙
local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Attack_Changed_Once", 2, -1, 0)
end

return card
