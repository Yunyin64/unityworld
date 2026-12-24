-- 水生木。发动时已支付水灵元，只结算生成效果。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "Mu", 1)
end

return card
