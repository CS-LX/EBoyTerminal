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
