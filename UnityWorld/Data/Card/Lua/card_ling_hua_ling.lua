-- 化灵
local card = setmetatable({}, { __index = CardBase })
local positive = {
    Element_Buff_Jin = true, Element_Buff_Mu = true, Element_Buff_Shui = true,
    Element_Buff_Huo = true, Element_Buff_Tu = true
}

-- 扫描只检查有没有可消耗的层数，实际发动才由五行移除动作随机选取一次。
function card:ScanCondition(ctx)
    local modifiers = self.m_Owner:GetAllModifiers()
    for i = 0, modifiers.Count - 1 do
        local buff = modifiers[i]
        if positive[buff.DefineId] and buff.CurrentStack > 0 then return true end
    end
    return false
end

function card:Apply(ctx)
    RemoveElementBuff(ctx, "Self", "None", false, 1)
    RecoverMP(ctx, "Self", 3)
end

return card
