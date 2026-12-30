-- 移山
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    SelectDirectionalCards(ctx, "Adjacent", "Any", ">2")
    SlideCard(ctx, "Selected", "Outward", "RandomOne")
end

return card
