using System.Globalization;
using System.Text.RegularExpressions;
using EBoyTerminal.Api;
using EBoyTerminal.Runtime;
using Game;

namespace EBoyTerminal.Editor;

internal enum LuaSymbolKind { Module, Function, Value, Literal }

internal sealed record LuaSymbol(string Name, LuaSymbolKind Kind, string[]? Arguments = null,
    TerminalApiMethod? Method = null) {
    public string Signature(int active = -1, bool compact = false) {
        if (Kind != LuaSymbolKind.Function) {
            return Name;
        }
        var names = compact && Method != null ? Method.Parameters.Select(p => ParameterText(p, true)) : Arguments;
        string parameters = names == null ? "..." : string.Join(", ",
            names.Select((value, i) => i == active ? $"[{value}]" : value));
        string result = compact || Method == null || Method.ReturnType == typeof(void)
            ? "" : $" -> {TypeName(Method.ReturnType)}";
        return $"{Name}({parameters}){result}";
    }

    static string TypeName(Type type) => type == typeof(TerminalDeviceInfo) ? "device?"
        : type == typeof(TerminalDeviceRef) ? "deviceRef"
        : type == typeof(TerminalEvent) ? "event?"
        : type == typeof(TerminalDeviceInfo[]) ? "device[]"
        : type == typeof(int[]) ? "int[]" : type == typeof(int) ? "int"
        : type == typeof(bool) ? "boolean" : type == typeof(string) ? "string" : "number";

    static string ParameterText(TerminalApiParameter p, bool compact) {
        string type = !compact && p.Choices == null ? $": {TypeName(p.Type)}" : "";
        string optional = p.DefaultValue is Enum choice ? $" = \"{choice.ToString().ToLowerInvariant()}\""
            : p.IsOptional ? $" = {Convert.ToString(p.DefaultValue, CultureInfo.InvariantCulture)}" : "";
        return $"{p.Name}{type}{optional}";
    }

    public static LuaSymbol FromMethod(TerminalApiMethod method) => new(method.Name, LuaSymbolKind.Function,
        method.Parameters.Select(p => ParameterText(p, false)).ToArray(), method);
}

/// <summary>从注册快照和库源码建立只读候选。不会加载脚本、调用 require 或访问玩家全局表。</summary>
internal sealed class LuaCompletionCatalog {
    internal const string DeviceResult = "@device";
    internal const string Connection = "@connection";
    const string NetworkConnection = "@network";
    internal const string EventResult = "@event";
    readonly Dictionary<string, Dictionary<string, LuaSymbol>> m_tables = new(StringComparer.Ordinal);
    readonly Dictionary<string, LuaSymbol> m_libraries = new(StringComparer.Ordinal);
    readonly List<LuaSymbol> m_addresses = [];

    public IEnumerable<LuaSymbol> Libraries => m_libraries.Values;
    internal IEnumerable<LuaSymbol> Addresses => m_addresses;

    public LuaCompletionCatalog(IReadOnlyDictionary<string, string[]>? registered = null,
        IEnumerable<TerminalDeviceInfo>? nearby = null) {
        Add("", new("terminal", LuaSymbolKind.Module));
        Add("", new("require", LuaSymbolKind.Function, ["module"]));
        Add("", new("print", LuaSymbolKind.Function, ["..."]));
        Add("", new("spawn", LuaSymbolKind.Function, ["fn"]));
        foreach (string field in LuaTerminalApiAdapter.EventFieldNames) Add(EventResult, new(field, LuaSymbolKind.Value));
        foreach (string field in LuaTerminalApiAdapter.DeviceFieldNames) {
            Add(DeviceResult, new(field, LuaSymbolKind.Value));
            Add(Connection, new(field, LuaSymbolKind.Value));
        }
        if (registered != null) {
            foreach (var (path, members) in registered) {
                foreach (string name in members) {
                    Add(path, new(name, registered.ContainsKey($"{path}.{name}") ? LuaSymbolKind.Module : LuaSymbolKind.Function));
                }
            }
        }
        foreach (var module in TerminalApiCatalog.Modules.Values) {
            string owner = module.Capability == null ? "terminal" : Connection;
            string path = $"{owner}.{module.Id}";
            if (registered is { Count: > 0 } && !registered.ContainsKey(module.Capability == null ? path : "terminal.device")) {
                continue;
            }
            Add(owner, new(module.Id, LuaSymbolKind.Module));
            foreach (var method in module.Methods.Values) {
                Add(path, LuaSymbol.FromMethod(method));
            }
        }
        AddConnection(NetworkConnection, null, remote: true);
        if (nearby == null) return;
        foreach (var device in nearby) {
            if (device.Address is { } address) {
                m_addresses.Add(new(address, LuaSymbolKind.Literal));
                AddConnection($"{NetworkConnection}:{address}", device, remote: true);
            }
            else AddConnection($"{Connection}:{device.Side}", device, remote: false);
        }

        void AddConnection(string path, TerminalDeviceInfo? device, bool remote) {
            if (remote) Add(path, new(LuaTerminalApiAdapter.AddressField, LuaSymbolKind.Value));
            foreach (var symbol in Members(Connection)) {
                if (symbol.Kind == LuaSymbolKind.Module) {
                    var capability = TerminalApiCatalog.Modules[symbol.Name].Capability;
                    if (capability == null || device != null && !device.Capabilities.Contains(capability.Value)) continue;
                    m_tables[$"{path}.{symbol.Name}"] = m_tables[$"{Connection}.{symbol.Name}"];
                }
                Add(path, symbol);
            }
        }
    }

