# 嘉豪的终端 · 共通 API 与自动化路线图

玩家可以用 Lua、积木或节点图控制同一条工业产线。开发者实现一次设备能力，语言适配器、代码提示、积木工具箱、节点端口和帮助页都读取同一份方法定义。

这里的 P0 从共通 API 开始编号。[产线控制脚手架](产线控制脚手架.md) 记录 0.2.0 的历史进度，其中的配方、通电自启和标量存储已经完成。后续排期以本文为准。

## 路线与验收

| 阶段 | 玩家或开发者能做什么 | 验收场景 |
| --- | --- | --- |
| P0 共通 API | 查询方法定义，用任意前端调用本机电路 | 直接调用与原有 Lua 脚本操作同一电路，参数、错误和效果一致。详见下节 |
| P1 月之终端代码提示 | 输入成员名时查看候选、签名、可选参数和说明 | 输入 `terminal.electric.` 列出已注册方法，输入 `pulse(` 提示接线侧、脉宽和默认电平。编辑时不执行玩家代码 |
| P2.1 邻接设备发现 | 列出相邻设备，按方位查询类型和能力 | 同型设备按位置区分，换机后重新查询，空位和暂不可读能区分 |
| P2.2 库存读取 | 连接设备后，通过库存能力按物品和槽位用途查询数量与容量 | 进料、出料、消耗分开统计，失联时报告原因 |
| P2.3 自动补料 | 用现有电路驱动抓取机 | 电炉原料不足时请求补料，达到阈值后停发。失联或多次无进展时停发并报警 |
| P3 工业控制与事件 | 读取液位、机器进度和供电情况，监听设备与库存变化 | 多台同型机器独立寻址。断开、重连和超时可处理，重启后重新观察现场 |
| P4 联网与监控 | 通过适配器和数据线接入远端设备，用 CRT 监控整条线 | 拆线后旧引用失效，恢复连接后重新发现，终端只能操作当前可达设备 |
| P5 积木与节点图 | 通过积木或节点组合已有能力 | 用三种方式完成同一补料场景，设备实现和参数校验共用一份 |

阶段按依赖排序，不绑定发布版本。每增加一种设备能力，就让对应的补全和帮助从目录获得新信息。语言特有的控制流、变量、界面和便利函数由各前端负责。

## P0 实现与验收

**进度**　P2.3 已实现电炉自动补料。P3 提供工业读数和邻接事件。P4 首版通过数据线和适配器发现远端设备，复用已有能力，支持地址补全和 [CRT 轮播](../Samples/network_monitor.lua)。下一阶段 P5 将用积木和节点图复用共通 API。

1. **定义与注册**。用稳定的模块名、方法名标识操作。只登记明确公开给玩家的方法。从强类型 C# 签名取得参数顺序、类型、可选值和返回类型，补上查询或动作分类、说明和枚举候选。启动时检查重复定义。读取目录无需构造世界、启动 Lua 或执行设备操作。
2. **按终端调用**。目录只保存定义和调用入口。执行时绑定本机组件，统一处理缺参、错误类型、方向、默认值和设备拒绝。供电、稳定输出、脉冲和存档仍由电路组件管理。一个终端重载脚本不能影响另一个终端。
3. **Lua 适配**。让 `terminal.electric` 从目录生成。桥接层处理 MoonSharp 值、Lua 从 1 开始的表和可由 `pcall` 捕获的错误。保留 `lib.terminal.electric` 的别名与便利函数。其余本机模块和 `sys.*` 暂时沿用原有注册路径。
4. **行为验证**。不创建 Lua 虚拟机也能发现和执行方法。用同一批场景覆盖直接调用与 Lua，包含断电、无效参数、设备未就绪、重复加载和不同终端的隔离。测试调用真实入口，不用源码匹配代替行为验证。

首批方法覆盖 `listDirections`、`readInput`、`readOutput`、`isHigh`、`readLevel`、`isEnabled`、`write`、`pulse`。电路接线侧是相对方向 0–4，名称为 `top/left/bottom/right/in`，`back` 也指向 `in`。这五个接线侧与 P2 的六邻格设备位置分开建模。电平沿用 0–1，脉宽按电路仿真步计算，省略脉冲电平时取 1。

