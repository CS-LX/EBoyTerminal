-- 正对月之终端，沿世界 X 正方向依次放两段数据线、适配器和电炉。左侧逻辑线专接抓取机，抓取机从原料箱向电炉送料。
-- 抓取机过滤为铁矿石，目标为电炉进料槽内的数量。故障后检查现场再重启。
local refill = require("lib.terminal.refill")
local address, wire = "4,0,0", "left"
local item, target = "ironorechunk", 8

local function connect()
    local furnace = terminal.network.connect(address)
    assert(furnace.type == "ElectricFurnaceDevice", "连接的设备不是电炉")
    return furnace.inventory
end

local wired, output = pcall(terminal.electric.connector, wire)
if not wired then
    terminal.print("补料报警，无法取得接线端口", output)
    return
end
local ok, inv = pcall(connect)
if not ok then
    pcall(terminal.electric.write, output, 0)
    terminal.print("补料报警，无法连接电炉", inv)
    return
end
refill.run(inv, item, target, output)
