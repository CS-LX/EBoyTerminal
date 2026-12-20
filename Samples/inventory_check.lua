-- 正对月之终端，在右侧紧贴放置电炉。运行一次，只读进料槽，不发送补料脉冲。
-- 查询普通箱子时把 role 改为 "all"。工业铁矿粉的标识为 "I-IronOrePowder"。
local side, item, role = "right", "ironorechunk", "input"

local function inspect()
    local machine = terminal.device.connect(side)
    local inv = machine.inventory
    assert(inv, "该设备没有库存")
    local count = inv.count(item, role)
    local space = inv.space(item, role)
    terminal.print("已有", count, "还可放入", space)
    for _, slot in ipairs(inv.slots(role)) do
        terminal.print("槽位", slot, inv.item(slot) or "空")
    end
end

terminal.clear()
local ok, reason = pcall(inspect)
if not ok then
    terminal.print("库存暂不可用", reason)
end
