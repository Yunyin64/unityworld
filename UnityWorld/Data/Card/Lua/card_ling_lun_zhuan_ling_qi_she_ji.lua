-- 灵气射击。沿用射击的接箭和伤害结算，无目标时由舞台处理。
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Huo", "SheJi", 5)
end

return card
