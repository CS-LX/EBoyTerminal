-- 正对月之终端，右侧放电炉，左侧放储罐。只读监控，不发补料脉冲。
-- 库存改变时立即刷新。没有变化时每两秒复读进度、供电和液位。
local events = terminal.event
local devices = {}

local function watch()
    devices = {}
    events.watch("right", 2)
    events.watch("left", 2)
end

local function inspect(side)
    local device = devices[side]
    if not device then
        device = terminal.device.connect(side)
        devices[side] = device
    end
    if device.power then
        terminal.print(side, "供电", device.power.state())
    end
    if device.machine then
        terminal.print(side, "加工进度", math.floor(device.machine.progress() * 100), "%")
    end
    if device.inventory and device.type == "ElectricFurnaceDevice" then
        terminal.print(side, "铁矿石", device.inventory.count("ironorechunk", "input"))
    end
    if device.tank then
        local tank = device.tank
        for _, slot in ipairs(tank.slots()) do
            terminal.print(side, "流体槽", slot, tank.fluid(slot) or "空",
                tank.volume(slot), "/", tank.capacity(slot), math.floor(tank.level(slot) * 100), "%")
        end
    end
end

terminal.clear()
watch()
while true do
    local ev = events.poll()
    if not ev then
        coroutine.yield(0.1)
    elseif ev.kind == "overflow" then
        terminal.print("通知积压，重新读取现场")
        watch()
    elseif ev.kind == "disconnected" or ev.kind == "unavailable" then
        devices[ev.side] = nil
        terminal.print(ev.side, ev.kind == "disconnected" and "没有设备" or "设备暂不可读")
    elseif ev.kind ~= "timeout" or ev.type then
        if ev.kind == "connected" then devices[ev.side] = nil end
        local ok, reason = pcall(inspect, ev.side)
        if not ok then
            devices[ev.side] = nil
            terminal.print(ev.side, "读取失败", reason)
        end
    end
end
