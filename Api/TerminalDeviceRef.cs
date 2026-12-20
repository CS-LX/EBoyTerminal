using Engine;
using GameEntitySystem;

namespace EBoyTerminal.Api;

/// <summary>本次连接的身份，不持有世界的强引用，也不会按方向自动改绑另一台机器。</summary>
public sealed class TerminalDeviceRef {
    readonly WeakReference<ComponentMoonTerminalDevices> m_owner;
    readonly WeakReference<Entity>? m_entity;
    readonly Point3 m_position;
    public TerminalDeviceInfo Info { get; }

    internal TerminalDeviceRef(ComponentMoonTerminalDevices owner, ComponentMoonTerminalDevices.Neighbor neighbor) {
        m_owner = new(owner);
        m_entity = neighbor.Entity == null ? null : new(neighbor.Entity);
        m_position = neighbor.Position;
        Info = neighbor.Info;
    }

    internal ComponentMoonTerminalDevices.Neighbor Resolve() {
        if (!m_owner.TryGetTarget(out var owner) || owner.Read(Info.Side) is not { } current
            || current.Position != m_position || current.Info.Type != Info.Type
            || (m_entity == null ? current.Entity != null : !m_entity.TryGetTarget(out var target) || current.Entity != target)) {
            throw new TerminalApiException(TerminalApiError.InvalidTarget, "device disconnected or replaced");
        }
        return current;
    }
}
