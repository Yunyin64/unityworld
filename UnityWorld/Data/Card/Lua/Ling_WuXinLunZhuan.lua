-- 功法本体的转化沿用卡面已约定的生成量。战斗也能发动，闭关额外统计实际落格量。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "None", 5)
end

return card
