-- 火生土。发动时已支付火灵元，只结算生成效果。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "Tu", 1)
end

return card
