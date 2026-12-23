-- 天地同寒
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Freeze(ctx, "All", "Active")
    Freeze(ctx, "TargetAll", "Active")
end

return card
