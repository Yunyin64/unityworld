-- 引火砂
local card = setmetatable({}, { __index = CardBase })

function card:ScanCondition(ctx)
    self.material = nil
    local neighbors = SelectDirectionalCards(ctx, "Right", "Material")
    for i = 0, neighbors.Count - 1 do
        local target = neighbors[i]
        if target.HasConsume and target.ConsumeStack > 0 then
            self.material = target
            return true
        end
    end
    return false
end

function card:PayScanCost()
    local material = self.material
    self.material = nil
    material:TryConsume()
end

function card:Apply(ctx)
    AddElementBuff(ctx, "Target", "Huo", true, 2)
end

return card
