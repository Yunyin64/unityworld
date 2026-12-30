-- 统一清算时按实际受益者的状态层数更新，属性读取不再重算。
return function(domain, statusId)
    local card = setmetatable({ DynamicAura = true }, { __index = CardBase })

    function card:BuildAura(ctx)
        local stacks = CountElementStacks(ctx, self.m_Owner, domain, statusId)
        AddAuraStat(ctx, domain, "AffinityHuo", stacks * 10, "Flat")
    end

    return card
end
