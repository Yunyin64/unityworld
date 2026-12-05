local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainShield(ctx, "Self", 4)
end

return card
