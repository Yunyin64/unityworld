-- 金生水。发动时已支付金灵元，只结算生成效果。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "Shui", 1)
end

return card