P0 不调整编辑控件、玩家存档、设备拓扑或语言调度器。暂不引入通用虚拟机。将来新增语言时，先对接公共调用入口，再选择适合该语言的执行方式。

### 如何维护一个操作

以 [ComponentMoonTerminalElectric](../Components/ComponentMoonTerminalElectric.cs) 的 `pulse` 为例。

1. 在模块对应的实例方法上添加 `[TerminalMethod("pulse", TerminalOperation.Action, "…")]`。名称是稳定标识，说明面向玩家。用 C# 参数名、类型和默认值表达签名。这里只对有副作用的操作使用 `Action`，读取使用 `Query`。
2. 新模块在 [TerminalApiCatalog](../Api/TerminalApiCatalog.cs) 中登记一次目标类型和可选的枚举映射。已有模块添加方法时无需重复登记。目录只收集明确标注的实例方法，重复名称、空模块和不支持的签名会在初始化时失败。
3. 当前标量包括 `bool`、`string`、`int`、`float`、`double`。参数也可用已登记的枚举，返回值还支持 `void`、`int[]`、设备快照、快照数组、设备引用和事件。新增数据形状时同步扩展 [公共类型转换](../Api/Core/TerminalApiParameter.cs)、返回类型检查、各前端的值转换与测试。设备代码中不引入脚本解释器的值类型。
4. [Lua 适配器](../Runtime/LuaTerminalApiAdapter.cs) 在脚本加载时为本机存在的模块生成表，在连接设备后为其支持的能力生成方法表。编辑器使用目录和打开时的只读快照，不执行玩家脚本。Lua 便利函数继续放在 `Assets/Lua/lib/`，例如 `read` 是库中 `readInput` 的别名。

下面的 C# 示例中，`electric` 由调用方从本机实体取得。获取签名和执行命令是两个独立步骤。

```csharp
var pulse = TerminalApiCatalog.Modules["electric"].Methods["pulse"];
// 可在没有设备时读取 pulse.Description、pulse.Parameters 和 pulse.ReturnType。
pulse.Invoke(electric, "right", 2);
```

等价的 Lua 调用为 `terminal.electric.pulse("right", 2)`。两者都按签名补上默认电平 1。数值方向和脉宽必须是整数，电平必须是有限数值。旧绑定中可能被截断的小数、误当成零的非数值，以及会导致释放时间溢出的脉宽都将被拒绝。Lua 按既有习惯忽略多余实参，直接调用会拒绝多余实参。省略可选参数与显式传入 `nil` 有区别。

调用方可以按 `TerminalApiException.Code` 区分参数无效、目标不匹配和设备拒绝。Lua 端可通过 `pcall` 处理这些错误。设备未供电或脉冲没有可用的电路元件时，不应把调用视为成功。

从主仓根目录执行定向测试。

```powershell
dotnet test SCIENEW.Tests/SCIENEW.Tests.csproj --configuration Test --filter "FullyQualifiedName~SCIENEW.Tests.EBoyTerminal"
```

维护时至少检查两条路径。直接调用测试覆盖签名、默认值、错误和终端隔离。Lua 测试要同时核验脚本最终状态和真实设备效果，避免把未赋值的变量误判为有效零值。

## P1 月之终端代码提示

输入 `terminal.storage.` 或 `terminal.electric.` 时，光标下方会列出本机可用的成员。继续输入 `pu` 可将电路方法筛选到 `pulse`。列表对齐正在输入的单词，靠近编辑区底边时可以向上展开，打开和收起都不占用代码行。

| 操作 | 效果 |
| --- | --- |
| ↑ / ↓、PgUp / PgDn | 逐项选择、按页移动 |
| Tab、Enter 或点击候选 | 插入选中项。只有参数说明时，Tab 和 Enter 仍用于缩进、换行 |
| 滚轮或触摸拖动 | 滚动列表。空间不足时，选中行右侧显示序号和总数 |
| Esc | 先收起提示，保留编辑焦点。再按一次关闭对话框 |
| Ctrl + 空格 | 重新打开当前提示。已有候选时仍可用它确认 |

