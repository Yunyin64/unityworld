local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Recall(ctx, "Left", "FaBao")
    Deploy(ctx, "Random", "FaShu", "Left")
end

return card
