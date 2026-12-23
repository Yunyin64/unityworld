-- 收宝葫芦
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Recall(ctx, "Left", "FaBao", self.m_Self)
end

return card
