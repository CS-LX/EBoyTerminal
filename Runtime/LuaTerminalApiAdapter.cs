using EBoyTerminal.Api;
using MoonSharp.Interpreter;

namespace EBoyTerminal.Runtime;

/// <summary>只转换语言值。参数校验、可选值和设备访问由公共 API 处理。</summary>
internal static class LuaTerminalApiAdapter {
    static readonly Dictionary<string, Func<Script, TerminalDeviceInfo, DynValue>> m_deviceFields = new() {
        ["side"] = (_, info) => DynValue.NewString(info.Side.ToString().ToLowerInvariant()),
        ["type"] = (_, info) => DynValue.NewString(info.Type),
        ["capabilities"] = (script, info) => ToTable(script, info.Capabilities,
            capability => DynValue.NewString(capability.ToString().ToLowerInvariant()))
    };

    internal static IEnumerable<string> DeviceFieldNames => m_deviceFields.Keys;
    internal const string AddressField = "address";

    static readonly Dictionary<string, Func<TerminalEvent, string?>> m_eventFields = new() {
        ["kind"] = message => message.Kind.ToString().ToLowerInvariant(),
        ["side"] = message => message.Side?.ToString().ToLowerInvariant(),
        ["type"] = message => message.Type
    };

    internal static IEnumerable<string> EventFieldNames => m_eventFields.Keys;

    public static void Bind(LuaScriptApiBuildContext context, object target) {
        foreach (TerminalApiModule module in TerminalApiCatalog.Modules.Values) {
            if (module.Capability != null || !module.TargetType.IsInstanceOfType(target)) {
                continue;
            }
            context.AddSubTable(module.Id, Members(context, module, target));
        }
    }

    static Dictionary<string, DynValue> Members(LuaScriptApiBuildContext context, TerminalApiModule module, object target) =>
        module.Methods.ToDictionary(pair => pair.Key, pair => context.Callback((execution, args) =>
            Invoke(context, execution.OwnerScript, target, pair.Value, args)), StringComparer.Ordinal);

    static DynValue Invoke(LuaScriptApiBuildContext context, Script script, object target, TerminalApiMethod method, CallbackArguments args) {
        // 旧 Lua 函数忽略多出的实参。省略可选参数时保持实际长度，交给签名填入默认值。
        int count = Math.Min(args.Count, method.Parameters.Count);
        object?[] values = count == 0 ? [] : new object?[count];
        for (int i = 0; i < count; i++) {
            DynValue value = args[i];
            values[i] = value.Type switch {
                DataType.Number => value.Number,
                DataType.String => value.String,
                DataType.Boolean => value.Boolean,
                _ => null
            };
        }
        try {
            return method.Invoke(target, values) switch {
                null => DynValue.Nil,
                bool result => DynValue.NewBoolean(result),
                int result => DynValue.NewNumber(result),
                float result => DynValue.NewNumber(result),
                double result => DynValue.NewNumber(result),
                string result => DynValue.NewString(result),
                int[] result => ToTable(script, result, value => DynValue.NewNumber(value)),
                TerminalDeviceRef device => ToConnection(context, script, device),
                TerminalEvent message => ToEvent(script, message),
                TerminalDeviceInfo device => ToDevice(script, device),
                TerminalDeviceInfo[] devices => ToTable(script, devices, device => ToDevice(script, device)),
                _ => throw new InvalidOperationException($"Unsupported result from {method.Id}")
            };
        }
        catch (TerminalApiException error) {
            throw new ScriptRuntimeException(error.Message);
        }
    }

    static DynValue ToConnection(LuaScriptApiBuildContext context, Script script, TerminalDeviceRef device) {
        var result = ToDevice(script, device.Info);
        foreach (var module in TerminalApiCatalog.Modules.Values) {
            if (module.Bind(device) is not { } target) continue;
            Table capability = new(script);
            foreach (var (name, callback) in Members(context, module, target)) capability.Set(name, callback);
            result.Table.Set(module.Id, DynValue.NewTable(capability));
        }
        return result;
    }

    static DynValue ToEvent(Script script, TerminalEvent message) {
        Table table = new(script);
        foreach (var (name, read) in m_eventFields) {
            if (read(message) is { } value) table.Set(name, DynValue.NewString(value));
        }
        return DynValue.NewTable(table);
    }

    static DynValue ToDevice(Script script, TerminalDeviceInfo device) {
        Table table = new(script);
        foreach (var (name, read) in m_deviceFields) table.Set(name, read(script, device));
        if (device.Address != null) table.Set(AddressField, DynValue.NewString(device.Address));
        return DynValue.NewTable(table);
    }

    static DynValue ToTable<T>(Script script, IReadOnlyList<T> values, Func<T, DynValue> convert) {
        Table table = new(script);
        for (int i = 0; i < values.Count; i++) {
            table.Set(i + 1, convert(values[i]));
        }
        return DynValue.NewTable(table);
    }
}
