-- 熔金箭
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Huo", "SheJi", 10)
end

return card
