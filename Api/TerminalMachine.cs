namespace EBoyTerminal.Api;

internal sealed class TerminalMachine(TerminalDeviceRef device) {
    [TerminalMethod("progress", TerminalOperation.Query, "读取本轮加工进度，范围为 0 到 1。")]
    internal float Progress() {
        float? value = device.Resolve().Machine?.CraftingProgress;
        return value is >= 0f and <= 1f ? value.Value
            : throw new TerminalApiException(TerminalApiError.InvalidTarget, "machine progress unavailable");
    }
}
