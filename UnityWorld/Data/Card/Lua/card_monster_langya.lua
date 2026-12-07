-- ══════════════════════════════════════════════════════════════
-- 狼牙
-- 被动：战斗开始时获得一层刺击强化（Ci_Changed）。
-- ══════════════════════════════════════════════════════════════

local card = setmetatable({}, { __index = CardBase })

card.CardData = {
    Size = 1,
    ManaCost = {},
}

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddNpcBuff(ctx, "Self", "Ci_Changed", 1,-1)
end

return card
