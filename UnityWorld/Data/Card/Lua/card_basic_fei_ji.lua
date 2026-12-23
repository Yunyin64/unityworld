-- 飞棘术
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Mu", "SheJi", 10)
end

return card
