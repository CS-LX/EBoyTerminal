using Engine;
using Game;

namespace EBoyTerminal;

/// <summary>以贴合机器的面为原点，尺寸按 1/16 格计算。壳体和接头使用工业图集。</summary>
internal static class TerminalAdapterMesh {
    static BoundingBox Part(int face, float x, float y, float depth, float width, float height, float thickness) {
        Vector3 normal = CellFace.FaceToVector3(face);
        Vector3 up = face < 4 ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 right = Vector3.Cross(up, normal);
        Vector3 center = new Vector3(0.5f) + (normal * (8 - depth - thickness / 2) + right * x + up * y) / 16;
        Vector3 half = (right * width + up * height + normal * thickness) / 32;
        return new(Vector3.Min(center - half, center + half), Vector3.Max(center - half, center + half));
    }

    internal static void AddBoxes(int face, List<BoundingBox> boxes) {
        boxes.Add(Part(face, 0, 0, 0, 10, 10, 1));
        boxes.Add(Part(face, 0, 0, 1, 8, 8, 1.5f));
        boxes.Add(Part(face, 0, 0, 2.5f, 4, 4, 1.5f));
        boxes.Add(Part(face, 0, 0, 4, 2.5f, 2.5f, 0.25f));
    }

    internal static BlockMesh Build(int face) {
        BlockMesh mesh = new();
        List<BoundingBox> boxes = [];
        AddBoxes(face, boxes);
        AddPart(mesh, boxes[0], 100, Color.White);
        AddPart(mesh, boxes[1], 107, Color.White);
        AddPart(mesh, boxes[2], 108, new Color(155, 165, 169));
        AddPart(mesh, boxes[3], 100, Color.White);
        AddPart(mesh, Part(face, 0, -3, 2.5f, 4, 0.5f, 0.125f), 107, new Color(66, 203, 197));
        for (int i = -1; i <= 1; i++) {
            AddPart(mesh, Part(face, 1.25f * i, 3, 2.5f, 0.75f, 0.5f, 0.125f), 19, Color.White);
        }
        mesh.Trim();
        return mesh;
    }

    static void AddPart(BlockMesh mesh, BoundingBox box, int slot, Color tint) {
        Vector3 center = (box.Min + box.Max) * 0.5f;
        Vector3 half = (box.Max - box.Min) * 0.5f;
        Vector2 uv = new(slot % 16, slot / 16);
        for (int face = 0; face < 6; face++) {
            Vector3 normal = CellFace.FaceToVector3(face);
            Vector3 up = face < 4 ? Vector3.UnitY : Vector3.UnitZ;
            Vector3 right = Vector3.Cross(up, normal);
            Color shade = Color.MultiplyColorOnly(tint, LightingManager.CalculateLighting(normal));
            int start = mesh.Vertices.Count;
            for (int corner = 0; corner < 4; corner++) {
                int x = corner >= 2 ? 1 : -1;
                int y = corner is 1 or 2 ? 1 : -1;
                mesh.Vertices.Add(new BlockMeshVertex {
                    Position = center + (normal + right * x + up * y) * half,
                    TextureCoordinates = (uv + new Vector2(0.5f + x * 0.499f, 0.5f - y * 0.499f)) / 16,
                    Face = (byte)face,
                    Color = shade
                });
            }
            mesh.Indices.Add(start);
            mesh.Indices.Add(start + 1);
            mesh.Indices.Add(start + 2);
            mesh.Indices.Add(start);
            mesh.Indices.Add(start + 2);
            mesh.Indices.Add(start + 3);
        }
    }
}
