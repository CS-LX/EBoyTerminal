# 嘉豪的终端 — 文档

| 文档 | 说明 |
| --- | --- |
| [共通API与自动化路线图.md](共通API与自动化路线图.md) | 当前开发顺序与验收标准，涵盖共通 API、Lua 补全、产线控制与可视化编程 |
| [邻接设备示例](../Samples/nearby_devices.lua) | 列出六邻格设备、显示能力，检查右侧设备是否有物品库存 |
| [库存查询示例](../Samples/inventory_check.lua) | 读取电炉进料槽，查看铁矿石数量、剩余空间和各槽物品标识 |
| [电炉自动补料示例](../Samples/furnace_refill.lua) | 电炉缺料时给抓取机发脉冲，达到目标后停发。见[接线、参数和报警](共通API与自动化路线图.md#p23-电炉自动补料) |
| [产线监控示例](../Samples/line_monitor.lua) | 监测电炉和储罐，查看库存、进度、供电和液位，处理掉线与重连。见[工业读数与事件](共通API与自动化路线图.md#p3-工业读数与事件) |
| [数据线与 CRT 示例](../Samples/network_monitor.lua) | 用适配器接入远端机器，按 CRT 行数轮播每台设备的读数。见[接线、寻址和断线恢复](共通API与自动化路线图.md#p4-数据线与远端监控) |
| [远端电炉自动补料示例](../Samples/remote_refill.lua) | 数据线读取电炉库存，终端左侧另接逻辑线驱动抓取机。铁矿石补到 8 个就停，消耗后再补。数据线断开时停止补料并报警，排障后手动重启脚本。 |
| [策划案.md](策划案.md) | 模组玩法基调、定位与方向（大方向，非实现细案） |
| [产线控制脚手架.md](产线控制脚手架.md) | 0.2.0 历史记录，含 OC/CC 对照与存档边界 |
| [CodeBoxWidget实现指南.md](CodeBoxWidget实现指南.md) | 脚本编辑器控件重构：FCTB 架构蒸馏 + SC2 落地路径 |

## CI（GitHub Actions）

本仓库为 IE2 附属模组，源码 `using SCIENEW` / `ProjectReference` 依赖 monorepo 内 `SCIENEW` 工程。Workflow 会：

1. 检出 [CS-LX/Industrial-Era-2](https://github.com/CS-LX/Industrial-Era-2)（`NEXT` 分支，`submodules: recursive`）
2. 用当前 commit 覆盖 `Addons/EBoyTerminal`
3. `dotnet restore`（含 SCIENEW 与其 `MiniBinaryXmlTool` 预构建工具）后 `dotnet build -p:ObfuscateGen=false`（跳过 IE2 的 GEN 混淆链）与打包 `.scmod`

本地 monorepo 开发路径须保持 `industrial-era-2/Addons/EBoyTerminal` 与 `industrial-era-2/SCIENEW` 同级。

### Private 主仓：配置 `IE2_REPO_TOKEN`

[Industrial-Era-2](https://github.com/CS-LX/Industrial-Era-2) 为 **private** 时，默认 `GITHUB_TOKEN` 无法跨仓检出。须在本仓库 **Settings → Secrets and variables → Actions** 添加：

| Secret | 说明 |
| --- | --- |
| `IE2_REPO_TOKEN` | 对 `CS-LX/Industrial-Era-2` 有 **读** 权限的 PAT（classic 勾 `repo`，或 fine-grained 只读该仓库） |

同一 GitHub 组织下也可在 **Organization secrets** 配置后授权给 `EBoyTerminal` 仓库。

**限制**：来自 fork 的 PR 默认拿不到该 secret，CI 会跳过/失败；主仓分支 push 与 `workflow_dispatch` 正常。

若不想维护 PAT，可关闭 GitHub Actions，仅在 Gitee monorepo（`industrial-era-2`）内构建。

## 代码结构

| 路径 | 说明 |
| --- | --- |
| `EBoyTerminalLoader.cs` | ModLoader 入口 |
| `EBoyTerminalMod.cs` | 模组运行时初始化 |
| `Api/TerminalApiCatalog.cs`、`Api/Core/` | 语言无关的方法目录、参数与调用入口。见[维护步骤](共通API与自动化路线图.md#如何维护一个操作) |
| `Components/ComponentMoonTerminalElectric.cs` | 本机电路能力与供电、脉冲、稳定输出 |
| `Assets/Lua/lib/terminal/refill.lua` | 自动补料循环，复用绑定的库存和本机电路。先读现场，再决定是否发脉冲 |
| `Runtime/LuaTerminalApiAdapter.cs` | 从公共目录生成 Lua 模块，转换参数、返回值和可捕获错误 |
| `Runtime/LuaScriptHost.cs` | MoonSharp Lua 解释器封装（每实体一份） |
| `Runtime/LuaMachine.cs` | 协作式 Lua 虚拟机：`Load` / `Start` / `Stop` / `Tick`，含 `spawn` / `print`；延迟使用 MoonSharp 原生 `coroutine.yield(seconds)` 或 `coroutine.yield("ticks", n)` |
| `Components/ComponentLuaScriptHost.cs` | 实体级 Lua 运行时 Component |
| `Components/ComponentMoonTerminal.cs` | 月之终端：脚本持久化 + 组合 `ComponentLuaScriptHost` |
| `Components/ComponentMoonTerminalStorage.cs` | 月之终端键值存储（`terminal.storage`） |
| `Components/ComponentMoonTerminalScreenProvider.cs` | 月之终端屏幕输出（`IScreenProviderComponent`，左上角绘字） |
| `Components/ComponentMoonTerminalDevices.cs`、`Api/TerminalDeviceInfo.cs` | 六邻格只读发现与设备快照。见[查询约定](共通API与自动化路线图.md#p21-邻接设备发现) |
| `Api/TerminalDeviceRef.cs`、`Api/TerminalInventory.cs`、`Api/InventoryItem.cs` | 连接身份、库存能力、物品标识与产线槽位。见[库存读取](共通API与自动化路线图.md#p22-库存读取) |
| `Api/TerminalTank.cs`、`Api/TerminalMachine.cs`、`Api/TerminalPower.cs` | 设备引用上的流体槽、加工进度和供电状态 |
| `Api/TerminalEventStream.cs` | 每个程序独立的邻格监听和有界通知队列。暂停、停止和重载由运行宿主管理 |
| `Peripherals/` | 早期接口占位，邻接设备由共通 API 按位置查询 |
| `Blocks/MoonTerminalBlock.cs` | 月之终端占位方块（箱子外观 + 铁块属性） |
| `Widgets/CodeBoxWidget.cs` | 通用代码编辑框（行号、滚动、可选语法高亮） |
| `Widgets/LuaCodeBoxWidget.cs` | Lua 语法高亮版 `CodeBoxWidget` |
| `Editor/` | 月之终端的成员补全、参数提示和候选插入。见[使用与维护](共通API与自动化路线图.md#p1-月之终端代码提示) |
| `Dialogs/MoonTerminalScriptDialog.cs` | 终端脚本编辑对话框 |
| `EBoyTerminal.csv` | 方块数据表（宿主 `BlocksManager.LoadBlocksData`） |
