-- 淬体术。气血在收招时增长，无需获胜。
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Defend(ctx, "Block", 3)
end

function card:Apply(ctx)
    AddStatBuff(ctx, "Self", "QiXue", 1, "Flat", "", true)
end

return card
