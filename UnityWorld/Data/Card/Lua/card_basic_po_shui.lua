-- 破水术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    ReduceMana(ctx, "Target", "Shui", 2)
end

return card
