using EBoyTerminal.Api;

namespace EBoyTerminal.Editor;

internal sealed record LuaCompletion(int Start, int End, int Caret, LuaSymbol[] Items, LuaSymbol? Call, int Argument) {
    public bool HasHint => Items.Length != 0 || Call != null;

    public (string Text, int Caret) Apply(string source, int selected, int maximumLength) {
        LuaSymbol item = Items[selected];
        string replacement = item.Name;
        int offset = 0;
        int next = End;
        while (next < source.Length && source[next] is ' ' or '\t') next++;
        if (item.Kind == LuaSymbolKind.Literal) {
            char quote = Start < source.Length && source[Start] is '\'' or '"' ? source[Start] : '"';
            replacement = $"{quote}{item.Name}{quote}";
        }
        else if (item.Kind == LuaSymbolKind.Function) {
            if (next < source.Length && source[next] == '(') {
                offset = next - End + 1;
            }
            else {
                replacement += "()";
                offset = item.Arguments is { Length: 0 } ? 0 : -1;
            }
        }
        else if (item.Kind == LuaSymbolKind.Module) {
            if (next < source.Length && source[next] == '.') offset = next - End + 1;
            else replacement += ".";
        }
        if (source.Length - (End - Start) + replacement.Length > maximumLength) {
            return (source, Caret);
        }
        return (source.Remove(Start, End - Start).Insert(Start, replacement), Start + replacement.Length + offset);
    }
}

/// <summary>只分析光标前的 Lua 词法上下文，允许未闭合的调用和字符串。</summary>
internal sealed class LuaCompletionProvider(LuaCompletionCatalog catalog) {
    readonly record struct Token(string Text, int Start);
    static readonly LuaCompletion Empty = new(0, 0, 0, [], null, -1);

