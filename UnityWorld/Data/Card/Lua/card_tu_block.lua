-- ══════════════════════════════════════════════════════════════
-- 发起 4 点招架。胜出奖励由 JSON 配置的 Parry 关键词结算。
-- ══════════════════════════════════════════════════════════════

local card = setmetatable({}, { __index = CardBase })

card.CardData = {
    Size = 1,
    ManaCost = { Tu = 1 },
}

card.Keywords = {}

function card:Contest(ctx)
    Defend(ctx, "Parry", 4)
end


return card
