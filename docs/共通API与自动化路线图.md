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

**进度**　共通层已接入 8 个电路操作、4 个邻接设备查询和 5 个库存查询。月之终端支持下拉补全。P2.2 已实现，下一步为 P2.3 自动补料。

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
3. 当前标量包括 `bool`、`string`、`int`、`float`、`double`。参数也可用已登记的枚举，返回值还支持 `void`、`int[]`、设备快照、快照数组和设备引用。新增数据形状时同步扩展 [公共类型转换](../Api/Core/TerminalApiParameter.cs)、返回类型检查、各前端的值转换与测试。设备代码中不引入脚本解释器的值类型。
4. [Lua 适配器](../Runtime/LuaTerminalApiAdapter.cs) 在脚本加载时为本机存在的模块生成表，在连接设备后为其支持的能力生成方法表。编辑器只读目录，不调用方法。Lua 便利函数继续放在 `Assets/Lua/lib/`，例如 `read` 是库中 `readInput` 的别名。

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

每个快照包含 `side`（方向）、`type`（设备或方块的合成标识）和 `capabilities`（能力名称数组）。`inventory` 表示物品库存，`tank` 表示储液，`power` 表示接入 VoltNet 的设备，`electric` 表示逻辑电路接口，`fluid` 表示流体传输接口。能力只描述设备支持什么，实际供电、库存数量和液位需要各自的查询。两个同型设备可以有相同的 `type`，用 `side` 区分。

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
- 只有实际提供库存的设备才有 `inventory`，其他设备该字段为 `nil`。编辑器静态提示已注册的潜在能力，实际支持情况以连接结果为准。`get` 返回的快照只提示数据字段。修改 Lua 表里的方向或设备名不会改变操作对象。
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

## 设备和编程界面的边界

- **公共目录**保存能力定义。积木与节点存稳定 ID 和参数，显示名称可本地化。签名不兼容时保留版本信息并安排迁移。查询可作为值或数据端口，动作必须显式触发，事件形成独立入口。
- **终端自己的设备表**维护当前可达的设备及各自能力。按位置或名称定位实例，按能力选择操作。同一台合金炉可以同时提供库存、流体、加工和供电能力。全局目录不持有世界实体。
- **设备驱动**优先复用 IE2 的 `IInventory`、`ITank`、`IInventoryProductionSlots`、`ITankProductionSlots` 和 VoltNet。进料、出料、消耗分别查询。普通容器无槽位角色时允许全库存查询，指定角色不受支持时明确报错。转移仍遵守设备容量、过滤与槽位规则。
- **编辑器**先读取静态目录，再结合局部变量、`require` 别名、返回类型和只读设备快照补全。未知类型不猜测，断线不触发写入。Lua 库中的便利函数单独提供语言层提示。
- **运行与存档**保留通电自启、掉电停机和轻量持久化。程序、配置和必要阶段号随实体存档，真实库存、液位、加工进度留在设备中。读档后重建设备连接并重新读数。后续为事件队列、每次更新的调用和重试设置上限。

后续按能力组织模块。同一台机器可组合多个模块，专属能力再单独扩展。

| 能力 | 用途 | 当前边界 |
| --- | --- | --- |
| `electric` | 输入、输出、逻辑电平和脉冲 | 已接入公共目录 |
| `storage`、`screen`、`system` | 轻量存储、显示、世界与版本信息 | 现有 Lua 接口逐步接入，保留原调用路径 |
| `device` | 六邻格设备发现、类型和能力 | 支持只读快照和运行时连接 |
| `inventory` | 物品标识、数量、容量、可用空间和槽位角色 | 已接入公共目录，只读 |
| `tank`、`machine`、`power` | 流体、进度、故障、供电和储能 | 按设备实际支持的能力公开 |
| `event` | 库存变化、连接与断开、超时 | 定义共用的事件内容和顺序，再映射到各语言入口 |

## 第一个跨语言验收场景

将原料箱、抓取机、电炉依次摆放，终端邻接电炉，另接一路逻辑电路到抓取机。VoltNet 负责供电。玩家选择原料和目标库存。

1. 读取电炉进料槽内指定原料的数量。失联或读数无效时停止补料并报告原因，避免把未知库存当成零。
2. 低于阈值时发一次脉冲，留出抓取机冷却时间，再读库存。脉冲发出只表示请求已送出。结合加工消耗和连续观察结果判断是否有进展。
3. 达到阈值时停发。连续无进展时限制重试并提示检查来源、目标容量和接线。重新上电时先读现场再决定是否补料。

同一次库存查询在 Lua 里是函数调用，在积木里是数量积木，在节点图里有库存、物品、槽位用途输入和整数输出。三者应报告一致的失联原因。
