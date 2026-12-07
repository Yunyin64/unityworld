-- 常驻被动入场后可以响应事件，开场动作由卡脚本监听 OnBattleStart。
local Passive = {}

-- 执行牌效期间，被动仍在生效。
local function inEffect(phase)
    return phase == CombatCardPhase.Active or phase == CombatCardPhase.Applying
end

function Passive.OnCardPreStart(card, ctx)
    card:CallLua("PreStart", ctx)
end

function Passive.OnCardStart(card)
    if not card:CheckPhase(CombatCardPhase.InPending) then card:SetPhase(CombatCardPhase.Active) end
end

function Passive.OnCardTick(card, ctx)
    card:RunKeywordHooks("OnTick", ctx, "Tick")
    if Passive.CanRespond(card) then card:InvokeOwnHook("OnPassiveTick", ctx) end
end

function Passive.CanRespond(card)
    return card.Owner ~= nil and card.Owner.IsActive and inEffect(card.Phase)
end

function Passive.OnPhaseChanged(card, ctx, previous)
    local active = inEffect(card.Phase)
    if inEffect(previous) == active then return end
    card:CallLua(active and "OnPassiveActivated" or "OnPassiveDeactivated")
    return active
end

function Passive.ApplyEndPhase(card)
    return CombatCardPhase.Active
end

return setmetatable({ Lifecycle = Passive }, { __index = KeywordBase })
