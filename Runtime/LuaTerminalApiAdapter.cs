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

    public static void Bind(LuaScriptApiBuildContext context, object target) {
        foreach (TerminalApiModule module in TerminalApiCatalog.Modules.Values) {
            if (!module.TargetType.IsInstanceOfType(target)) {
                continue;
            }
            Dictionary<string, DynValue> members = new(StringComparer.Ordinal);
            foreach (TerminalApiMethod method in module.Methods.Values) {
                members.Add(method.Name, context.Callback((execution, args) =>
                    Invoke(execution.OwnerScript, target, method, args)));
            }
            context.AddSubTable(module.Id, members);
        }
    }

    static DynValue Invoke(Script script, object target, TerminalApiMethod method, CallbackArguments args) {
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
                TerminalDeviceInfo device => ToDevice(script, device),
                TerminalDeviceInfo[] devices => ToTable(script, devices, device => ToDevice(script, device)),
                _ => throw new InvalidOperationException($"Unsupported result from {method.Id}")
            };
        }
        catch (TerminalApiException error) {
            throw new ScriptRuntimeException(error.Message);
        }
    }

    static DynValue ToDevice(Script script, TerminalDeviceInfo device) {
        Table table = new(script);
        foreach (var (name, read) in m_deviceFields) table.Set(name, read(script, device));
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
