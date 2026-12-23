-- 汇水为阴
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local count = CountDirectionalCards(ctx, "Adjacent", "GongFa")
    if count > 0 then RecoverMP(ctx, "Self", count) end
end

return card
