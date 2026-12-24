-- 木生火。发动时已支付木灵元，只结算生成效果。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "Huo", 1)
end

return card