    public LuaCompletion Complete(string source, int caret) {
        if (caret <= 0 || caret > source.Length) return Empty;
        List<Token> tokens = [];
        if (!Tokenize(source, caret, tokens, out int quoteStart)) return Empty;
        var aliases = ReadAliases(tokens);
        var (call, argument, first) = FindCall(tokens, aliases);
        int start = quoteStart >= 0 ? quoteStart : caret;
        int end = caret;
        int previous = tokens.Count - 1;
        if (quoteStart < 0) {
            if (previous >= 0 && IsName(tokens[previous].Text)
                && tokens[previous].Start + tokens[previous].Text.Length == caret) {
                start = tokens[previous--].Start;
            }
            if (end < source.Length && (start < end || char.IsAsciiLetter(source[end]) || source[end] == '_')) {
                while (end < source.Length && IsNameCharacter(source[end])) end++;
            }
        }
        string prefix = source[(quoteStart >= 0 ? start + 1 : start)..caret];
        IEnumerable<LuaSymbol> candidates = [];
        if (quoteStart < 0 && previous >= 0 && tokens[previous].Text == ".") {
            string? owner = PathEndingAt(tokens, previous - 1, aliases);
            if (owner != null) candidates = catalog.Members(owner);
        }
        else if (call != null && first == previous + 1) {
            bool isAddress = call.Method?.Id == "network.connect" && argument == 0;
            if (call.Name == "require" && argument == 0) {
                candidates = catalog.Libraries;
            }
            else if (isAddress) {
                candidates = catalog.Addresses;
            }
            else if (call.Method is { } method && argument < method.Parameters.Count
                && method.Parameters[argument].Choices is { } options) {
                candidates = options.Names.Keys.Select(name => new LuaSymbol(name, LuaSymbolKind.Literal));
            }
            if (quoteStart < 0 && start == caret && caret < source.Length && source[caret] is '\'' or '"') {
                quoteStart = caret;
                end++;
            }
            if (quoteStart >= 0) {
                while (end < source.Length && (IsNameCharacter(source[end]) || source[end] == '.'
                    || isAddress && source[end] is ',' or '-')) end++;
                if (end < source.Length && source[end] == source[start]) end++;
            }
        }
        else if (quoteStart < 0 && prefix.Length >= 2
            && (previous < 0 || tokens[previous].Text is not ("local" or "function" or ":"))) {
            candidates = catalog.Members("");
        }
        LuaSymbol[] items = candidates
            .Where(item => item.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        return new(start, end, caret, items, call, argument);
    }

    (LuaSymbol? Method, int Argument, int FirstToken) FindCall(List<Token> tokens, Dictionary<string, string> aliases) {
        int depth = 0, argument = 0, first = -1;
        for (int i = tokens.Count - 1; i >= 0; i--) {
            string text = tokens[i].Text;
            if (text is ")" or "]" or "}") depth++;
            else if (text is "(" or "[" or "{") {
                if (depth > 0) { depth--; continue; }
                if (text != "(") break;
                string? path = PathEndingAt(tokens, i - 1, aliases);
                if (path == null) break;
                int dot = path.LastIndexOf('.');
                var symbol = catalog.Find(dot < 0 ? "" : path[..dot], path[(dot + 1)..]);
                if (symbol?.Kind != LuaSymbolKind.Function) break;
                return (symbol, argument, first < 0 ? i + 1 : first);
            }
            else if (depth == 0 && text == ",") {
                argument++;
                if (first < 0) first = i + 1;
            }
        }
        return (null, -1, -1);
    }

    string? PathEndingAt(List<Token> tokens, int end, Dictionary<string, string> aliases, bool allowCall = true) {
        // 仅推断已登记的无参和单参数调用，不执行代码或访问现场设备。
        if (allowCall && end >= 2 && tokens[end].Text == ")") {
            int open = tokens[end - 1].Text == "(" ? end - 1 : end - 2;
            // net.connect(entry.address) 和 device.connect(entry.side) 都是一个动态参数。
            while (open >= 2 && tokens[open].Text == "." && IsName(tokens[open - 1].Text)
                && IsName(tokens[open + 1].Text)) open -= 2;
            if (open < 1 || tokens[open].Text != "(" || !IsName(tokens[open - 1].Text)) return null;
            string? call = PathEndingAt(tokens, open - 1, aliases, allowCall: false);
            if (call == null) return null;
            int dot = call.LastIndexOf('.');
            var symbol = catalog.Find(dot < 0 ? "" : call[..dot], call[(dot + 1)..]);
            if (symbol?.Method is not { } method || method.Parameters.Count != (end == open + 1 ? 0 : 1)) return null;
            Type result = method.ReturnType;
            if (result == typeof(TerminalEvent)) return LuaCompletionCatalog.EventResult;
            return result == typeof(TerminalDeviceInfo) ? LuaCompletionCatalog.DeviceResult
                : result == typeof(TerminalDeviceRef) ? catalog.ConnectionPath(method.Parameters[0], tokens[open + 1].Text) : null;
        }
        if (end < 0 || !IsName(tokens[end].Text)) return null;
        int begin = end;
        while (begin >= 2 && tokens[begin - 1].Text == "." && IsName(tokens[begin - 2].Text)) begin -= 2;
        if (allowCall && begin >= 2 && tokens[begin - 1].Text == "." && tokens[begin - 2].Text == ")") {
            string? owner = PathEndingAt(tokens, begin - 2, aliases);
            if (owner == null) return null;
            for (int i = begin; i <= end; i += 2) owner += "." + tokens[i].Text;
            return owner;
        }
        if (begin > 0 && tokens[begin - 1].Text is "." or ":") return null;
        string root = tokens[begin].Text;
        string path = aliases.GetValueOrDefault(root, root);
        if (path.Length == 0) return null;
        for (int i = begin + 2; i <= end; i += 2) path += "." + tokens[i].Text;
        return path;
    }

    // 无法证明类型时清掉旧绑定。
    Dictionary<string, string> ReadAliases(List<Token> tokens) {
        Dictionary<string, string> aliases = new(StringComparer.Ordinal);
        Stack<Dictionary<string, string>> scopes = new();
        for (int i = 0; i < tokens.Count; i++) {
            string name = tokens[i].Text;
            if (name is "end" or "until" or "else" or "elseif") {
                if (scopes.TryPop(out var outer)) aliases = outer;
            }
            if (name is "do" or "then" or "function" or "repeat" or "else") {
                scopes.Push(aliases);
                aliases = new(aliases, StringComparer.Ordinal);
                if (name == "function") {
                    int open = i + 1;
                    while (open < tokens.Count && (IsName(tokens[open].Text) || tokens[open].Text is "." or ":")) open++;
                    if (open < tokens.Count && tokens[open].Text == "(") {
                        for (int p = open + 1; p < tokens.Count && tokens[p].Text != ")"; p++) {
                            if (IsName(tokens[p].Text)) aliases[tokens[p].Text] = "";
                        }
                    }
                }
            }
            if (!IsName(name) || (i > 0 && tokens[i - 1].Text is "." or ":")) continue;
            if (i + 1 >= tokens.Count || tokens[i + 1].Text != "=") {
                if (i > 0 && tokens[i - 1].Text == "local") aliases[name] = "";
                continue;
            }
            int right = i + 2;
            if (right >= tokens.Count || tokens[right].Text == "=") continue;
            string? path = null;
            if (tokens[right].Text == "require" && right + 3 < tokens.Count && tokens[right + 1].Text == "("
                && tokens[right + 2].Text is { Length: >= 2 } literal && literal[0] is '"' or '\''
                && tokens[right + 3].Text == ")") {
                path = literal[1..^1];
            }
            else if (IsName(tokens[right].Text)) {
                int last = MemberEnd(tokens, right);
                if (last + 2 < tokens.Count && tokens[last + 1].Text == "(") {
                    int close = last + 2;
                    if (tokens[close].Text != ")") {
                        if (IsName(tokens[close].Text)) close = MemberEnd(tokens, close);
                        close++;
                    }
                    if (close < tokens.Count && tokens[close].Text == ")") {
                        last = MemberEnd(tokens, close);
                    }
                }
                if (last + 1 == tokens.Count || tokens[last + 1].Text is not ("(" or "[" or ":" or ".")) {
                    path = PathEndingAt(tokens, last, aliases);
                }
            }
            aliases[name] = path ?? "";
        }
        return aliases;
    }

    static int MemberEnd(List<Token> tokens, int index) {
        while (index + 2 < tokens.Count && tokens[index + 1].Text == "." && IsName(tokens[index + 2].Text)) index += 2;
        return index;
    }

    static bool IsName(string text) => text.Length > 0 && (char.IsAsciiLetter(text[0]) || text[0] == '_');
    static bool IsNameCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    static bool Tokenize(string text, int caret, List<Token> tokens, out int quoteStart) {
        quoteStart = -1;
        for (int i = 0; i < caret;) {
            int start = i;
            char c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            bool comment = c == '-' && i + 1 < caret && text[i + 1] == '-';
            if (comment) i += 2;
            if (i < caret && text[i] == '[') {
                int delimiter = i + 1;
                while (delimiter < caret && text[delimiter] == '=') delimiter++;
                if (delimiter < caret && text[delimiter] == '[') {
                    string close = "]" + text[(i + 1)..delimiter] + "]";
                    int end = text.IndexOf(close, delimiter + 1, caret - delimiter - 1, StringComparison.Ordinal);
                    if (end < 0) return false;
                    if (!comment) tokens.Add(new("[[...]]", start));
                    i = end + close.Length;
                    continue;
                }
            }
            if (comment) {
                while (i < caret && text[i] is not ('\n' or '\r')) i++;
                if (i == caret) return false;
                continue;
            }
            i++;
            if (c is '\'' or '"') {
                while (i < caret && text[i] != c) {
                    if (text[i] == '\\') i++;
                    i++;
                }
                if (i >= caret) { quoteStart = start; return true; }
                i++;
            }
            else if (IsNameCharacter(c)) {
                while (i < caret && IsNameCharacter(text[i])) i++;
            }
            tokens.Add(new(text[start..i], start));
        }
        return true;
    }
}
