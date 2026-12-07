-- ══════════════════════════════════════════════════════════════
-- 兽肉
-- 被动：战斗开始时气血+1
-- ══════════════════════════════════════════════════════════════

local card = setmetatable({}, { __index = CardBase })

card.CardData = {
    Size = 1,
    ManaCost = {},
}

function card:OnBattleStart(event)
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    AddStatBuff(ctx, "Self", "QiXue", 1, "Flat", "card_monster_meat")
end

return card
