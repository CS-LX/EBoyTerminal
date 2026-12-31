using SCIENEW.VoltNet;

namespace EBoyTerminal.Api;

internal sealed class TerminalPower(TerminalDeviceRef device) {
    WorkState Read() {
        var state = device.Resolve().Power?.CurrentWorkState;
        return state.HasValue && Enum.IsDefined(state.Value) ? state.Value
            : throw new TerminalApiException(TerminalApiError.InvalidTarget, "power status unavailable");
    }

    [TerminalMethod("state", TerminalOperation.Query, "读取供电状态：active、underpowered、overloaded 或 broken。")]
    internal string State() => Read().ToString().ToLowerInvariant();

    [TerminalMethod("isActive", TerminalOperation.Query, "检查设备是否正常供电。加工进度需单独查询。")]
    internal bool IsActive() => Read() == WorkState.Active;

    [TerminalMethod("isFaulted", TerminalOperation.Query, "检查设备是否过载或损坏。供电不足时返回假。")]
    internal bool IsFaulted() => Read() is WorkState.Overloaded or WorkState.Broken;
}
