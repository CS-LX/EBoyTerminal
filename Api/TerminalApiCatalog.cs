using Game;

namespace EBoyTerminal.Api;

/// <summary>只保存可用操作的定义。设备实例由调用方从当前终端取得。</summary>
public static class TerminalApiCatalog {
    public static IReadOnlyDictionary<string, TerminalApiModule> Modules { get; } = Build();

    static IReadOnlyDictionary<string, TerminalApiModule> Build() {
        TerminalApiModule[] modules = [
            new("electric", typeof(ComponentMoonTerminalElectric),
                TerminalApiChoices.FromEnum<ElectricConnectorDirection>(("back", ElectricConnectorDirection.In))),
            new("device", typeof(ComponentMoonTerminalDevices),
                TerminalApiChoices.FromEnum<TerminalDeviceSide>(), TerminalApiChoices.FromEnum<TerminalDeviceCapability>())
        ];
        return modules.ToDictionary(module => module.Id, StringComparer.Ordinal).AsReadOnly();
    }
}
