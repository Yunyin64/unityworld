local keyword = setmetatable({}, { __index = KeywordBase })

-- 开火时只有目标当前的防招能接箭。没有防招或本次配对被取消，立即直击原目标。
function keyword.OnContestReady(card, contest)
    card:AddKeyword("SheJi")
    local target = card.Owner:GetTarget()
    local pending = target and target.PendingSlot
    if pending and pending.IsDefenseType and card.Owner:TryContest(contest, target, pending) then return end
    card.Owner:ResolveUnpairedContest(contest, target)
end

return keyword
