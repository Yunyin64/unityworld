local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Defend(ctx, "Parry", 4)
end

function card:Apply(ctx)
    GainShield(ctx, "Self", 3)
end

return card
