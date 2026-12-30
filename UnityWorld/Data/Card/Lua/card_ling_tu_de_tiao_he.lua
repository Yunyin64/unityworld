-- 调和术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "Least", 1)
end

return card
