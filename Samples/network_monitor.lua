-- 把适配器贴到机器上，用终端数据线接回月之终端。链接 CRT 后按屏幕行数轮播。
-- 地址就是相对本机的 x,y,z。Fe 为铁矿石数量，P 为加工进度，L 为首个流体槽液位。
local net = terminal.network
local power = { active = "OK", underpowered = "LOW", overloaded = "OVER", broken = "FAIL" }
local page = 1

local function percent(value)
    return math.floor(value * 100 + 0.5) .. "%"
end

local function inspect(address)
    local d = net.connect(address)
    local text = address
    if d.power then
        local ok, state = pcall(d.power.state)
        text = text .. " " .. (ok and power[state] or "PWR?")
    end
    if d.machine then text = text .. " P" .. percent(d.machine.progress()) end
    if d.tank then text = text .. " L" .. percent(d.tank.level()) end
    if d.inventory then
        local role = d.type == "ElectricFurnaceDevice" and "input" or "all"
        text = text .. " Fe " .. d.inventory.count("ironorechunk", role)
    end
    if text == address then text = text .. " " .. d.type end
    return text
end

local function refresh()
    local list = net.list()
    local rows = terminal.screen and terminal.screen.countRows() or 0
    if rows < 1 then rows = 8 end
    if #list == 0 then
        page = 1
        return "NO DEVICES"
    end
    local size = math.max(1, rows - 1)
    local pages = math.ceil(#list / size)
    if page > pages then page = 1 end
    local lines = {}
    if rows > 1 then lines[1] = "NET " .. #list .. "  " .. page .. "/" .. pages end
    for i = (page - 1) * size + 1, math.min(#list, page * size) do
        local address = list[i].address
        local ok, text = pcall(inspect, address)
        lines[#lines + 1] = ok and text or address .. " ?"
    end
    page = page % pages + 1
    return table.concat(lines, "\n")
end

while true do
    local ok, text = pcall(refresh)
    terminal.clear()
    terminal.print(ok and text or "NETWORK ERROR")
    coroutine.yield(2)
end
