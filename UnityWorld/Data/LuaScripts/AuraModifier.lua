-- 每种数值钩子在外层状态上只注册一次。同名行为按 Lua 的追加顺序执行。
local hooks = {}
local aura = setmetatable({}, { __index = BuffBase })

function aura:Bind(effect, amount)
    effect.m_Self = { CurrentStack = amount }
    effect.m_Owner = self.m_Owner
    for name, callback in pairs(effect) do
        if type(callback) == "function" and name:match("^Modify") then
            local handlers = hooks[name]
            if not handlers then
                handlers = {}
                hooks[name] = handlers
                self[name] = function(_, ctx)
                    for _, handler in ipairs(handlers) do
                        handler.run(handler.effect, ctx)
                    end
                end
            end
            handlers[#handlers + 1] = { run = callback, effect = effect }
        end
    end
end

return aura
