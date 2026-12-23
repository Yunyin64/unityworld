-- 移花接木
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    if Recall(ctx, "Left", "FaShu", self.m_Self) then
        Deploy(ctx, "Random", "FaShu", "Right")
    end
end

return card