选择需要参数的函数后，光标进入参数列表。输入 `pulse(` 时会列出接线侧，选中后自动加引号。签名中的方括号标记正在填写的参数，`value = 1` 表示省略电平时使用 1。已有括号和引号会复用。代码区高度不足时优先显示候选，再按空间保留签名和说明。

以下两种写法都能取得成员提示，候选以对应的接口为准。

```lua
local circuit = terminal.electric
circuit.pulse("right", 2)

local e = require("lib.terminal.electric")
e.pulseHigh("right", 2)
```

- [LuaCompletionCatalog](../Editor/LuaCompletionCatalog.cs) 从组件注册快照取得现有成员名，从共通目录取得类型、默认值和说明。新增公共方法后无需另写候选表。英文说明可在语言资源的 `TerminalMethods` 下按方法 ID 提供，缺省使用方法定义的说明。
- [LuaCompletionProvider](../Editor/LuaCompletionProvider.cs) 对未写完的脚本做词法分析，识别直接赋值、字面量 `require`、括号层级、注释与字符串。内置库按 `function M.name(...)` 和 `M.name = ...` 的导出约定读取。动态构造的表、任意运行时返回值和复杂作用域不做完整类型推导。旧模块只有注册名称时显示通用签名。
- [LuaCompletionPopup](../Editor/LuaCompletionPopup.cs) 在月之终端内处理候选、键盘和点击。宿主按逆序更新子控件，浮层在布局中排在编辑框之后，以便优先处理补全按键。选区和输入法组词期间暂停提示。插入前核对原文和光标，超出长度限制时保持原文不变。
- [LuaCompletionLayout](../Editor/LuaCompletionLayout.cs) 按代码区可用空间计算浮层位置、完整行数和说明区高度。滚动列表时，选中项保持在可见范围内。

复测时覆盖中英文、输出展开与折叠、候选翻页、点击后焦点、撤销重做、嵌套调用中的逗号和注释内的伪调用。编辑过程无需启动脚本。

## P2.1 邻接设备发现

给月之终端供电，在紧邻的方块放一台电炉和一个储罐。运行[邻接设备示例](../Samples/nearby_devices.lua)即可查看各侧设备。方向以玩家正对屏幕时为准，横向依次为 `front`（屏幕正前方）、`right`、`back`、`left`，竖向为 `top`、`bottom`。编号按上述顺序从 0 到 5。推荐用方向名，电路的 `in` 不适用于此处。

| Lua 查询 | 结果 |
| --- | --- |
| `terminal.device.list()` | 按上述顺序列出当前可读取的设备快照，跳过空位和暂不可读的位置。Lua 数组从 1 开始 |
| `terminal.device.get("right")` | 返回右侧设备的快照。确认没有设备时返回 `nil`，暂不可读时抛出可用 `pcall` 捕获的错误 |
| `terminal.device.has("right", "inventory")` | 该侧设备有指定能力时返回真。空位或能力不匹配时返回假，暂不可读时报告错误 |

每个快照包含 `side`（方向）、`type`（设备或方块的合成标识）和 `capabilities`（能力名称数组）。`inventory` 表示物品库存，`tank` 表示储液，`machine` 表示能读取加工进度，`power` 表示接入 VoltNet 的设备，`electric` 表示逻辑电路接口，`fluid` 表示流体传输接口。能力只描述设备支持什么，实际供电、库存数量和液位需要各自的查询。两个同型设备可以有相同的 `type`，用 `side` 区分。

```lua
local d = terminal.device
local ok, machine = pcall(d.get, "right")
if ok and machine then
    terminal.print(machine.type, table.concat(machine.capabilities, ", "))
end
```

输入 `d.get(` 会提示六个方向，`d.has("right", ` 会提示能力名。直接赋值 `local machine = d.get("right")` 后，输入 `machine.` 可以补全快照字段。补全只读取签名和字段定义。

[设备组件](../Components/ComponentMoonTerminalDevices.cs) 每次从终端的当前方块和朝向查询六邻格，不跨越对角线、不加载新区块。工业设备和实现工业接口的独立方块共用 `BlockInterfaceResolver`。库存与储液能力来自邻格实体的 `IInventory` 和 `ITank`。区块数据未就绪、工业设备编号无效或所需组件缺失时，该侧暂不可读。设备替换、终端旋转或读档后应重新查询。旧快照不会持有实体，修改 Lua 返回表也不会改变世界。

