using System.Globalization;
using Engine;
using Game;
using GameEntitySystem;
using EBoyTerminal.Api;
using TemplatesDatabase;
using EBoyTerminal.Electric;

namespace EBoyTerminal {
    /// <summary>
    /// 月之终端逻辑电路 IO。使用宿主 <see cref="ElectricConnectorDirection"/> 相对接线（Top/Left/Bottom/Right/In）。
    /// </summary>
    public class ComponentMoonTerminalElectric : Component {
        public const string OutputVoltagesKey = "ElectricOutputVoltages";

        const int DirectionCount = 5;
        const float VoltageEpsilon = 0.0001f;

        readonly float[] m_inputVoltages = new float[DirectionCount];
        readonly float[] m_stableOutputVoltages = new float[DirectionCount];
        readonly float[] m_pulseVoltages = new float[DirectionCount];
        readonly int[] m_pulseReleaseCircuitSteps = new int[DirectionCount];

        ComponentMoonTerminal m_terminal = null!;
        ComponentBlockEntity? m_blockEntity;
        SubsystemElectricity? m_subsystemElectricity;
        MoonTerminalElectricElement? m_electricElement;

        public bool IsIoEnabled => Terminal.IsPowered;

        ComponentMoonTerminal Terminal =>
            m_terminal ?? Entity.FindComponent<ComponentMoonTerminal>(throwOnError: true);

        public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap) {
            m_terminal = Entity.FindComponent<ComponentMoonTerminal>(throwOnError: true);
            m_blockEntity = Entity.FindComponent<ComponentBlockEntity>(throwOnError: false);
            m_subsystemElectricity = Project.FindSubsystem<SubsystemElectricity>(throwOnError: false);
            LoadOutputVoltages(valuesDictionary.GetValue(OutputVoltagesKey, string.Empty));
        }

