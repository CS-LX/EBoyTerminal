using Engine;
using GameEntitySystem;
using SCIENEW.VoltNet;

namespace EBoyTerminal.Api;

/// <summary>本次连接的身份，不持有世界的强引用，也不会按方向自动改绑另一台机器。</summary>
public sealed class TerminalDeviceRef {
    readonly WeakReference<ComponentMoonTerminalDevices> m_owner;
    readonly WeakReference<Entity>? m_entity;
    readonly WeakReference<VoltElement>? m_powerIdentity;
    readonly Point3 m_position;
    readonly TerminalNetwork.Route? m_route;
    public TerminalDeviceInfo Info { get; }

    internal TerminalDeviceRef(ComponentMoonTerminalDevices owner, ComponentMoonTerminalDevices.Neighbor neighbor,
        TerminalNetwork.Route? route = null) {
        m_owner = new(owner);
        m_route = route;
        m_entity = neighbor.Entity == null ? null : new(neighbor.Entity);
        // 无实体的供电方块用电网单元区分同一位置的两次安装。
        if (m_entity == null && neighbor.Power != null) m_powerIdentity = new(neighbor.Power);
        m_position = neighbor.Position;
        Info = neighbor.Info;
    }

    internal ComponentMoonTerminalDevices.Neighbor Resolve() {
        if (!m_owner.TryGetTarget(out var owner)
            || (m_route == null ? owner.Read(Info.Side) : m_route.Read(owner, m_position, Info)) is not { } current
            || !Matches(current)) {
            throw new TerminalApiException(TerminalApiError.InvalidTarget, "device disconnected or replaced");
        }
        return current;
    }

    internal bool Matches(ComponentMoonTerminalDevices.Neighbor current) {
        if (current.Position != m_position || current.Info.Type != Info.Type) return false;
        if (m_entity != null) return m_entity.TryGetTarget(out var target) && current.Entity == target;
        if (current.Entity != null) return false;
        return m_powerIdentity == null ? current.Power == null
            : m_powerIdentity.TryGetTarget(out var power) && current.Power == power;
    }
}
