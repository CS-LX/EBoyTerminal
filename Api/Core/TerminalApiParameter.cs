using System.Reflection;

namespace EBoyTerminal.Api;

/// <summary>名称和数值共用同一枚举映射，供补全、选择框与调用校验使用。</summary>
public sealed class TerminalApiChoices {
    public Type Type { get; }
    public IReadOnlyDictionary<string, int> Names { get; }
    readonly IReadOnlyDictionary<int, object> m_values;

    TerminalApiChoices(Type type, Dictionary<string, int> names, Dictionary<int, object> values) {
        Type = type;
        Names = names.AsReadOnly();
        m_values = values;
    }

    internal static TerminalApiChoices FromEnum<T>(params (string Name, T Value)[] aliases) where T : struct, Enum {
        Dictionary<string, int> names = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, object> values = new();
        foreach (T value in Enum.GetValues<T>()) {
            int number = Convert.ToInt32(value);
            names.Add(value.ToString().ToLowerInvariant(), number);
            values.Add(number, value);
        }
        foreach (var (name, value) in aliases) {
            if (!Enum.IsDefined(value)) {
                throw new ArgumentOutOfRangeException(nameof(aliases), name);
            }
            names.Add(name, Convert.ToInt32(value));
        }
        return new TerminalApiChoices(typeof(T), names, values);
    }

    internal object? Resolve(object? value) {
        if (value is string name) {
            return Names.TryGetValue(name.Trim(), out int index) ? m_values[index] : null;
        }
        if (Type.IsInstanceOfType(value)) {
            return m_values.GetValueOrDefault(Convert.ToInt32(value));
        }
        return TerminalApiParameter.TryInteger(value, out int number) ? m_values.GetValueOrDefault(number) : null;
    }
}

public sealed class TerminalApiParameter {
    public string Name { get; }
    public Type Type { get; }
    public bool IsOptional { get; }
    public object? DefaultValue { get; }
    public TerminalApiChoices? Choices { get; }

    internal TerminalApiParameter(ParameterInfo parameter, TerminalApiChoices? choices) {
        Name = parameter.Name!;
        Type = parameter.ParameterType;
        IsOptional = parameter.HasDefaultValue;
        DefaultValue = IsOptional ? parameter.DefaultValue : null;
        Choices = choices;
        if (Choices == null && !IsScalar(Type)) {
            throw new InvalidOperationException($"Unsupported terminal parameter: {Name} ({Type})");
        }
    }

    internal static bool IsScalar(Type type) => type == typeof(bool) || type == typeof(string)
        || type == typeof(int) || type == typeof(float) || type == typeof(double);

    static double Number(object? value) => value switch {
        int i => i,
        float f => f,
        double d => d,
        _ => double.NaN
    };

    internal static bool TryInteger(object? value, out int result) {
        double number = Number(value);
        result = 0;
        if (number is >= int.MinValue and <= int.MaxValue && number == Math.Truncate(number)) {
            result = (int)number;
            return true;
        }
        return false;
    }

    internal object ConvertValue(object? value) {
        if (Choices != null) {
            return Choices.Resolve(value) ?? throw new TerminalApiException(TerminalApiError.InvalidArgument,
                $"invalid {Name}, expected {string.Join("/", Choices.Names.Keys)} or a matching number");
        }
        if (Type == typeof(int) && TryInteger(value, out int integer)) {
            return integer;
        }
        double number = Number(value);
        if (Type == typeof(float) && number is >= float.MinValue and <= float.MaxValue) {
            return (float)number;
        }
        if (Type == typeof(double) && double.IsFinite(number)) {
            return number;
        }
        if (value is bool or string && Type.IsInstanceOfType(value)) {
            return value;
        }
        throw new TerminalApiException(TerminalApiError.InvalidArgument, $"invalid {Name} argument");
    }
}
