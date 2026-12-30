-- 飞石护体。两段共用基础值，临时射击强化不增加给盾量。
local card = setmetatable({}, { __index = CardBase })
local value = 4

function card:Contest(ctx)
    Attack(ctx, "Tu", "SheJi", value)
end

function card:Apply(ctx)
    GainShield(ctx, "Self", value)
end

return card
