local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Deploy(ctx, "Random", "Item", "Random")
    Recall(ctx, "Self", "Any", self.m_Self)
end

return card
