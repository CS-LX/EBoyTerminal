--- 用专用的逻辑输出驱动抓取机。调用方选择已连接的库存，发生故障后由玩家检查并重新启动。
local M = {}
local interval = 0.5
local maxAttempts = 3

function M.run(inv, item, target, output)
    local electric = terminal.electric
    local before, waiting, misses = nil, false, 0
    local satisfied = false

    local function step()
        local count = inv.count(item, "input")
        if electric.readOutput(output) ~= 0 then
            error("抓取机信号没有复位，请检查电路")
        end
        if count >= target then
            if not satisfied then terminal.print("已达到目标，暂停补料", count) end
            satisfied, before, misses = true, nil, 0
            return
        end
        satisfied = false
        if inv.space(item, "input") <= 0 then
            error("进料槽没有可用空间，请检查容量和物品")
        end
        if before then
            if count > before then
                misses = 0
            elseif not waiting then
                -- 物品可能仍在途中，也可能刚被加工消耗。多观察一轮，期间不重发。
                waiting = true
                return
            else
                misses = misses + 1
                if misses >= maxAttempts then
                    error("连续补料后库存未增长，请检查原料箱、抓取机过滤和接线")
                end
            end
        end
        electric.pulse(output, 2)
        before, waiting = count, false
        terminal.print("请求补料", count, "/", target)
    end

    local function prepare()
        electric.write(output, 0)
        assert(inv, "设备没有库存")
        assert(type(target) == "number" and target > 0 and target % 1 == 0, "目标数量应为正整数")
    end

    local ok, reason = pcall(prepare)
    while ok do
        coroutine.yield(interval)
        ok, reason = pcall(step)
    end
    pcall(electric.write, output, 0)
    terminal.print("补料报警，已停止", reason)
    return false, reason
end

return M
