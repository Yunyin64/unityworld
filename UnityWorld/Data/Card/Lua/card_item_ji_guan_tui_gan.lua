-- 机关推杆
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    SlideCard(ctx, "Right", "Right")
end

return card
