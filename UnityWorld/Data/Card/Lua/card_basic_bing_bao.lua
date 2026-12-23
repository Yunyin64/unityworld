-- 冰雹术
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Shui", "SheJi", 10)
end

return card
