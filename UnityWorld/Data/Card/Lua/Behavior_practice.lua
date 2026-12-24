-- 点选行为和局内发动分开。只在实际装配并发动时调用。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainCultivation(ctx, "Self", 3)
end

return card
