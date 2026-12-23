-- 天寒地冻
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Freeze(ctx, "TargetAll", "Active")
end

return card
