-- 万剑归宗
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    local count = CountDirectionalCards(ctx, "Adjacent", "FaBao")
    if count > 0 then Attack(ctx, "Jin", "SheJi", 3 * count) end
end

return card
