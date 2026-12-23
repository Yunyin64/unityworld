-- 铁砂弹
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Jin", "SheJi", 10)
end

return card
