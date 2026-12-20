-- 给月之终端供电，把电炉、储罐或箱子放在紧邻的方块上，然后运行一次。
-- 面对屏幕时，right 是你的右手边，front 是屏幕正前方。
local device = terminal.device
local nearby = device.list()

terminal.clear()
if #nearby == 0 then
    terminal.print("周围没有可读取的设备")
end
for _, machine in ipairs(nearby) do
    terminal.print(machine.side, machine.type, table.concat(machine.capabilities, ", "))
end

-- 单独查询时，区分相邻位置为空和设备暂时无法读取。
local ok, right = pcall(device.get, "right")
if not ok then
    terminal.print("右侧暂时无法读取，请稍后重试")
elseif not right then
    terminal.print("右侧没有设备")
elseif device.has("right", "inventory") then
    terminal.print("右侧设备有物品库存")
end
