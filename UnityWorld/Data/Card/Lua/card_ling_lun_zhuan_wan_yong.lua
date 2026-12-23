-- 万用转化。出牌流程已经支付了 1 枚任意灵元。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "None", 1)
end

return card
