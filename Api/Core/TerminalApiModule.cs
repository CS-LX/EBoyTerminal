using System.Reflection;

namespace EBoyTerminal.Api;

public enum TerminalOperation {
    Query,
    Action
}

/// <summary>只有显式标注的方法能从玩家程序调用。ID 不随 C# 方法重命名改变。</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TerminalMethodAttribute(string name, TerminalOperation operation, string description) : Attribute {
    public string Name { get; } = name;
    public TerminalOperation Operation { get; } = operation;
    public string Description { get; } = description;
}

public sealed class TerminalApiModule {
    public string Id { get; }
    public Type TargetType { get; }
    public IReadOnlyDictionary<string, TerminalApiMethod> Methods { get; }
    public TerminalDeviceCapability? Capability { get; private init; }
    Func<TerminalDeviceRef, object>? CreateTarget { get; init; }

    internal static TerminalApiModule ForCapability<T>(TerminalDeviceCapability capability,
        Func<TerminalDeviceRef, T> create, params TerminalApiChoices[] choices) where T : class =>
        new(capability.ToString().ToLowerInvariant(), typeof(T), choices) {
            Capability = capability, CreateTarget = create
        };

    /// <summary>按连接时的能力建立操作目标。每次执行操作时再核对现场。</summary>
    public object? Bind(TerminalDeviceRef device) =>
        Capability is { } capability && device.Info.Capabilities.Contains(capability) ? CreateTarget!(device) : null;

    internal TerminalApiModule(string id, Type targetType, params TerminalApiChoices[] choices) {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
        TargetType = targetType;
        var byType = choices.ToDictionary(set => set.Type);
        Dictionary<string, TerminalApiMethod> methods = new(StringComparer.Ordinal);
        foreach (MethodInfo method in targetType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
            if (method.GetCustomAttribute<TerminalMethodAttribute>() is not { } definition) {
                continue;
            }
            var entry = new TerminalApiMethod(id, definition, method, byType);
            if (!methods.TryAdd(entry.Name, entry)) {
                throw new InvalidOperationException($"Duplicate terminal method: {entry.Id}");
            }
        }
        if (methods.Count == 0) {
            throw new InvalidOperationException($"Empty terminal module: {id}");
        }
        Methods = methods.AsReadOnly();
    }
}
