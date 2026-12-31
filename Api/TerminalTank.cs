using SCIENEW;
using SCIENEW.ProductionIO;

namespace EBoyTerminal.Api;

internal sealed class TerminalTank(TerminalDeviceRef device) {
    [TerminalMethod("slots", TerminalOperation.Query, "列出指定用途的流体槽号，从 1 开始。省略用途时列出全部流体槽。")]
    internal int[] Slots(TerminalInventoryRole role = TerminalInventoryRole.All) {
        var neighbor = device.Resolve();
        var tank = neighbor.Tank ?? throw Unavailable();
        var provider = tank as ITankProductionSlots
            ?? neighbor.Entity?.FindComponent<ITankProductionSlots>(throwOnError: false);
        return TerminalSlots.Indices(tank.TanksCount, role, provider == null ? null : provider.GetSlotIndices)
            .Select(index => index + 1).ToArray();
    }

    [TerminalMethod("fluid", TerminalOperation.Query, "读取流体标识，空槽返回 nil。")]
    internal string? Fluid(int slot = 1) => Read(slot).Fluid;

    [TerminalMethod("volume", TerminalOperation.Query, "读取该槽的流体体积。")]
    internal float Volume(int slot = 1) => Read(slot).Volume;

    [TerminalMethod("capacity", TerminalOperation.Query, "读取该槽的总容积。")]
    internal float Capacity(int slot = 1) => Read(slot).Capacity;

    [TerminalMethod("level", TerminalOperation.Query, "读取流体体积占总容积的比例，范围为 0 到 1。")]
    internal float Level(int slot = 1) {
        var reading = Read(slot);
        return reading.Volume / reading.Capacity;
    }

    (string? Fluid, float Volume, float Capacity) Read(int slot) {
        var tank = device.Resolve().Tank ?? throw Unavailable();
        if (slot < 1 || slot > tank.TanksCount) {
            throw new TerminalApiException(TerminalApiError.InvalidArgument, "tank slot out of range");
        }
        // 堆叠储罐由地形更新计算容量。查询不能触发重算，也不能将未就绪的 0 当作空罐。
        if (tank is ComponentFluidTank { IsCapacityResolved: false }) throw Unavailable();
        int index = slot - 1;
        float capacity = tank.GetTankOriginalCapacity(index);
        float volume = tank.GetTankVolume(index);
        if (!float.IsFinite(capacity) || capacity <= 0 || !float.IsFinite(volume) || volume < 0 || volume > capacity) {
            throw Unavailable();
        }
        if (volume == 0) return (null, volume, capacity);
        int value = tank.GetTankValue(index);
        int id = FluidsManager.GetFluidIndex(value);
        if (id == 0 || FluidsManager.Fluids is not { } fluids || id >= fluids.Length || fluids[id] is not { } fluid
            || FluidsManager.GetFluidData(value) >= fluid.GetCongenericFluidCount()) throw Unavailable();
        string name = fluid.GetCraftingID(value);
        if (string.IsNullOrWhiteSpace(name)) throw Unavailable();
        return (name, volume, capacity);
    }

    static TerminalApiException Unavailable() => new(TerminalApiError.InvalidTarget, "tank reading unavailable");
}
