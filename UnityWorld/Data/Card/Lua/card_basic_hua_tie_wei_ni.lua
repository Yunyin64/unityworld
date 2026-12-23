-- 化铁为泥
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local candidates = SelectCards(ctx, "TargetAll")
    ctx.CardTargets:Clear()
    for i = 0, candidates.Count - 1 do
        local target = candidates[i]
        if IsEquip(ctx, target) then ctx.CardTargets:Add(target) end
    end
    ChangeEquipmentStat(ctx, "Selected", "Attack", -1, 0)
end

return card
