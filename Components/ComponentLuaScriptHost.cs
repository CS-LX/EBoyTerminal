using EBoyTerminal.Api;
using EBoyTerminal.Runtime;
using Game;
using GameEntitySystem;
using MoonSharp.Interpreter;

namespace EBoyTerminal {
    /// <summary>
    /// 从同一实体绑定共通 API 与 Lua 专有成员。
    /// </summary>
    public class ComponentLuaScriptHost : Component, IUpdateable {
        readonly LuaScriptHost m_host = new();
        TerminalEventStream? m_events;

        string m_sourceText = string.Empty;

        public UpdateOrder UpdateOrder => UpdateOrder.Default;

        public string SourceText => m_sourceText;

        public string? LastError => m_host.LastError;

        public LuaScriptHost Host => m_host;

        public LuaMachineState State => m_host.State;

        // 只保留已注册的名称。编辑时无需访问脚本全局表或执行玩家代码。
        internal IReadOnlyDictionary<string, string[]> TerminalMembers { get; private set; }
            = new Dictionary<string, string[]>();

        /// <summary>重新编译脚本并保持停止/待运行状态；不会在 Load 或保存时同步执行玩家代码。</summary>
        public void ReloadFromSource(string source) {
            m_sourceText = source ?? string.Empty;
            RefreshTerminalApi();
            m_host.TryLoad(m_sourceText, GetChunkName());
        }

        public bool Start() => m_host.Start();

        public void Pause() => m_host.Pause();

        public void Stop() {
            m_host.Stop();
            m_events?.Reset();
        }

        public void Update(float dt) {
            if (State != LuaMachineState.Running) return;
            try {
                m_events?.Advance(dt);
            }
            catch (Exception error) {
                m_events?.Reset();
                m_host.ReportRuntimeError(LuaRuntimeHelpers.FormatException(error));
                return;
            }
            m_host.Tick(dt);
            if (State is not (LuaMachineState.Running or LuaMachineState.Paused)) m_events?.Reset();
        }

        void RefreshTerminalApi() {
            LuaScriptApiBuildContext context = new() {
                ScriptHost = this,
                Project = Project
            };
            m_host.ResolveSystemModule = (moduleName, script) => LuaSystemApiRegistry.TryBuildModule(moduleName, context, script);
            List<Component>? components = Entity.Components;
            m_events = null;
            if (components != null) {
                foreach (Component component in components) {
                    LuaTerminalApiAdapter.Bind(context, component);
                    if (component is ComponentMoonTerminalDevices devices) {
                        LuaTerminalApiAdapter.Bind(context, new TerminalNetwork(devices));
                        m_events = new TerminalEventStream(devices);
                        LuaTerminalApiAdapter.Bind(context, m_events);
                    }
                    if (component is ILuaScriptApiProvider provider) {
                        provider.ContributeLuaApi(context);
                    }
                }
            }
            var members = context.SubTables.ToDictionary(pair => $"terminal.{pair.Key}", pair => pair.Value.Keys.ToArray());
            members.Add("terminal", context.Root.Keys.Concat(context.SubTables.Keys).ToArray());
            TerminalMembers = members;
            m_host.RegisterApiTable("terminal", context.Root, context.SubTables);
        }

        string GetChunkName() {
            ComponentBlockEntity? blockEntity = Entity.FindComponent<ComponentBlockEntity>(throwOnError: false);
            return blockEntity != null ? $"terminal@{blockEntity.Coordinates}" : "lua";
        }
    }
}
