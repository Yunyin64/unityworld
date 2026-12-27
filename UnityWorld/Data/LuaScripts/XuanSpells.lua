local spells = {}

-- 每张卡单独绑定持有者。射击按通常的拼点、直击流程结算，附加状态只在结算时施加。
function spells.Shot(element, damage, debuff)
    local card = setmetatable({}, { __index = CardBase })
    function card:Contest(ctx)
        Attack(ctx, element, "SheJi", damage)
    end
    if debuff then
        function card:Apply(ctx)
            AddElementBuff(ctx, "Target", element, true, debuff)
        end
    end
    return card
end

function spells.Shield()
    local card = setmetatable({}, { __index = CardBase })
    function card:Apply(ctx)
        GainShield(ctx, "Self", 8)
    end
    return card
end

return spells
