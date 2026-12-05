-- 招式以 Active 发动。绑定装备仍有效时，每次成功发动使用一次本轮额度。
local ZhaoShi = setmetatable({ ScanCost = {} }, { __index = KeywordBase })

function ZhaoShi.ScanCost.CanPay(card)
    return card.Owner:HasCombatFormSource(card)
        and card.FormUsesThisRound < math.floor(card.Owner:GetStat("FormUsesPerRound"))
end

function ZhaoShi.ScanCost.Pay(card)
    card:RecordFormUse()
end

-- 实际配对才领取场上卡牌提供的招式强化。入槽和轮末直击不会经过此处。
function ZhaoShi.OnBeforePairedContest(card, ctx)
    card.Owner:ApplyFieldContestModifiers(ctx:GetObject("ContestData"))
end

return ZhaoShi
