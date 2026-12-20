namespace EBoyTerminal.Api;

/// <summary>All 查询物理库存，其他选项只查询机器明确声明的产线槽。</summary>
public enum TerminalInventoryRole {
    All, Input, Output, Consume
}
