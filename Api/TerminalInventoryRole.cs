using SCIENEW.ProductionIO;

namespace EBoyTerminal.Api;

/// <summary>All 查询物理库存，其他选项只查询机器明确声明的产线槽。</summary>
public enum TerminalInventoryRole {
    All, Input, Output, Consume
}

/// <summary>两种库存共用用途校验。物品槽和流体槽分别向各自的提供者取号，不能互相回退。</summary>
internal static class TerminalSlots {
    internal static IEnumerable<int> Indices(int count, TerminalInventoryRole role,
        Func<ProductionSlotKind, IEnumerable<int>>? getIndices) {
        if (role == TerminalInventoryRole.All) return Enumerable.Range(0, count);
        var kind = role switch {
            TerminalInventoryRole.Input => ProductionSlotKind.Input,
            TerminalInventoryRole.Output => ProductionSlotKind.Output,
            TerminalInventoryRole.Consume => ProductionSlotKind.Consume,
            _ => throw new TerminalApiException(TerminalApiError.InvalidArgument, "invalid slot role")
        };
        int[] indices = getIndices?.Invoke(kind).Distinct().ToArray() ?? [];
        if (indices.Length == 0) {
            throw new TerminalApiException(TerminalApiError.DeviceRejected, $"device has no {role.ToString().ToLowerInvariant()} slots");
        }
        if (indices.Any(index => index < 0 || index >= count)) {
            throw new TerminalApiException(TerminalApiError.InvalidTarget, "device slots unavailable");
        }
        return indices;
    }
}
