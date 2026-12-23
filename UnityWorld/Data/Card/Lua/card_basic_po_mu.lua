-- 破木术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    ReduceMana(ctx, "Target", "Mu", 2)
end

return card
