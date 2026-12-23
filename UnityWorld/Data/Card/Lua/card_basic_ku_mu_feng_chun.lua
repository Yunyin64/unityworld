-- 枯木逢春
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RemoveRandomWound(ctx, "Self", 2, true)
end

return card
