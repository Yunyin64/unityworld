local card = setmetatable({}, { __index = CardBase })

-- 按共边法术张数计，同一张异形卡只计算一次。
function card:Contest(ctx)
    local neighbors = CountDirectionalCards(ctx, "Adjacent", "FaShu")
    Attack(ctx, "Jin", "Zhan", 2 + 2 * neighbors)
end

return card