    internal string ConnectionPath(TerminalApiParameter parameter, string argument) {
        object? value = argument.Length >= 2 && argument[0] is '\'' or '"' && argument[^1] == argument[0]
            ? argument[1..^1] : int.TryParse(argument, out int number) ? number : null;
        if (parameter.Type == typeof(string)) {
            string path = $"{NetworkConnection}:{value}";
            return m_tables.ContainsKey(path) ? path : NetworkConnection;
        }
        if (parameter.Choices?.Resolve(value) is TerminalDeviceSide side) {
            string path = $"{Connection}:{side}";
            if (m_tables.ContainsKey(path)) return path;
        }
        return Connection;
    }

    public static LuaCompletionCatalog ForTerminal(ComponentLuaScriptHost host) {
        // 打开编辑器时取一次只读快照。输入过程中不访问世界，未知方向保留通用候选。
        List<TerminalDeviceInfo> nearby = [];
        try {
            if (host.Entity?.FindComponent<ComponentMoonTerminalDevices>(throwOnError: false) is { } devices) {
                nearby.AddRange(devices.List());
                nearby.AddRange(new TerminalNetwork(devices).List());
            }
        }
        catch (TerminalApiException) { /* 未通电、区块不可读或网络过大时保留已取得的候选 */ }
        LuaCompletionCatalog catalog = new(host.TerminalMembers, nearby);
        string root = LuaScriptHost.ModuleRoot + "/";
        foreach (var asset in ContentManager.List(root + "lib")) {
            if (asset.ContentSuffix == ".lua" && LuaScriptHost.TryReadModuleAsset(asset.ContentPath, out string source)) {
                catalog.AddLibrary(asset.ContentPath[root.Length..].Replace('/', '.'), source);
            }
        }
        return catalog;
    }

    void Add(string path, LuaSymbol symbol) {
        if (!m_tables.TryGetValue(path, out var members)) {
            m_tables.Add(path, members = new(StringComparer.Ordinal));
        }
        members[symbol.Name] = symbol;
    }

    // 内置库的导出约定是 function M.name(...) 和 M.name = ...。只读声明，不求值。
    static readonly Regex LibraryExport = new(
        @"^[ \t]*(?:function[ \t]+M\.(\w+)\s*\(([^)]*)\)|M\.(\w+)[ \t]*=[ \t]*([^\r\n]*))",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    internal void AddLibrary(string path, string source) {
        m_libraries[path] = new(path, LuaSymbolKind.Literal);
        foreach (Match export in LibraryExport.Matches(source)) {
            if (export.Groups[1].Success) {
                Add(path, new(export.Groups[1].Value, LuaSymbolKind.Function,
                    export.Groups[2].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
            }
            else {
                string name = export.Groups[3].Value;
                string rhs = export.Groups[4].Value.Trim();
                var original = rhs.StartsWith("M.", StringComparison.Ordinal) ? Find(path, rhs[2..]) : null;
                Add(path, original == null ? new(name, LuaSymbolKind.Value) : original with { Name = name });
            }
        }
    }

    public LuaSymbol? Find(string path, string name) => m_tables.GetValueOrDefault(path)?.GetValueOrDefault(name);

    public IEnumerable<LuaSymbol> Members(string path) =>
        m_tables.TryGetValue(path, out var members) ? members.Values : [];
}
