using Engine;
using Game;

namespace EBoyTerminal;

/// <summary>只给已连接过的线段分配临时身份。即使两次脚本读取间拆线又原位装回，旧连接也不会复活。</summary>
public sealed class SubsystemTerminalNetworkBlockBehavior : SubsystemBlockBehavior {
    readonly Dictionary<Point3, object> m_segments = [];

    internal object Identify(Point3 point) {
        if (!m_segments.TryGetValue(point, out var identity)) m_segments[point] = identity = new();
        return identity;
    }

    internal bool Matches(Point3 point, object identity) => m_segments.GetValueOrDefault(point) == identity;

    public override void OnBlockAdded(int value, int oldValue, int x, int y, int z) => RefreshShape(new(x, y, z));

    public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded) => RefreshShape(new(x, y, z));

    public override void OnNeighborBlockChanged(int x, int y, int z, int neighborX, int neighborY, int neighborZ) =>
        RefreshShape(new(x, y, z));

    void RefreshShape(Point3 point) {
        var terrain = SubsystemTerrain.Terrain;
        int value = terrain.GetCellValue(point);
        if (BlocksManager.Blocks[Terrain.ExtractContents(value)] is not TerminalNetworkBlock) return;
        int next = TerminalNetworkBlock.WithConnections(terrain, point, value);
        if (next != value) SubsystemTerrain.ChangeCell(point.X, point.Y, point.Z, next);
    }

    public override void OnBlockRemoved(int value, int newValue, int x, int y, int z) => m_segments.Remove(new(x, y, z));

    public override void OnBlockModified(int value, int oldValue, int x, int y, int z) {
        if (TerminalNetworkBlock.InstallationValue(value) != TerminalNetworkBlock.InstallationValue(oldValue)) {
            m_segments.Remove(new(x, y, z));
        }
    }

    public override void OnChunkDiscarding(TerrainChunk chunk) {
        foreach (var point in m_segments.Keys) {
            if (Terrain.ToChunk(point.X, point.Z) == chunk.Coords) {
                m_segments.Remove(point);
            }
        }
    }
}
