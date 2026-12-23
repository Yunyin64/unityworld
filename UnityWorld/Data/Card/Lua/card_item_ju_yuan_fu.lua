-- 聚元符
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Draw(ctx, "Self", 4)
end

return card
