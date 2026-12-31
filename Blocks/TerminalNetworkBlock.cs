using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace EBoyTerminal;

/// <summary>与工业导线同样可穿过。低三位保留朝向，高六位记录选取和绘制所需的接线面。</summary>
public abstract class TerminalNetworkBlock : Block {
    const int FaceBits = 63 << 3;
    protected static readonly Color CableTint = new(88, 195, 189);
    readonly BoundingBox[]?[] m_boxes = new BoundingBox[(FaceBits | 7) + 1][];

    protected TerminalNetworkBlock() {
        IsCollidable = false;
        IsTransparent = true;
    }

    public override string GetCategory(int value) => IEConstants.BlockCategory.Devices;

    internal static int InstallationValue(int value) =>
        Terrain.ReplaceData(Terrain.ReplaceLight(value, 0), Terrain.ExtractData(value) & ~FaceBits);

    internal static bool AcceptsWire(int value, int face) {
        var block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
        if (block is not TerminalAdapterBlock) return block is TerminalDataCableBlock or MoonTerminalBlock;
        int target = TerminalAdapterBlock.TargetFace(value);
        return target < 6 && target != face;
    }

    internal static int WithConnections(Terrain terrain, Point3 point, int value) {
        int faces = 0;
        bool adapter = BlocksManager.Blocks[Terrain.ExtractContents(value)] is TerminalAdapterBlock;
        for (int face = 0; face < 6; face++) {
            if (adapter && !AcceptsWire(value, face)) continue;
            int other = terrain.GetCellValue(point + CellFace.FaceToPoint3(face));
            if (adapter && BlocksManager.Blocks[Terrain.ExtractContents(other)] is TerminalAdapterBlock) continue;
            if (AcceptsWire(other, CellFace.OppositeFace(face))) faces |= 1 << face;
        }
        return Terrain.ReplaceData(value, (Terrain.ExtractData(value) & ~FaceBits) | faces << 3);
    }

    // -1 表示未插线的适配器，0 表示独立的导线中心。
    internal virtual int WireFaces(int value) => (Terrain.ExtractData(value) & FaceBits) >> 3;
    internal virtual BlockMesh? Mount(int value) => null;

    public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry,
        int value, int x, int y, int z) {
        var subset = geometry.GetGeometry(IndustrialModLoader.IETexture).SubsetAlphaTest;
        if (Mount(value) is { } mount) {
            generator.GenerateShadedMeshVertices(this, x, y, z, mount, Color.White, null, null, subset);
        }
        int faces = WireFaces(value);
        if (faces < 0) return;
        var wire = WireDrawingManager.m_meshes[Materials.Silver];
        generator.GenerateShadedMeshVertices(this, x, y, z, wire.CenterMesh, CableTint, null, null, subset);
        for (int face = 0; face < 6; face++) {
            if ((faces & (1 << face)) != 0) {
                generator.GenerateShadedMeshVertices(this, x, y, z, wire.AroundMeshes[face], CableTint, null, null, subset);
            }
        }
    }

    public override BoundingBox[] GetCustomCollisionBoxes(SubsystemTerrain terrain, int value) {
        // 宿主射线按方块值取框，没有坐标。与地形网格共用接线面，空隙不会挡住后面的机器。
        int key = Terrain.ExtractData(value) & (FaceBits | 7);
        return m_boxes[key] ??= BuildBoxes(value);
    }

    protected virtual void AddMountBoxes(int value, List<BoundingBox> boxes) { }

    BoundingBox[] BuildBoxes(int value) {
        List<BoundingBox> boxes = [];
        AddMountBoxes(value, boxes);
        int faces = WireFaces(value);
        if (faces >= 0) {
            Vector3 min = new(7f / 16), max = new(9f / 16);
            if (faces == 0) boxes.Add(new(min, max));
            for (int face = 0; face < 6; face++) {
                if ((faces & (1 << face)) == 0) continue;
                Vector3 offset = CellFace.FaceToVector3(face) * (7f / 16);
                boxes.Add(new(min + Vector3.Min(offset, Vector3.Zero), max + Vector3.Max(offset, Vector3.Zero)));
            }
        }
        return boxes.ToArray();
    }

}
