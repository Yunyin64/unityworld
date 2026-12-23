-- 吐故纳新
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Convert(ctx, "Self", "None", 3)
    Draw(ctx, "Self", 3)
end

return card
