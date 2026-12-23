-- 白玉佩
local card = setmetatable({}, { __index = CardBase })

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddArtifactPower(ctx, "Self", "Jin", 1, 0)
end

return card
