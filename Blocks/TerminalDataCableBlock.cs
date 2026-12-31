using Engine;
using Engine.Graphics;
using Game;
using SCIENEW;

namespace EBoyTerminal;

public sealed class TerminalDataCableBlock : TerminalNetworkBlock {
    public static int Index = 556;
    BlockMesh? m_item;

    public override int GetFaceTextureSlot(int face, int value) => 19;

    public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size,
        ref Matrix matrix, DrawBlockEnvironmentData environmentData) {
        m_item ??= WireDrawingManager.GetStandaloneBlockMesh(Materials.Silver);
        BlocksManager.DrawMeshBlock(primitivesRenderer, m_item, IndustrialModLoader.IETexture, color * CableTint,
            size, ref matrix, environmentData);
    }
}
