-- 土生金。发动时已支付土灵元，只结算生成效果。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "Jin", 1)
end

return card
