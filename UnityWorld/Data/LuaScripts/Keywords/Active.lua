-- 主动卡蓄满灵元后等待末格扫描。生成拼点时，效果随直击或对拼结算。
local Active = {}

function Active.OnCardPreStart(card, ctx)
    card:CallLua("PreStart", ctx)
end

function Active.OnCardStart(card, ctx)
    if not card:CheckPhase(CombatCardPhase.InPending) then card:SetPhase(card.ChargePhase) end
    card:CallLua("Start", ctx)
end

function Active.OnCardTick(card, ctx)
    card:InvokeOwnHook("Tick", ctx)
    card:RunKeywordHooks("OnTick", ctx, "Tick")
end

function Active.CanCommitScan(card, ctx)
    if not card:CheckPhase(CombatCardPhase.Fulling) or not KeywordBase.CanPayScanCosts(card) then
        return false
    end
    local script = card.env
    if type(script) == "table" and script.ScanCondition and not script:ScanCondition(ctx) then return false end
    return true
end

function Active.OnScanCommitted(card)
    KeywordBase.PayScanCosts(card)
    local script = card.env
    if type(script) == "table" and script.PayScanCost then script:PayScanCost() end
    card:SetPhase(CombatCardPhase.Active)
end

function Active.OnScanEnd(card, ctx, committed)
    if committed and card.StartsContest then card:CallLua("Contest") end
end

function Active.PaidUseAwaitsApply(card)
    return card:CheckPhase(CombatCardPhase.Active) or card:CheckPhase(CombatCardPhase.InPending)
end

function Active.OnPendingCancelled(card)
    if card:CheckPhase(CombatCardPhase.InPending) then card:SetPhase(card.ChargePhase) end
end

function Active.ApplyEndPhase(card)
    if Active.PaidUseAwaitsApply(card) then return CombatCardPhase.Finished end
end

function Active.CanRespond(card, ctx, fieldEffect)
    if not fieldEffect then return true end
    -- 附带被动的在场判定也供冻结免疫等原有规则使用。发动或支付灵元不会中断它。
    return card:GetKeywords():Contains("SubPassive") and card.Owner ~= nil
        and card.Owner.IsActive and card.Owner:GetField():Contains(card)
end

return setmetatable({ Lifecycle = Active }, { __index = KeywordBase })
