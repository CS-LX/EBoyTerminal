using System.Collections.Concurrent;
using EBoyTerminal.Api;
using Engine;
using Game;
using GameEntitySystem;
using SCIENEW;
using SCIENEW.ProductionIO;
using SCIENEW.VoltNet;

namespace EBoyTerminal;

/// <summary>邻接和数据线共用同一套现场检查。只缓存类型契约，不保存设备实体。</summary>
public sealed class ComponentMoonTerminalDevices : Component {
    static readonly TerminalDeviceSide[] m_sides = Enum.GetValues<TerminalDeviceSide>();
    static readonly ConcurrentDictionary<Type, Type[]> m_requiredComponents = new();

    [TerminalMethod("list", TerminalOperation.Query, "列出六个相邻位置上当前可读取的设备。")]
    internal TerminalDeviceInfo[] List() {
        var neighbors = FindNeighbors();
        List<TerminalDeviceInfo> result = [];
        foreach (var side in m_sides) {
            if (neighbors.TryRead(side, out var device) && device is { } found) result.Add(found.Info);
        }
        return result.ToArray();
    }

    [TerminalMethod("get", TerminalOperation.Query, "读取该侧设备的类型和能力。没有设备时返回 nil。")]
    internal TerminalDeviceInfo? Get(TerminalDeviceSide side) => Read(side)?.Info;

    [TerminalMethod("connect", TerminalOperation.Query, "连接该侧设备。设备被拆除或替换后需要重新连接。")]
    internal TerminalDeviceRef Connect(TerminalDeviceSide side) => new(this, Read(side)
        ?? throw new TerminalApiException(TerminalApiError.InvalidTarget, "no device on this side"));

    // 只在解析现场时使用，不向脚本暴露游戏对象。
    internal readonly record struct Neighbor(TerminalDeviceInfo Info, Point3 Position, Entity? Entity,
        IInventory? Inventory, ITank? Tank, ICraftingProgress? Machine, VoltElement? Power);

    internal Neighbor? Read(TerminalDeviceSide side) {
        if (!FindNeighbors().TryRead(side, out var device)) {
            throw new TerminalApiException(TerminalApiError.InvalidTarget, $"device at {side.ToString().ToLowerInvariant()} unavailable");
        }
        return device;
    }

    [TerminalMethod("has", TerminalOperation.Query, "检查该侧设备是否具备指定能力。")]
    internal bool Has(TerminalDeviceSide side, TerminalDeviceCapability capability) =>
        Get(side)?.Capabilities.Contains(capability) == true;

    internal Neighborhood FindNeighbors() {
        var terminal = Entity?.FindComponent<ComponentMoonTerminal>(throwOnError: false);
        if (terminal is { IsPowered: false }) {
            throw new TerminalApiException(TerminalApiError.DeviceRejected, "terminal is unpowered");
        }
        var block = Entity?.FindComponent<ComponentBlockEntity>(throwOnError: false);
        var terrain = Entity?.Project?.FindSubsystem<SubsystemTerrain>(throwOnError: false)?.Terrain;
        var entities = Entity?.Project?.FindSubsystem<SubsystemBlockEntities>(throwOnError: false);
        if (terminal == null || block == null || terrain == null || entities == null
            || entities.GetBlockEntity(block.Coordinates) != block
            || !TryReadCell(terrain, block.Coordinates, out int value)
            || BlocksManager.Blocks[Terrain.ExtractContents(value)] is not MoonTerminalBlock) {
            throw new TerminalApiException(TerminalApiError.InvalidTarget, "terminal is not ready");
        }
        return new(terrain, entities, block.Coordinates, MoonTerminalBlock.GetFacing(value));
    }

    internal static bool TryReadCell(Terrain terrain, Point3 point, out int value) {
        value = 0;
        if (!terrain.IsCellValid(point)) return true;
        if (terrain.GetChunkAtCell(point) is not { State: >= TerrainChunkState.InvalidLight }) return false;
        value = terrain.GetCellValue(point);
        return true;
    }

    internal readonly record struct Neighborhood(Terrain Terrain, SubsystemBlockEntities Entities, Point3 Origin, int Facing) {
        // false 表示暂时无法确定，true + null 表示已确认没有设备。
        public bool TryRead(TerminalDeviceSide side, out Neighbor? neighbor) =>
            TryReadAt(Origin + CellFace.FaceToPoint3(side.Face(Facing)), side, null, out neighbor);

        internal bool TryReadAt(Point3 point, TerminalDeviceSide side, string? address, out Neighbor? neighbor) {
            neighbor = null;
            if (!TryReadCell(Terrain, point, out int value)) return false;
            int contents = Game.Terrain.ExtractContents(value);
            if (contents == 0) return true;
            Block block = BlocksManager.Blocks[contents];
            // 503 的常规渲染路径会将越界编号回退到第一个设备，脚本不能将它当成真实机器。
            if (block == null || block is BaseDeviceBlock
                && (uint)DevicesUtils.GetDeviceIndex(value) >= DevicesBlockManager.Devices.Length) return false;
            object provider = BlockInterfaceResolver.GetInterfaceProviderByValue(value);
            var entity = Entities.GetBlockEntity(point)?.Entity;
            if (provider is DeviceBlock) {
                var expected = m_requiredComponents.GetOrAdd(provider.GetType(), static type => type.GetInterfaces()
                    .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityDevice<>))
                    .Select(i => i.GenericTypeArguments[0]).ToArray());
                foreach (Type required in expected) {
                    if (entity == null || !entity.Components.Any(required.IsInstanceOfType)) return false;
                }
            }
            List<TerminalDeviceCapability> capabilities = [];
            var inventory = entity?.FindComponent<IInventory>(throwOnError: false);
            var tank = entity?.FindComponent<ITank>(throwOnError: false);
            var machine = entity?.FindComponent<ICraftingProgress>(throwOnError: false);
            VoltElement? power = null;
            if (inventory != null) capabilities.Add(TerminalDeviceCapability.Inventory);
            if (tank != null) capabilities.Add(TerminalDeviceCapability.Tank);
            if (provider is IVoltDevice) {
                capabilities.Add(TerminalDeviceCapability.Power);
                power = Entities.Project.FindSubsystem<SubsystemVoltNet>(throwOnError: false)?.GetVoltElement(point);
            }
            if (provider is IFluidTransferrerDevice) capabilities.Add(TerminalDeviceCapability.Fluid);
            if (provider is not (DeviceBlock or IElectricElementDevice) && capabilities.Count == 0) return true;
            if (provider is IElectricElementDevice or IElectricElementBlock) capabilities.Add(TerminalDeviceCapability.Electric);
            if (machine != null) capabilities.Add(TerminalDeviceCapability.Machine);
            string id = block.GetCraftingId(value);
            if (string.IsNullOrWhiteSpace(id)) return false;
            neighbor = new(new TerminalDeviceInfo(side, id, capabilities, address), point, entity, inventory, tank, machine, power);
            return true;
        }
    }
}
