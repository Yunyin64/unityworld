-- 接骨丹
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RemoveRandomWound(ctx, "Self", 1, true, "物理")
end

return card
