-- 导灵砂
local card = setmetatable({}, { __index = CardBase })

function card:OnConsumed(ctx)
    local source = ctx.SourceCard
    if source and source.IsSpiritStone and self:IsAdjacentTo(ctx, source) then
        RecoverMP(ctx, "Self", ctx:GetObject("Amount"))
    end
end

return card
