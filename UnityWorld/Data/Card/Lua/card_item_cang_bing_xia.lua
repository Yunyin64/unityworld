-- 藏兵匣
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Deploy(ctx, "Random", "FaBao", "Random")
end

return card
