-- 聚元丹
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Draw(ctx, "Self", 2)
end

return card