        public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap) {
            valuesDictionary.SetValue(OutputVoltagesKey, SerializeOutputVoltages());
        }

        public void BindElectricElement(MoonTerminalElectricElement element) {
            m_electricElement = element;
        }

        [TerminalMethod("readOutput", TerminalOperation.Query, "读取本机当前输出电平，包含脉冲。")]
        public float GetOutputVoltage(ElectricConnectorDirection direction) {
            if (!IsValidDirection(direction) || !IsIoEnabled) {
                return 0f;
            }
            int index = (int)direction;
            if (HasActivePulse(index)) {
                return m_pulseVoltages[index];
            }
            return m_stableOutputVoltages[index];
        }

        public bool SetInputReading(ElectricConnectorDirection direction, float voltage) {
            if (!IsValidDirection(direction)) {
                return false;
            }
            int index = (int)direction;
            voltage = ClampVoltage(voltage);
            if (Math.Abs(m_inputVoltages[index] - voltage) <= VoltageEpsilon) {
                return false;
            }
            m_inputVoltages[index] = voltage;
            return true;
        }

        public bool ClearInputReadings() {
            bool changed = false;
            for (int index = 0; index < DirectionCount; index++) {
                if (m_inputVoltages[index] != 0f) {
                    m_inputVoltages[index] = 0f;
                    changed = true;
                }
            }
            return changed;
        }

        public void OnPowerLost() {
            ClearInputReadings();
            ClearOutputs();
            NotifyCircuitChanged();
        }

        public bool AdvancePulses(int circuitStep) {
            if (!IsIoEnabled) {
                return false;
            }
            bool changed = false;
            for (int index = 0; index < DirectionCount; index++) {
                int releaseStep = m_pulseReleaseCircuitSteps[index];
                if (releaseStep <= 0 || circuitStep < releaseStep) {
                    continue;
                }
                float pulseVoltage = m_pulseVoltages[index];
                m_pulseReleaseCircuitSteps[index] = 0;
                m_pulseVoltages[index] = 0f;
                if (Math.Abs(pulseVoltage - m_stableOutputVoltages[index]) > VoltageEpsilon) {
                    changed = true;
                }
            }
            return changed;
        }

        public bool TryReadInput(ElectricConnectorDirection direction, out float voltage) {
            voltage = 0f;
            if (!IsValidDirection(direction)) {
                return false;
            }
            if (IsIoEnabled) {
                voltage = m_inputVoltages[(int)direction];
            }
            return true;
        }

        public bool TryReadOutput(ElectricConnectorDirection direction, out float voltage) {
            voltage = 0f;
            if (!IsValidDirection(direction)) {
                return false;
            }
            if (IsIoEnabled) {
                voltage = GetOutputVoltage(direction);
            }
            return true;
        }

        public bool TryWriteDirection(ElectricConnectorDirection direction, float voltage, out string? error) {
            error = null;
            if (!IsValidDirection(direction)) {
                error = "direction must be 0-4 (ElectricConnectorDirection)";
                return false;
            }
            if (!IsIoEnabled) {
                error = "terminal is unpowered";
                return false;
            }
            int index = (int)direction;
            voltage = ClampVoltage(voltage);
            float previousVoltage = GetOutputVoltage(direction);
            CancelPulse(index);
            m_stableOutputVoltages[index] = voltage;
            if (Math.Abs(previousVoltage - GetOutputVoltage(direction)) > VoltageEpsilon) {
                NotifyCircuitChanged();
            }
            return true;
        }

        public bool TryPulseDirection(ElectricConnectorDirection direction, float voltage, int ticks, out string? error) {
            error = null;
            if (!IsValidDirection(direction)) {
                error = "direction must be 0-4 (ElectricConnectorDirection)";
                return false;
            }
            if (ticks < 1) {
                error = "pulse ticks must be >= 1";
                return false;
            }
            if (!IsIoEnabled) {
                error = "terminal is unpowered";
                return false;
            }
            if (!TryBindElectricElement()) {
                error = "electric element is not ready";
                return false;
            }
            long releaseStep = (long)m_electricElement!.CircuitStep + ticks + 1;
            if (releaseStep > int.MaxValue) {
                error = "pulse duration is too long";
                return false;
            }
            int index = (int)direction;
            voltage = ClampVoltage(voltage);
            float previousVoltage = GetOutputVoltage(direction);
            m_pulseVoltages[index] = voltage;
            m_pulseReleaseCircuitSteps[index] = (int)releaseStep;
            QueuePulseRelease(index);
            if (Math.Abs(previousVoltage - voltage) > VoltageEpsilon) {
                NotifyCircuitChanged();
            }
            return true;
        }

        [TerminalMethod("listDirections", TerminalOperation.Query, "列出所有接线侧的编号。")]
        int[] ListDirections() => Enumerable.Range(0, DirectionCount).ToArray();

        [TerminalMethod("connector", TerminalOperation.Query, "按屏幕朝向查找该侧的逻辑端口编号。没有端口时报告错误。")]
        int Connector(TerminalDeviceSide side) {
            if (!TryBindElectricElement()) {
                throw new TerminalApiException(TerminalApiError.DeviceRejected, "electric element is not ready");
            }
            return (int)(m_electricElement!.ConnectorAt(side)
                ?? throw new TerminalApiException(TerminalApiError.InvalidArgument, "no connector on this side"));
        }

        [TerminalMethod("readInput", TerminalOperation.Query, "读取邻侧输入电平，范围为 0 到 1。")]
        float ReadInput(ElectricConnectorDirection direction) {
            TryReadInput(direction, out float voltage);
            return voltage;
        }

        [TerminalMethod("isHigh", TerminalOperation.Query, "判断输入是否为高电平。")]
        bool IsHigh(ElectricConnectorDirection direction) => ElectricElement.IsSignalHigh(ReadInput(direction));

        [TerminalMethod("readLevel", TerminalOperation.Query, "将输入电平换算为 0 到 15 的整数。")]
        int ReadLevel(ElectricConnectorDirection direction) => (int)MathF.Round(ReadInput(direction) * 15f);

        [TerminalMethod("write", TerminalOperation.Action, "设置稳定输出电平，限制在 0 到 1，并取消该侧脉冲。")]
        void Write(ElectricConnectorDirection direction, float value) {
            if (!TryWriteDirection(direction, value, out string? error)) {
                throw new TerminalApiException(TerminalApiError.DeviceRejected, error!);
            }
        }

        [TerminalMethod("pulse", TerminalOperation.Action, "发送脉冲，持续至少一个电路仿真步，结束后恢复稳定电平。")]
        void Pulse(ElectricConnectorDirection direction, int ticks, float value = 1f) {
            if (!TryPulseDirection(direction, value, ticks, out string? error)) {
                throw new TerminalApiException(TerminalApiError.DeviceRejected, error!);
            }
        }

        [TerminalMethod("isEnabled", TerminalOperation.Query, "检查终端是否已供电并启用电路。")]
        bool IsEnabled() => IsIoEnabled;

        bool ClearOutputs() {
            bool changed = ClearPulses();
            for (int index = 0; index < DirectionCount; index++) {
                if (m_stableOutputVoltages[index] != 0f) {
                    m_stableOutputVoltages[index] = 0f;
                    changed = true;
                }
            }
            return changed;
        }

        bool ClearPulses() {
            bool changed = false;
            for (int index = 0; index < DirectionCount; index++) {
                if (m_pulseReleaseCircuitSteps[index] == 0) {
                    continue;
                }
                if (Math.Abs(m_pulseVoltages[index] - m_stableOutputVoltages[index]) > VoltageEpsilon) {
                    changed = true;
                }
                m_pulseReleaseCircuitSteps[index] = 0;
                m_pulseVoltages[index] = 0f;
            }
            return changed;
        }

        void CancelPulse(int index) {
            m_pulseReleaseCircuitSteps[index] = 0;
            m_pulseVoltages[index] = 0f;
        }

        void LoadOutputVoltages(string serialized) {
            Array.Clear(m_stableOutputVoltages);
            if (string.IsNullOrWhiteSpace(serialized)) {
                return;
            }
            foreach (string segment in serialized.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
                string[] parts = segment.Split(':', StringSplitOptions.TrimEntries);
                if (parts.Length != 2
                    || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int directionIndex)
                    || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float voltage)
                    || !IsValidDirectionIndex(directionIndex)) {
                    continue;
                }
                m_stableOutputVoltages[directionIndex] = ClampVoltage(voltage);
            }
        }

        string SerializeOutputVoltages() {
            List<string> segments = new();
            for (int index = 0; index < DirectionCount; index++) {
                if (m_stableOutputVoltages[index] <= VoltageEpsilon) {
                    continue;
                }
                segments.Add(string.Create(CultureInfo.InvariantCulture, $"{index}:{m_stableOutputVoltages[index]:0.###}"));
            }
            return string.Join(';', segments);
        }

        static float ClampVoltage(float voltage) => Math.Clamp(voltage, 0f, 1f);

        static bool IsValidDirection(ElectricConnectorDirection direction) => IsValidDirectionIndex((int)direction);

        static bool IsValidDirectionIndex(int directionIndex) => directionIndex is >= 0 and < DirectionCount;

        bool HasActivePulse(int index) => m_pulseReleaseCircuitSteps[index] > 0;

        bool TryBindElectricElement() {
            if (m_electricElement != null) {
                return true;
            }
            m_blockEntity ??= Entity.FindComponent<ComponentBlockEntity>(throwOnError: false);
            if (m_blockEntity == null) {
                return false;
            }
            m_subsystemElectricity ??= Project.FindSubsystem<SubsystemElectricity>(throwOnError: false);
            if (m_subsystemElectricity == null) {
                return false;
            }
            Point3 coordinates = m_blockEntity.Coordinates;
            for (int mountingFace = 0; mountingFace < 6; mountingFace++) {
                if (m_subsystemElectricity.GetElectricElement(coordinates.X, coordinates.Y, coordinates.Z, mountingFace)
                    is MoonTerminalElectricElement element) {
                    BindElectricElement(element);
                    return true;
                }
            }
            return false;
        }

        void QueuePulseRelease(int index) {
            if (!TryBindElectricElement()) {
                return;
            }
            int delay = Math.Max(1, m_pulseReleaseCircuitSteps[index] - m_electricElement.CircuitStep);
            m_electricElement.QueueSimulation(delay);
        }

        void NotifyCircuitChanged() {
            if (!TryBindElectricElement()) {
                return;
            }
            m_electricElement.QueueSimulation();
            m_electricElement.QueueConnectedNeighbors();
        }
    }
}
