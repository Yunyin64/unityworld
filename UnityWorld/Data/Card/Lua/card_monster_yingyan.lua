local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddNpcBuff(ctx, "Self", "Ci_DamageOut_Changed", 2, -1)
end

return card
