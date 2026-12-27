local card = setmetatable({}, { __index = CardBase })

function card:ScanCondition(ctx)
    return self:HasWoundOfSize(1)
end

function card:Apply(ctx)
    RemoveRandomWound(ctx, "Self", 1, true)
    Recall(ctx, "Self", "Any", self.m_Self)
end

return card
