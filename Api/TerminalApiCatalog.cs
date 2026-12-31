using Game;

namespace EBoyTerminal.Api;

/// <summary>只保存可用操作的定义。设备实例由调用方从当前终端取得。</summary>
public static class TerminalApiCatalog {
    public static IReadOnlyDictionary<string, TerminalApiModule> Modules { get; } = Build();

    static IReadOnlyDictionary<string, TerminalApiModule> Build() {
        var sides = TerminalApiChoices.FromEnum<TerminalDeviceSide>();
        var roles = TerminalApiChoices.FromEnum<TerminalInventoryRole>();
        TerminalApiModule[] modules = [
            new("electric", typeof(ComponentMoonTerminalElectric),
                TerminalApiChoices.FromEnum<ElectricConnectorDirection>(("back", ElectricConnectorDirection.In)), sides),
            new("device", typeof(ComponentMoonTerminalDevices), sides, TerminalApiChoices.FromEnum<TerminalDeviceCapability>()),
            new("network", typeof(TerminalNetwork)),
            new("event", typeof(TerminalEventStream), sides),
            TerminalApiModule.ForCapability(TerminalDeviceCapability.Inventory, device => new TerminalInventory(device), roles),
            TerminalApiModule.ForCapability(TerminalDeviceCapability.Tank, device => new TerminalTank(device), roles),
            TerminalApiModule.ForCapability(TerminalDeviceCapability.Machine, device => new TerminalMachine(device)),
            TerminalApiModule.ForCapability(TerminalDeviceCapability.Power, device => new TerminalPower(device))
        ];
        return modules.ToDictionary(module => module.Id, StringComparer.Ordinal).AsReadOnly();
    }
}
