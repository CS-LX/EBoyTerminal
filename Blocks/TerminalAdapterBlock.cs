using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace EBoyTerminal;

/// <summary>放置时点击的机器是唯一目标。底板贴住目标方块，接入数据线后才绘制引线。</summary>
public sealed class TerminalAdapterBlock : TerminalNetworkBlock, IRotatableDevice {
    public static int Index = 557;
    readonly BlockMesh[] m_mounts = new BlockMesh[6];
    BlockMesh m_item = null!;

    internal static int TargetFace(int value) => Terrain.ExtractData(value) & 7;

    public int GetNextDirection(int value, bool reverse = false) =>
        Terrain.ReplaceData(value, (TargetFace(value) + (reverse ? 5 : 1)) % 6);

    public override BlockPlacementData GetPlacementValue(SubsystemTerrain subsystemTerrain, ComponentMiner componentMiner,
        int value, TerrainRaycastResult raycastResult) => new() {
        CellFace = raycastResult.CellFace,
        Value = Terrain.ReplaceData(value, CellFace.OppositeFace(raycastResult.CellFace.Face))
    };

    public override void Initialize() {
        base.Initialize();
        for (int face = 0; face < 6; face++) m_mounts[face] = TerminalAdapterMesh.Build(face);
        m_item = new BlockMesh();
        m_item.AppendBlockMesh(m_mounts[2]);
        m_item.TransformPositions(Matrix.CreateTranslation(-m_item.CalculateBoundingBox().Center()));
    }

    public override int GetFaceTextureSlot(int face, int value) => 107;

    internal override int WireFaces(int value) {
        int faces = base.WireFaces(value);
        int target = TargetFace(value);
        return faces == 0 || target >= 6 ? -1 : faces | (1 << target);
    }

    internal override BlockMesh Mount(int value) => m_mounts[TargetFace(value) % 6];

    protected override void AddMountBoxes(int value, List<BoundingBox> boxes) {
        TerminalAdapterMesh.AddBoxes(TargetFace(value) % 6, boxes);
    }

    public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size,
        ref Matrix matrix, DrawBlockEnvironmentData environmentData) =>
        BlocksManager.DrawMeshBlock(primitivesRenderer, m_item, IndustrialModLoader.IETexture, color, size, ref matrix, environmentData);
}
