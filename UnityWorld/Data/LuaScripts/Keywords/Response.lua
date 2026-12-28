-- 满灵只代表待命。指定事件发生才尝试一次，扫描和解冻都不补发。
local Response = {}

function Response.OnCardPreStart(card, ctx)
    local script = card.env
    assert(script and type(script.ResponseTrigger) == "string" and script.ResponseTrigger:find("%S"),
        "响应卡 " .. card.DefineId .. " 缺少 ResponseTrigger")
    card:CallLua("PreStart", ctx)
end

function Response.OnCardStart(card, ctx)
    if not card:CheckPhase(StageCardPhase.InPending) then card:SetPhase(card.ChargePhase) end
    card:CallLua("Start", ctx)
end

function Response.OnCardTick(card, ctx)
    card:InvokeOwnHook("Tick", ctx)
    card:RunKeywordHooks("OnTick", ctx, "Tick")
end

function Response.CanRespond(card, ctx, fieldEffect)
    if not fieldEffect then return true end
    return card:GetKeywords():Contains("SubPassive")
end

-- 事件只给一次机会。主词决定监听哪件事和何时付费，普通事件回调仍可独立存在。
function Response.CanCommitEvent(card, event)
    local script = card.env
    if event.EventName ~= script.ResponseTrigger then return false end
    if not card:CheckPhase(StageCardPhase.Fulling) or not KeywordBase.CanPayScanCosts(card) then
        return false
    end
    return not script.ResponseCondition or script:ResponseCondition(event)
end

function Response.OnEventCommitted(card)
    KeywordBase.PayScanCosts(card)
    card:SetPhase(StageCardPhase.Active)
end

function Response.OnEventUse(card, ctx)
    if card.StartsContest then card:CallLua("Contest", ctx:CreateContextFromCard(card, ctx.Scene)) end
end

function Response.PaidUseAwaitsApply(card)
    return card:CheckPhase(StageCardPhase.Active) or card:CheckPhase(StageCardPhase.InPending)
end

function Response.OnPendingCancelled(card)
    if card:CheckPhase(StageCardPhase.InPending) then card:SetPhase(card.ChargePhase) end
end

function Response.ApplyEndPhase(card)
    if Response.PaidUseAwaitsApply(card) then return StageCardPhase.Finished end
end

-- 结算中可能再次收到灵元，在 Apply 真正结束后按实有蓄灵重新待命。
function Response.OnPhaseChanged(card)
    if card:CheckPhase(StageCardPhase.Finished) then card:ReLoad() end
end

return setmetatable({ Lifecycle = Response }, { __index = KeywordBase })