## P2.2 库存读取

### 先连接设备，再访问能力

`device.get(side)` 只描述当下看到的设备。`device.connect(side)` 返回可操作的设备引用，附带同样的 `side`、`type` 和 `capabilities` 快照。空位或暂时不可读时，连接会报错。方向只在连接时传一次，后续可独立保留多个库存。电路仍用 `terminal.electric.pulse("left", 2)` 指定本机接线端口。

正对屏幕，在月之终端右侧紧贴放一台电炉。用[库存查询示例](../Samples/inventory_check.lua)查看铁矿石数量、还能放多少，以及各槽实际存放的物品。脚本只读库存，不会取出物品或驱动抓取机。

```lua
local ok, count = pcall(function()
    local furnace = terminal.device.connect("right")
    local inv = furnace.inventory
    assert(inv, "该设备没有库存")
    return inv.count("ironorechunk", "input")
end)
if ok then
    terminal.print("进料槽里的铁矿石", count)
else
    terminal.print("无法确认库存", count)
end
```

| 查询 | 含义 |
| --- | --- |
| `inv.slots(role)` | 列出设备声明的槽号，编号从 1 开始。指定用途时保留设备的扫描顺序 |
| `inv.item(slot)` | 返回该槽物品的合成标识。空槽返回 `nil`，槽号越界报错 |
| `inv.count(item, role)` | 统计指定物品的已有数量 |
| `inv.space(item, role)` | 统计当前还能放入多少件。排除被其他物品占用的槽，遵守槽位过滤、堆叠上限和现有数量 |
| `inv.capacity(item, role)` | 同一次查询中的已有数量加上可放入数量。其他物品会占用空间，因此容量可随库存变化 |

- 连接时记录相对方向、位置、类型和实体身份。引用不保活世界，不在存档里保存。每次查询重新验证终端供电、邻格和原设备身份。拆除、换成同型号机器、转向其他设备或区块暂不可读时，旧引用不能读取替代设备。检查现场后显式重新连接。
- 只有实际提供库存的设备才有 `inventory`，其他设备该字段为 `nil`。编辑器打开时读取一次邻格快照，按明确的方向名或编号筛选已知设备的能力。变量方向和暂不可读的位置保留通用候选。换机后重新打开编辑器刷新提示，运行时以实际连接为准。`get` 返回的快照只提示数据字段。修改 Lua 表里的方向或设备名不会改变操作对象。
- `role` 省略时为 `"all"`，查询全部物理槽位。产线机器还可以按 `"input"`（进料）、`"output"`（出料）、`"consume"`（消耗）筛选。仅统计机器声明的对应槽位，每个槽号只计一次。普通箱子用 `"all"`，请求未声明的用途会报错。
- `item` 使用合成标识，例如 `"ironorechunk"`（原版铁矿石）、`"I-IronOrePowder"`（工业铁矿粉）。原版物品可用 `标识:数据值`，省略时数据值为 0。工业物品、普通工业方块、机器和耐久物品分别使用 `I-`、`N-`、`D-`、`H-` 前缀。不确定时先用 `inv.item` 查看。
- 已确认的空库存返回 0。失联、断电、物品标识无效、指定侧没有库存或不支持所选用途时，使用 `pcall` 捕获错误，暂停补料并报告原因。

维护时复用邻接设备的现场校验。槽位用途优先从库存自身的 `IInventoryProductionSlots` 获取，也支持由同实体的另一个组件声明。只读查询不会触发抓取机的自动回退或试放物品，剩余空间由 `IInventory.GetSlotCapacity` 计算。

### 共通层如何绑定能力

[设备引用](../Api/TerminalDeviceRef.cs) 是运行时连接，方法目录只保存定义。新能力使用 `TerminalApiModule.ForCapability` 注册枚举、目标工厂和参数选项，在目标方法上标注 `TerminalMethod`。每个目标通过 `Resolve()` 读取当前设备，不能缓存库存组件、槽位内容或世界实体。库存实现见 [TerminalInventory](../Api/TerminalInventory.cs)。

