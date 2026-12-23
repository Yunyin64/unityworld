-- 金蝉脱壳
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainShield(ctx, "Self", 6)
    Recall(ctx, "Self", "Any", self.m_Self)
end

return card
