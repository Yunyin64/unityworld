-- 属性回调只收到查询者。每张牌保留独立的查询上下文，层数每次现读。
return function(domain, statusId)
    local card = setmetatable({}, { __index = CardBase })

    function card:PreStart(ctx)
        self.query = ctx:CreateContextFromCard(self.m_Self, ctx.Scene)
    end

    function card:OnModifierStatAffinityHuo(caller)
        local subject = domain == "Self" and self.m_Owner or self.m_Owner:GetTarget()
        if caller ~= subject then return 0 end
        return CountElementStacks(self.query, self.m_Owner, domain, statusId) * 10
    end

    return card
end