```csharp
var modules = TerminalApiCatalog.Modules;
var furnace = (TerminalDeviceRef)modules["device"].Methods["connect"].Invoke(devices, "right")!;
var inventory = modules["inventory"].Bind(furnace);
if (inventory != null) {
    var count = modules["inventory"].Methods["count"].Invoke(inventory, "ironorechunk", "input");
}
```

这里的 `devices` 是本机的邻接设备组件。积木和节点可将连接结果作为设备值，将能力绑定结果作为库存值，多个操作共享同一库存输入。程序仅保存操作 ID、参数和连线。Lua 的 `furnace.inventory` 对应同一次绑定，`inv.count` 的签名、补全和参数校验都来自 `inventory.count`，没有额外的方向参数。早期未发布的 `terminal.inventory` 入口已移除。

## P2.3 电炉自动补料

目标是让电炉进料槽保持 8 件铁矿石。正对月之终端，按以下步骤布置。

1. 右侧紧贴电炉。原料箱、抓取机、电炉沿一直线相邻摆放，抓取机朝向电炉。箱内放铁矿石，抓取机过滤设为铁矿石，进出槽号保持自动。
2. 给终端和电炉接好 VoltNet。另从终端左侧单独引出一条逻辑线接抓取机，避免其他信号源干扰。不要把控制抓取机的信号接到电炉上。
3. 先用[库存查询](../Samples/inventory_check.lua)确认设备和物品，再将[完整补料脚本](../Samples/furnace_refill.lua)复制到月之终端运行。要更换原料或数量，调整脚本开头的 `item`、`target`，并同步修改抓取机的过滤物品。需要来电后继续运行时勾选通电自启。

核心调用如下。完整脚本还会检查设备类型和端口，报告连接故障。

```lua
local refill = require("lib.terminal.refill")
local furnace = terminal.device.connect("right")
local output = terminal.electric.connector("left")
refill.run(furnace.inventory, "ironorechunk", 8, output)
```

`electric.connector(side)` 把正对屏幕时的物理方位转换成当前朝向下的逻辑端口编号，与电路元素读取输出使用同一映射。顶面没有对应端口，电路未就绪时也会报错。返回编号不保证实际已接线。原有的 `electric.pulse("left", 2)` 仍按逻辑端口解释，不能直接用它推断物理左侧。

[补料库](../Assets/Lua/lib/terminal/refill.lua) 在当前协程内持续运行。它独占所选端口，启动时将端口复位为低电平。库存来自连接好的设备，不会按方向重新寻找替代机器。

| 现场情况 | 脚本行为 |
| --- | --- |
| 进料少于目标且有空间 | 发一个宽度为 2 个电路仿真步的脉冲。每隔 0.5 秒读取一次进料数量 |
| 库存达到或超过目标 | 停发并继续监测。加工消耗后低于目标会恢复补料 |
| 发出脉冲后库存没有净增长 | 额外等 0.5 秒复读一次，期间不重发。净增长会清零失败计数。连续 3 次请求都未见增长时，报警并退出 |
| 设备失联、换机、进料槽无空间或电路异常 | 停止请求，在终端输出报警。检查设备、过滤、原料、容量和接线后手动重启 |
| 终端断电 | 电路清空输出，脚本停止。开启通电自启时，来电后重新建立连接，按当前库存决定是否补料 |

进料读数只反映净变化。加工消耗和补入速度相同时，脚本可能按连续无增长保守停机。报警提示排查方向，无法仅凭库存区分空箱、断线和消耗过快。已发出的脉冲不会撤回已经搬运的物品。

验收时从 6 件开始，确认抓取机从箱子搬运两件后停发。再取走一件，检查补回一件。清空原料箱、断开信号线、堵住进料槽、同位置更换电炉和断电重启分别验证。逻辑测试使用实际脚本、电路元素、抓取机和电炉组件，直接连接电路元素。线材铺设和真实存档中的加工节奏仍需在游戏内验证。

## P3 工业读数与事件

