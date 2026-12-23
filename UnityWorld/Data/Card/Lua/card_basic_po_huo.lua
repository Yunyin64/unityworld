-- 破火术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    ReduceMana(ctx, "Target", "Huo", 2)
end

return card
