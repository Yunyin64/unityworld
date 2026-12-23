-- 聚火为阳
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local count = CountDirectionalCards(ctx, "Adjacent", "GongFa")
    if count > 0 then Draw(ctx, "Self", count) end
end

return card