正对终端，右边紧贴电炉，左边紧贴储罐。给终端和电炉供电，往罐里注水，复制[产线监控脚本](../Samples/line_monitor.lua)运行。改变进料数量、拆下再放回储罐，观察终端输出。脚本只读现场，监控用的左侧储罐和补料示例的左侧逻辑线是两种布置。

```lua
local furnace = terminal.device.connect("right")
local tank = terminal.device.connect("left").tank
terminal.print(furnace.power.state(), furnace.machine.progress())
terminal.print(tank.fluid() or "空", tank.volume(), tank.capacity(), tank.level())
```

### 读取同一台机器的多种能力

| 入口 | 读数和边界 |
| --- | --- |
| `tank.slots(role)` | 流体槽号从 1 开始。省略用途时列出全部流体槽。指定 `input`、`output`、`consume` 时只读取设备声明的流体槽，不能套用物品槽号 |
| `tank.fluid(slot)` | 返回游戏的流体标识，例如 `WaterFluid`。空罐返回 `nil` |
| `tank.volume(slot)`、`tank.capacity(slot)`、`tank.level(slot)` | 当前体积、物理总容积、填充比例。槽号默认 1，比例在 0 至 1 之间。未算定容量、无限体积和无效读数会报错 |
| `machine.progress()` | 本轮加工已完成的比例，范围 0 至 1。完成后可能在下一次读取前归零，不能靠进度推断产量 |
| `power.state()` | VoltNet 当前状态为 `active`、`underpowered`、`overloaded` 或 `broken`。电网单元暂不可读时报错 |
| `power.isActive()`、`power.isFaulted()` | 正常供电、过载或损坏。欠压或功率不足时两者均为假。正常供电不保证机器正在加工 |

使用 `device.has(side, "machine")` 或检查连接的 `machine` 字段判断能否读取加工进度。新机器实现工业侧的 `SCIENEW.ProductionIO.ICraftingProgress`，提供只读 `CraftingProgress` 即可。保留原有进度算法，熔炉通过该接口提供冶炼进度。流体读取沿用 `ITank` 与 `ITankProductionSlots`，供电读取沿用现场的 `VoltElement`。所有访问都经过原连接的身份校验。

### 监听方向与重新连接

```lua
local events = terminal.event
events.watch("right", 2)
while true do
    local ev = events.poll()
    if ev then
        terminal.print(ev.kind, ev.side or "-", ev.type or "-")
    else
        coroutine.yield(0.1)
    end
end
```

`watch(side, timeout)` 关注一个相对位置，变更监听时丢弃该侧旧通知。`unwatch(side)` 取消该侧监听。`poll()` 按顺序取走一条通知，队列为空时返回 `nil`。通知中的 `kind` 表示事件，`side` 表示方向，`type` 是已知的设备类型。第一次采样会报告初始状态。

| 事件 | 程序应如何处理 |
| --- | --- |
| `connected` | 发现设备或恢复可读。重新连接并核对类型和能力 |
| `disconnected` | 已确认空位或原设备被替换。放弃旧连接，停止依赖它的动作。同一轮发现替代设备时随后收到 `connected` |
| `unavailable` | 暂时无法判断现场。暂停控制，等待恢复，不把库存当作 0 |
| `inventory` | 物品槽数量、内容或堆叠数量有变化。通过原连接重新读取所需的库存 |
| `timeout` | 该方向连续指定秒数没有变化。可借此重读进度、液位和供电。默认 0 禁用超时，正数会周期性提醒 |
| `overflow` | 队列积压，较早通知已丢弃。此事件不带方向和设备类型，重新监听各方向恢复现场 |

[共通事件流](../Api/TerminalEventStream.cs) 只采样已监听的方向。每 0.25 秒最多采样一次，同一轮按六个方向的编号排序。两次采样之间先发生又恢复的变化可能看不到，同一库存的多处变化合成一条通知。队列上限 32 条。暂停期间不推进计时，停止、掉电、脚本结束和重新加载都会清空监听。程序重启后重新声明关注的位置，不重放历史。其他语言宿主为每个运行实例创建独立事件流，按运行时间调用 `Advance(dt)`，停止时调用 `Reset()`。

