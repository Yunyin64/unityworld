-- 泥沼术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Slow(ctx, "Target", 30)
end

return card
