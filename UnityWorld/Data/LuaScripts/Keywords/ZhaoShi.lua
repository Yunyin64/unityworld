-- 招式以 Active 发动，扫描时检查绑定装备是否仍有效。
local ZhaoShi = setmetatable({ ScanCost = {} }, { __index = KeywordBase })

function ZhaoShi.ScanCost.CanPay(card)
    return card.Owner:HasEquippedFormSource(card)
end

-- 实际配对才领取场上卡牌提供的招式强化。入槽和轮末直击不会经过此处。
function ZhaoShi.OnBeforePairedContest(card, ctx)
    card.Owner:ApplyFieldContestModifiers(ctx:GetObject("ContestData"))
end

return ZhaoShi