## P4 数据线与远端监控

### 先接一台电炉

1. 给月之终端和机器分别接好电。对准电炉的一个空闲面放置**终端设备适配器**。底板贴住电炉，插口朝外。需要改向时用螺丝刀切换六个方向。
2. 在月之终端和适配器之间连续铺设**终端数据线**。青色细线自动转弯和分支，能沿六面接线，也可以成环。适配器也可直接贴着终端。适配器只读底板贴着的机器，线旁的其他机器不会自动接入。机器、终端和适配器自身都不转接线路。
3. 打开编辑器，输入 `terminal.network.connect(` 查看地址候选。选择地址后，在连接变量后输入点号查看这台机器支持的能力。调整接线后重新打开编辑器刷新候选。运行中的脚本随时可以重新调用 `list()`。
4. 按现有方式把 CRT 链接到月之终端，运行[远端监控示例](../Samples/network_monitor.lua)。没接 CRT 时也能直接看终端输出。数据线只传递设备读数，供电、抓取机脉冲和 CRT 链接仍各用原来的接法。

数据线和适配器都可以穿过。瞄准实际线段或底座即可拆卸，透过空隙能点到后面的机器。没有线路接入时，适配器只显示底座和插口。两者仍各自使用一个放置格。

例如沿世界 X 正方向依次放置月之终端、数据线、适配器、电炉，电炉地址为 `"3,0,0"`。先用列表核对类型，再连接目标。下面的程序只读电炉的进料槽。

```lua
local net = terminal.network
for _, info in ipairs(net.list()) do
    terminal.print(info.address, info.type, table.concat(info.capabilities, ", "))
    if info.type == "ElectricFurnaceDevice" then
        local ok, count = pcall(function()
            local furnace = net.connect(info.address)
            return furnace.inventory.count("ironorechunk", "input")
        end)
        terminal.print(info.address, ok and count or "暂不可读")
    end
end
```

### 地址和失联

- `network.list()` 返回当前可读的设备快照。每项有 `address`、`side`、`type`、`capabilities`。`address` 是目标相对本机的世界坐标差 `"x,y,z"`，转动终端不会改变它。`side` 是选中线路从屏幕哪一侧出发。多个适配器接入同一台机器时只列一次，优先选最短路径。两台同型号机器有各自的地址。
- `network.connect(address)` 只匹配本机当前能沿线路找到的目标。知道别处机器的地址不能跨网连接。执行时读取现有网络，编辑器快照只提供候选。邻接方式仍使用 `device.connect("right")`，两者返回相同的设备引用，能力调用都不再传方向或地址。
- 每次读取都检查终端供电、原路径和目标身份。拆掉原路径中的任一段、改向适配器或换掉原机器后，丢弃旧连接并重新发现。即使原位补线，或仍有另一条路通到同一台机器，原连接也不会自动改绑。拆除无关支线不影响现有连接。
- 只扫描已加载且可读的区块。一个终端连接的数据线与适配器合计最多 **256 格**，超限时查询报错。读数缺失时暂停依赖它的操作，不能按零库存补料。`terminal.event.watch` 仍监听六邻格，远端监控按需轮询。

### CRT 读数

示例每两秒重新发现一次，按可见行数翻页。首行 `NET 4  1/2` 表示发现 4 台设备，当前为第 1 页，共 2 页。单行屏幕省略标题。每一行先显示地址，后面按设备能力显示读数。

| 示例 | 含义 |
| --- | --- |
| `3,0,0 OK P38% Fe 7` | 正常供电，当前加工进度 38%，电炉进料槽中有 7 个铁矿石。普通容器统计全部槽位 |
| `-2,0,0 L50%` | 第一个流体槽的液位为 50% |
| `LOW`、`OVER`、`FAIL`、`PWR?` | 供电不足、过载、损坏或供电状态暂不可读 |
| `?`、`NO DEVICES`、`NETWORK ERROR` | 该设备读数暂不可用、当前未发现可读设备或网络查询失败 |

### 如何维护

