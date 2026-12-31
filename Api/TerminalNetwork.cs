using Engine;
using Game;
using static EBoyTerminal.ComponentMoonTerminalDevices;

namespace EBoyTerminal.Api;

/// <summary>只沿已加载的数据线查找适配器。地址仅用于匹配扫描结果，绝不解析为任意世界坐标。</summary>
public sealed class TerminalNetwork(ComponentMoonTerminalDevices devices) {
    internal const int MaxSegments = 256;
    static readonly TerminalDeviceSide[] m_sides = Enum.GetValues<TerminalDeviceSide>();

    [TerminalMethod("list", TerminalOperation.Query, "列出数据线和适配器当前能接通的设备，每台设备只列一次。")]
    internal TerminalDeviceInfo[] List() => Scan(devices.FindNeighbors()).Select(item => item.Device.Info).ToArray();

    [TerminalMethod("connect", TerminalOperation.Query, "按列表中的地址连接远端设备。拆线、转动适配器或换机后需重新连接。")]
    internal TerminalDeviceRef Connect(string address) {
        if (string.IsNullOrEmpty(address)) {
            throw new TerminalApiException(TerminalApiError.InvalidArgument, "network address required");
        }
        var site = devices.FindNeighbors();
        foreach (var item in Scan(site, address)) {
            var network = site.Entities.Project.FindSubsystem<SubsystemTerminalNetworkBlockBehavior>(throwOnError: false)
                ?? throw new TerminalApiException(TerminalApiError.InvalidTarget, "network unavailable");
            return new(devices, item.Device, new Route(site.Origin, item.Adapter, network));
        }
        throw new TerminalApiException(TerminalApiError.InvalidTarget, "network device unreachable");
    }

    internal sealed record Segment(Point3 Position, int Value, TerminalDeviceSide Side, Segment? Previous);

    // 多源广度优先，先经过的最短线路胜出。机器和适配器都不允许充当中继。
    static List<(Neighbor Device, Segment Adapter)> Scan(Neighborhood site, string? requested = null) {
        List<(Neighbor, Segment)> found = [];
        Queue<Segment> queue = new();
        HashSet<Point3> visited = [site.Origin];
        HashSet<Point3> targets = [];
        int count = 0;

        void Visit(Point3 point, int face, TerminalDeviceSide side, Segment? previous) {
            if (visited.Contains(point) || !TryReadCell(site.Terrain, point, out int value)) return;
            var block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
            if (block is not TerminalNetworkBlock || !TerminalNetworkBlock.AcceptsWire(value, CellFace.OppositeFace(face))) return;
            visited.Add(point);
            if (++count > MaxSegments) {
                throw new TerminalApiException(TerminalApiError.DeviceRejected, $"network exceeds {MaxSegments} segments");
            }
            queue.Enqueue(new(point, TerminalNetworkBlock.InstallationValue(value), side, previous));
        }

        foreach (var side in m_sides) {
            int face = side.Face(site.Facing);
            Visit(site.Origin + CellFace.FaceToPoint3(face), face, side, null);
        }
        while (queue.TryDequeue(out var segment)) {
            if (BlocksManager.Blocks[Terrain.ExtractContents(segment.Value)] is TerminalDataCableBlock) {
                for (int face = 0; face < 6; face++) {
                    Visit(segment.Position + CellFace.FaceToPoint3(face), face, segment.Side, segment);
                }
                continue;
            }
            int targetFace = TerminalAdapterBlock.TargetFace(segment.Value);
            if (targetFace >= 6) continue;
            Point3 target = segment.Position + CellFace.FaceToPoint3(targetFace);
            if (target == site.Origin || !targets.Add(target)) continue;
            Point3 offset = target - site.Origin;
            string address = FormattableString.Invariant($"{offset.X},{offset.Y},{offset.Z}");
            // 连接时只解析所选机器，但仍检查整张网络的规模，避免超限时返回部分结果。
            if (requested != null && requested != address) continue;
            if (site.TryReadAt(target, segment.Side, address, out var neighbor) && neighbor is { } device) {
                found.Add((device, segment));
            }
        }
        return found;
    }

    /// <summary>只保留选中路径的位置、方块值和安装身份。每次读写沿原路校验，不重新遍历整个网络。</summary>
    internal sealed class Route {
        readonly Point3 m_origin;
        readonly List<(Point3 Position, int Value, object Identity)> m_segments = [];

        internal Route(Point3 origin, Segment adapter, SubsystemTerminalNetworkBlockBehavior network) {
            m_origin = origin;
            for (Segment? part = adapter; part != null; part = part.Previous) {
                m_segments.Add((part.Position, part.Value, network.Identify(part.Position)));
            }
        }

        internal Neighbor? Read(ComponentMoonTerminalDevices owner, Point3 target, TerminalDeviceInfo info) {
            var site = owner.FindNeighbors();
            var network = site.Entities.Project.FindSubsystem<SubsystemTerminalNetworkBlockBehavior>(throwOnError: false);
            if (site.Origin != m_origin || network == null) return null;
            foreach (var (point, value, identity) in m_segments) {
                if (!network.Matches(point, identity) || !TryReadCell(site.Terrain, point, out int current)
                    || TerminalNetworkBlock.InstallationValue(current) != value) return null;
            }
            return site.TryReadAt(target, info.Side, info.Address, out var neighbor) ? neighbor : null;
        }
    }
}
