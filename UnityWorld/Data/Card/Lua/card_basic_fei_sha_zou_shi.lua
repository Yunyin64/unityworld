-- 飞沙走石
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    SlideCard(ctx, "TargetRandom", "Random")
end

return card
