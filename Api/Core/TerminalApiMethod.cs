using System.Reflection;

namespace EBoyTerminal.Api;

public enum TerminalApiError {
    InvalidArgument,
    InvalidTarget,
    DeviceRejected
}

public sealed class TerminalApiException(TerminalApiError code, string message) : Exception(message) {
    public TerminalApiError Code { get; } = code;
}

/// <summary>签名与调用入口只在建目录时解析一次，不缓存目标实体。</summary>
public sealed class TerminalApiMethod {
    readonly MethodInvoker m_invoker;
    readonly Type m_targetType;

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public TerminalOperation Operation { get; }
    public IReadOnlyList<TerminalApiParameter> Parameters { get; }
    public Type ReturnType { get; }

    internal TerminalApiMethod(string module, TerminalMethodAttribute definition, MethodInfo method,
        IReadOnlyDictionary<Type, TerminalApiChoices> choices) {
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Name);
        Name = definition.Name;
        Id = $"{module}.{Name}";
        Description = definition.Description;
        Operation = definition.Operation;
        ReturnType = method.ReturnType;
        if (method.ContainsGenericParameters || (ReturnType != typeof(void) && ReturnType != typeof(int[])
            && ReturnType != typeof(TerminalDeviceInfo) && ReturnType != typeof(TerminalDeviceInfo[])
            && ReturnType != typeof(TerminalDeviceRef) && ReturnType != typeof(TerminalEvent)
            && !TerminalApiParameter.IsScalar(ReturnType))) {
            throw new InvalidOperationException($"Unsupported terminal signature: {Id}");
        }
        Parameters = Array.AsReadOnly(method.GetParameters()
            .Select(p => new TerminalApiParameter(p, choices.GetValueOrDefault(p.ParameterType))).ToArray());
        m_targetType = method.DeclaringType!;
        m_invoker = MethodInvoker.Create(method);
    }

    public object? Invoke(object target, params ReadOnlySpan<object?> arguments) {
        if (!m_targetType.IsInstanceOfType(target)) {
            throw new TerminalApiException(TerminalApiError.InvalidTarget, $"{Id}: device unavailable");
        }
        if (arguments.Length > Parameters.Count) {
            throw new TerminalApiException(TerminalApiError.InvalidArgument, $"{Id}: too many arguments");
        }
        object?[] values = Parameters.Count == 0 ? [] : new object?[Parameters.Count];
        for (int i = 0; i < Parameters.Count; i++) {
            TerminalApiParameter parameter = Parameters[i];
            if (i < arguments.Length) {
                values[i] = parameter.ConvertValue(arguments[i]);
            }
            else if (parameter.IsOptional) {
                values[i] = parameter.DefaultValue;
            }
            else {
                throw new TerminalApiException(TerminalApiError.InvalidArgument, $"{Id}: {parameter.Name} argument required");
            }
        }
        return m_invoker.Invoke(target, values.AsSpan());
    }
}
