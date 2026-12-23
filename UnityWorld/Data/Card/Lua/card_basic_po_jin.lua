-- 破金术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    ReduceMana(ctx, "Target", "Jin", 2)
end

return card