[TerminalNetwork](../Api/TerminalNetwork.cs) 从本机的六个邻格开始广度优先扫描。连接只保留原路径和安装身份，读取时复用 [ComponentMoonTerminalDevices](../Components/ComponentMoonTerminalDevices.cs) 的设备检查与 [TerminalDeviceRef](../Api/TerminalDeviceRef.cs) 的身份校验。[线路方块行为](../Subsystems/SubsystemTerminalNetworkBlockBehavior.cs) 在拆除、改向和区块卸载时撤销安装身份，不向存档写入连接。新增能力继续使用 `TerminalApiModule.ForCapability`，前端按同一目录绑定。新语言可用 `new TerminalNetwork(devices)` 作为 `network` 模块目标。

在主仓执行 `dotnet test SCIENEW.Tests/SCIENEW.Tests.csproj --configuration Test --filter FullyQualifiedName~TerminalDeviceTests.Network_`。进游戏验收时，先让两条支路分别接入电炉和储罐，确认 CRT 都有读数。只拆电炉支路，确认储罐继续刷新。原位补线后重新发现电炉，再换一台同型电炉，确认旧连接无法访问替换后的机器。

## 设备和编程界面的边界

- **公共目录**保存能力定义。积木与节点存稳定 ID 和参数，显示名称可本地化。签名不兼容时保留版本信息并安排迁移。查询可作为值或数据端口，动作必须显式触发，事件形成独立入口。
- **终端自己的设备表**维护当前可达的设备及各自能力。按位置或名称定位实例，按能力选择操作。同一台合金炉可以同时提供库存、流体和加工能力。全局目录不持有世界实体。
- **设备驱动**优先复用 IE2 的 `IInventory`、`ITank`、`IInventoryProductionSlots`、`ITankProductionSlots` 和 VoltNet。进料、出料、消耗分别查询。普通容器无槽位角色时允许全库存查询，指定角色不受支持时明确报错。转移仍遵守设备容量、过滤与槽位规则。
- **编辑器**先读取静态目录，再结合局部变量、`require` 别名、返回类型和只读设备快照补全。未知类型不猜测，断线不触发写入。Lua 库中的便利函数单独提供语言层提示。
- **运行与存档**保留通电自启、掉电停机和轻量持久化。程序、配置和必要阶段号随实体存档，真实库存、液位、加工进度留在设备中。读档后重建设备连接、监听并重新读数。事件队列和采样频率由共通层限制，补料重试次数由控制程序决定。

后续按能力组织模块。同一台机器可组合多个模块，专属能力再单独扩展。

| 能力 | 用途 | 当前边界 |
| --- | --- | --- |
| `electric` | 输入、输出、逻辑电平和脉冲 | 已接入公共目录 |
| `storage`、`screen`、`system` | 轻量存储、显示、世界与版本信息 | 现有 Lua 接口逐步接入，保留原调用路径 |
| `device` | 六邻格设备发现、类型和能力 | 支持只读快照和运行时连接 |
| `network` | 通过数据线和定向适配器发现远端设备 | 按本机可达地址连接，共用邻接设备的能力 |
| `inventory` | 物品标识、数量、容量、可用空间和槽位角色 | 已接入公共目录，只读 |
| `tank`、`machine`、`power` | 流体、进度、供电和电网故障 | 按设备实际支持的能力公开，只读 |
| `event` | 物品库存变化、连接与断开、暂不可读、超时与积压 | 已接入公共目录，每个运行实例独立监听 |

## 第一个跨语言验收场景

将原料箱、抓取机、电炉依次摆放，终端邻接电炉，另接一路逻辑电路到抓取机。VoltNet 负责供电。玩家选择原料和目标库存。

1. 读取电炉进料槽内指定原料的数量。失联或读数无效时停止补料并报告原因，避免把未知库存当成零。
2. 低于阈值时发一次脉冲，留出抓取机冷却时间，再读库存。脉冲发出只表示请求已送出。结合加工消耗和连续观察结果判断是否有进展。
3. 达到阈值时停发。连续无进展时限制重试并提示检查来源、目标容量和接线。重新上电时先读现场再决定是否补料。

同一次库存查询在 Lua 里是函数调用，在积木里是数量积木，在节点图里有库存、物品、槽位用途输入和整数输出。三者应报告一致的失联原因。
