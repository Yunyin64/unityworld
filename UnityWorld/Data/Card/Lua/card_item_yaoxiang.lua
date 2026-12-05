-- 药香囊
local card = setmetatable({}, { __index = CardBase })

function card:OnExhausted(ctx)
    local source = ctx.SourceCard
    if source and source.IsPill and self:IsAdjacentTo(ctx, source) then
        Heal(ctx, "Self", 2)
    end
end

return card
