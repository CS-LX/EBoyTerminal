namespace EBoyTerminal.Api;

/// <summary>站在屏幕前观察时的六个物理邻格，与电路接线侧独立。</summary>
public enum TerminalDeviceSide {
    Front, Right, Back, Left, Top, Bottom
}

public enum TerminalDeviceCapability {
    Inventory, Tank, Power, Electric, Fluid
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
