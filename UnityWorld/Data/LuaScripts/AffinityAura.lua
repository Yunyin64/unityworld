local affinity = {}
local elements = { "Jin", "Mu", "Shui", "Huo", "Tu" }

-- 同一光环里的全五行和单系加值归入本卡的同一枚 Buff。
function affinity.Add(ctx, domain, amounts)
    for _, element in ipairs(elements) do
        local amount = (amounts.All or 0) + (amounts[element] or 0)
        if amount ~= 0 then
            AddAuraStat(ctx, domain, "Affinity" .. element, amount, "Flat")
        end
    end
end

function affinity.Card(domain, amounts)
    local card = setmetatable({}, { __index = CardBase })
    function card:BuildAura(ctx)
        affinity.Add(ctx, domain, amounts)
    end
    return card
end

return affinity
