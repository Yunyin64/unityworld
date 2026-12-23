-- 冰封符
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Freeze(ctx, "TargetRandom", "Active")
end

return card
