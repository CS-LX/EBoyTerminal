namespace EBoyTerminal.Api;

public enum TerminalEventKind { Connected, Disconnected, Unavailable, Inventory, Timeout, Overflow }

/// <summary>只携带变化通知。库存和设备能力始终从当前连接重新读取。</summary>
public sealed record TerminalEvent(TerminalEventKind Kind, TerminalDeviceSide? Side, string? Type);

/// <summary>一个运行中的程序对应一个事件流。宿主按游戏时间推进，暂停期间不补采历史。</summary>
public sealed class TerminalEventStream(ComponentMoonTerminalDevices devices) {
    const float SampleInterval = 0.25f;
    const int QueueLimit = 32;
    readonly SortedDictionary<TerminalDeviceSide, Observation> m_watches = [];
    readonly Queue<TerminalEvent> m_pending = new();

    [TerminalMethod("watch", TerminalOperation.Action, "监听该侧的设备和库存变化。超时按秒计算，0 表示不发超时通知。")]
    internal void Watch(TerminalDeviceSide side, float timeout = 0) {
        if (!float.IsFinite(timeout) || timeout < 0) {
            throw new TerminalApiException(TerminalApiError.InvalidArgument, "invalid event timeout");
        }
        Unwatch(side);
        m_watches.Add(side, new Observation(timeout));
    }

    [TerminalMethod("unwatch", TerminalOperation.Action, "取消该侧的监听并丢弃该侧待处理的通知。")]
    internal void Unwatch(TerminalDeviceSide side) {
        if (!m_watches.Remove(side)) return;
        for (int i = m_pending.Count; i > 0; i--) {
            var message = m_pending.Dequeue();
            if (message.Side != side) m_pending.Enqueue(message);
        }
    }

    [TerminalMethod("poll", TerminalOperation.Action, "取出下一条通知，没有通知时立即返回 nil。")]
    internal TerminalEvent? Poll() => m_pending.TryDequeue(out var message) ? message : null;

    public void Reset() {
        m_watches.Clear();
        m_pending.Clear();
    }

    public void Advance(float dt) {
        if (m_watches.Count == 0 || !float.IsFinite(dt) || dt <= 0) return;
        foreach (var (side, watch) in m_watches) {
            if (!watch.Due(dt)) continue;
            try {
                Sample(side, watch, devices.Read(side));
            }
            catch (TerminalApiException) {
                if (watch.State != TerminalEventKind.Unavailable) {
                    Notify(watch, TerminalEventKind.Unavailable, side);
                    watch.Device = null;
                    watch.Inventory = [];
                }
            }
            if (watch.TimedOut) Notify(watch, TerminalEventKind.Timeout, side);
        }
    }

    void Sample(TerminalDeviceSide side, Observation watch, ComponentMoonTerminalDevices.Neighbor? current) {
        if (current is not { } neighbor) {
            if (watch.State != TerminalEventKind.Disconnected) {
                Notify(watch, TerminalEventKind.Disconnected, side);
                watch.Device = null;
                watch.Inventory = [];
            }
            return;
        }
        bool same = watch.Device?.Matches(neighbor) == true;
        int count = neighbor.Inventory?.SlotsCount ?? 0;
        bool changed = watch.Inventory.Length != count;
        if (changed) watch.Inventory = new InventoryItem[count];
        for (int i = 0; i < count; i++) {
            var item = InventoryItem.Read(neighbor.Inventory!, i);
            changed |= watch.Inventory[i] != item;
            watch.Inventory[i] = item;
        }
        if (!same) {
            if (watch.Device != null) Notify(watch, TerminalEventKind.Disconnected, side);
            watch.Device = new(devices, neighbor);
            Notify(watch, TerminalEventKind.Connected, side);
        }
        else if (changed) Notify(watch, TerminalEventKind.Inventory, side);
    }

    void Notify(Observation watch, TerminalEventKind kind, TerminalDeviceSide side) {
        if (kind is TerminalEventKind.Connected or TerminalEventKind.Disconnected or TerminalEventKind.Unavailable) {
            watch.State = kind;
        }
        watch.Idle = 0;
        if (m_pending.Count >= QueueLimit) {
            // 缺少中间事件后不能再按旧顺序推断现场，先提示所有监听方重新读取。
            m_pending.Clear();
            m_pending.Enqueue(new(TerminalEventKind.Overflow, null, null));
        }
        m_pending.Enqueue(new(kind, side, watch.Device?.Info.Type));
    }

    sealed class Observation(float timeout) {
        public TerminalEventKind? State;
        public TerminalDeviceRef? Device;
        public InventoryItem[] Inventory = [];
        public float Idle;
        public bool TimedOut => timeout > 0 && Idle >= timeout;
        float m_elapsed;

        public bool Due(float dt) {
            Idle += dt;
            m_elapsed += dt;
            if (m_elapsed < SampleInterval) return false;
            m_elapsed %= SampleInterval;
            return true;
        }
    }
}
