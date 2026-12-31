using Game;

namespace EBoyTerminal.Api;

/// <summary>站在屏幕前观察时的六个物理邻格，与电路接线侧独立。</summary>
public enum TerminalDeviceSide {
    Front, Right, Back, Left, Top, Bottom
}

internal static class TerminalDeviceSides {
    internal static int Face(this TerminalDeviceSide side, int facing) => side switch {
        TerminalDeviceSide.Front => facing,
        TerminalDeviceSide.Right => (facing + 1) % 4,
        TerminalDeviceSide.Back => CellFace.OppositeFace(facing),
        TerminalDeviceSide.Left => (facing + 3) % 4,
        TerminalDeviceSide.Top => 4,
        TerminalDeviceSide.Bottom => 5,
        _ => throw new TerminalApiException(TerminalApiError.InvalidArgument, "invalid side")
    };
}

public enum TerminalDeviceCapability {
    Inventory, Tank, Power, Electric, Fluid, Machine
}

/// <summary>一次只读查询的结果。无需持有世界、方块实体或 Lua 对象。</summary>
public sealed class TerminalDeviceInfo {
    public TerminalDeviceSide Side { get; }
    public string Type { get; }
    public IReadOnlyList<TerminalDeviceCapability> Capabilities { get; }

    internal TerminalDeviceInfo(TerminalDeviceSide side, string type, List<TerminalDeviceCapability> capabilities) {
        Side = side;
        Type = type;
        Capabilities = capabilities.AsReadOnly();
    }
}
