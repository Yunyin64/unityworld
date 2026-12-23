-- 破土术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    ReduceMana(ctx, "Target", "Tu", 2)
end

return card
