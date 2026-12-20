using Game;

namespace EBoyTerminal.Api;

/// <summary>只保存可用操作的定义。设备实例由调用方从当前终端取得。</summary>
public static class TerminalApiCatalog {
    public static IReadOnlyDictionary<string, TerminalApiModule> Modules { get; } = Build();

    static IReadOnlyDictionary<string, TerminalApiModule> Build() {
        var sides = TerminalApiChoices.FromEnum<TerminalDeviceSide>();
        TerminalApiModule[] modules = [
            new("electric", typeof(ComponentMoonTerminalElectric),
                TerminalApiChoices.FromEnum<ElectricConnectorDirection>(("back", ElectricConnectorDirection.In)), sides),
            new("device", typeof(ComponentMoonTerminalDevices), sides, TerminalApiChoices.FromEnum<TerminalDeviceCapability>()),
            TerminalApiModule.ForCapability(TerminalDeviceCapability.Inventory,
                device => new TerminalInventory(device), TerminalApiChoices.FromEnum<TerminalInventoryRole>())
        ];
        return modules.ToDictionary(module => module.Id, StringComparer.Ordinal).AsReadOnly();
    }
}
