-- 填海
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    SelectDirectionalCards(ctx, "Adjacent", "Any", ">2")
    Recall(ctx, "Selected", "Any", self.m_Self)
end

return card
