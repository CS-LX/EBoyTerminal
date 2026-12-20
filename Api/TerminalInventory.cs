using Game;
using SCIENEW.ProductionIO;

namespace EBoyTerminal.Api;

/// <summary>只在本次调用内使用邻格库存。指定产线用途时，不走抓取机的全槽回退。</summary>
internal sealed class TerminalInventory(TerminalDeviceRef device) {
    [TerminalMethod("slots", TerminalOperation.Query, "列出指定用途的槽号，从 1 开始。省略用途时列出全部槽位。")]
    internal int[] Slots(TerminalInventoryRole role = TerminalInventoryRole.All) =>
        Open().Indices(role).Select(i => i + 1).ToArray();

    [TerminalMethod("item", TerminalOperation.Query, "读取槽内物品标识，空槽返回 nil。")]
    internal string? Item(int slot) {
        IInventory inventory = Open().Inventory;
        if (slot < 1 || slot > inventory.SlotsCount) {
            throw new TerminalApiException(TerminalApiError.InvalidArgument, "slot out of range");
        }
        return InventoryItem.Read(inventory, slot - 1).Id();
    }

    [TerminalMethod("count", TerminalOperation.Query, "统计指定槽位中已有的物品数量。")]
    internal int Count(string item, TerminalInventoryRole role = TerminalInventoryRole.All) =>
        Open().Measure(item, role, includeSpace: false).Count;

    [TerminalMethod("space", TerminalOperation.Query, "计算指定槽位还能放入多少该物品。")]
    internal int Space(string item, TerminalInventoryRole role = TerminalInventoryRole.All) =>
        Open().Measure(item, role, includeSpace: true).Space;

    [TerminalMethod("capacity", TerminalOperation.Query, "统计已有数量与当前还能放入的数量之和。")]
    internal int Capacity(string item, TerminalInventoryRole role = TerminalInventoryRole.All) {
        var (count, space) = Open().Measure(item, role, includeSpace: true);
        return Total((long)count + space);
    }

    static int Total(long value) => value is >= 0 and <= int.MaxValue ? (int)value
        : throw new TerminalApiException(TerminalApiError.DeviceRejected, "inventory total out of range");

    InventoryView Open() {
        var neighbor = device.Resolve();
        var inventory = neighbor.Inventory
            ?? throw new TerminalApiException(TerminalApiError.DeviceRejected, "device has no inventory");
        var roles = inventory as IInventoryProductionSlots
            ?? neighbor.Entity?.FindComponent<IInventoryProductionSlots>(throwOnError: false);
        return new(inventory, roles);
    }

    readonly record struct InventoryView(IInventory Inventory, IInventoryProductionSlots? Roles) {
        public IEnumerable<int> Indices(TerminalInventoryRole role) {
            if (role == TerminalInventoryRole.All) return Enumerable.Range(0, Inventory.SlotsCount);
            var kind = role switch {
                TerminalInventoryRole.Input => ProductionSlotKind.Input,
                TerminalInventoryRole.Output => ProductionSlotKind.Output,
                TerminalInventoryRole.Consume => ProductionSlotKind.Consume,
                _ => throw new TerminalApiException(TerminalApiError.InvalidArgument, "invalid slot role")
            };
            int[] indices = Roles?.GetSlotIndices(kind).Distinct().ToArray() ?? [];
            if (indices.Length == 0) {
                throw new TerminalApiException(TerminalApiError.DeviceRejected, $"inventory has no {role.ToString().ToLowerInvariant()} slots");
            }
            foreach (int index in indices) {
                if (index < 0 || index >= Inventory.SlotsCount) {
                    throw new TerminalApiException(TerminalApiError.InvalidTarget, "inventory slots unavailable");
                }
            }
            return indices;
        }

        public (int Count, int Space) Measure(string item, TerminalInventoryRole role, bool includeSpace) {
            int requested = InventoryItem.Resolve(item);
            long count = 0, space = 0;
            foreach (int index in Indices(role)) {
                var stack = InventoryItem.Read(Inventory, index);
                if (stack.Count > 0) {
                    if (!stack.Matches(requested)) continue;
                    count += stack.Count;
                    // 同种设备的朝向、工具的磨损等数据可能不同，统计时同类，插入时必须能堆叠。
                    if (stack.Value != requested) continue;
                }
                if (includeSpace) space += Math.Max(0L, (long)Inventory.GetSlotCapacity(index, requested) - stack.Count);
            }
            return (Total(count), Total(space));
        }
    }
}
