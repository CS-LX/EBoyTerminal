using Engine;
using Engine.Input;
using Game;

namespace EBoyTerminal.Editor;

/// <summary>只在月之终端的代码区内叠放候选和调用提示。</summary>
internal sealed class LuaCompletionPopup {
    sealed class Choice : CanvasWidget {
        readonly RectangleWidget m_background = new() { OutlineColor = Color.Transparent };
        readonly LabelWidget m_kind = new() { Margin = new(10, 0) };
        readonly LabelWidget m_name = new();
        readonly LabelWidget m_key = new() {
            Margin = new(LuaCompletionColumns.Padding, 0), Color = new(178, 215, 235), HorizontalAlignment = WidgetAlignment.Far
        };
        public readonly ClickableWidget Button = new();

        public Choice(CodeBoxWidget editor) {
            Size = new(float.PositiveInfinity, LuaCompletionLayout.RowHeight);
            Children.Add(m_background);
            foreach (var label in new[] { m_kind, m_name, m_key }) {
                ConfigureFont(label, editor);
                label.VerticalAlignment = WidgetAlignment.Center;
                Children.Add(label);
            }
            Children.Add(Button);
        }

        public void Set(LuaSymbol item, bool selected, string hint, LuaCompletionColumns columns) {
            m_kind.IsVisible = columns.ShowKind;
            (m_kind.Text, m_kind.Color) = item.Kind switch {
                LuaSymbolKind.Function => ("()", new Color(241, 208, 130)),
                LuaSymbolKind.Module => ("{}", new Color(123, 198, 255)),
                LuaSymbolKind.Literal => ("\"\"", new Color(231, 172, 144)),
                _ => ("=", new Color(142, 219, 180))
            };
            m_name.Text = item.Name;
            m_name.MarginLeft = columns.NameLeft;
            m_name.MarginRight = columns.NameRight;
            // 宿主开启 Ellipsis 后会先扣除三个点的宽度，能完整显示时不要预留这段空间。
            m_name.Ellipsis = m_name.Font.MeasureText(item.Name, new Vector2(m_name.FontScale), m_name.FontSpacing).X > columns.NameWidth;
            m_name.Color = selected ? Color.White : new Color(210, 223, 234);
            m_key.IsVisible = selected && columns.ShowHint;
            if (selected) m_key.Text = hint;
            m_background.FillColor = selected ? new Color(34, 86, 126) : Color.Transparent;
        }
    }

    readonly CanvasWidget m_panel;
    readonly CodeBoxWidget m_editor;
    readonly LuaCompletionProvider m_provider;
    readonly ScrollPanelWidget m_scroll;
    readonly StackPanelWidget m_choices;
    readonly CanvasWidget m_divider;
    readonly LabelWidget m_signature;
    readonly LabelWidget m_help;
    readonly List<Choice> m_cells = [];
    LuaCompletion? m_result;
    string? m_text;
    int m_caret;
    int m_selected;
    int m_rows;
    bool m_consumed;
    bool m_dismissed;
    Vector2 m_viewSize;
    Vector2 m_viewScroll;

    public LuaCompletionPopup(CanvasWidget panel, CodeBoxWidget editor, LuaCompletionCatalog catalog) {
        m_panel = panel;
        m_editor = editor;
        m_provider = new(catalog);
        m_scroll = panel.Children.Find<ScrollPanelWidget>("CompletionScroll");
        m_choices = panel.Children.Find<StackPanelWidget>("CompletionChoices");
        m_divider = panel.Children.Find<CanvasWidget>("CompletionDivider");
        m_signature = panel.Children.Find<LabelWidget>("CompletionSignature");
        m_help = panel.Children.Find<LabelWidget>("CompletionHelp");
        ConfigureFont(m_signature, editor);
        ConfigureFont(m_help, editor);
        panel.Update1 = HandleInput;
    }

    static void ConfigureFont(LabelWidget label, CodeBoxWidget editor) {
        label.VectorFont = null;
        label.Font = editor.Font;
        label.TextureLinearFilter = false;
        label.IsHitTestVisible = false;
    }

    bool CanComplete => m_editor.HasFocus && m_editor.SelectionLength == 0 && string.IsNullOrEmpty(m_editor.CompositionText);
    bool MatchesEditor => m_text == m_editor.Text && m_caret == m_editor.Caret;
    static bool Shortcut => Keyboard.IsKeyDown(Key.Control) && Keyboard.IsKeyDownOnce(Key.Space);

    // 宿主逆序更新子控件，浮层在编辑框之前收到事件。只在本帧拦截已由列表处理的按键或点击。
    void HandleInput() {
        if (!m_editor.IsUpdateEnabled || !CanComplete || !MatchesEditor || m_result == null) return;
        WidgetInput input = m_panel.Input;
        int count = m_result.Items.Length;
        if (input.Cancel || Keyboard.IsKeyDownOnce(Key.Escape)) {
            m_panel.IsVisible = false;
            m_result = null;
            m_dismissed = true;
        }
        else if (input.Click is { } click && m_panel.HitTest(click.Start)) {
            for (int i = 0; i < count; i++) {
                if (m_cells[i].Button.IsClicked) {
                    Accept(i);
                    break;
                }
            }
        }
        else if (count > 0) {
            int visible = LuaCompletionLayout.SelectionInView(m_selected, count, m_rows, m_scroll.ScrollPosition);
            if (visible != m_selected) {
                m_selected = visible;
                Render(reveal: false);
            }
            if (Keyboard.IsKeyDownOnce(Key.Tab) || Keyboard.IsKeyDownOnce(Key.Enter) || Shortcut) {
                Accept(m_selected);
            }
            else {
                int move = Keyboard.IsKeyDownRepeat(Key.DownArrow) ? 1
                    : Keyboard.IsKeyDownRepeat(Key.UpArrow) ? -1
                    : Keyboard.IsKeyDownRepeat(Key.PageDown) ? m_rows
                    : Keyboard.IsKeyDownRepeat(Key.PageUp) ? -m_rows : 0;
                if (move == 0) return;
                m_selected = Math.Clamp(m_selected + move, 0, count - 1);
                Render();
            }
        }
        else return;
        m_editor.IsUpdateEnabled = false;
        m_consumed = true;
    }

    // 对话框在两个子控件之后更新，普通输入、选区、输入法和滚动都以编辑框最终状态为准。
    public bool Update() {
        if (m_consumed) {
            m_editor.IsUpdateEnabled = true;
            m_consumed = false;
            if (m_dismissed) {
                m_dismissed = false;
                return true;
            }
        }
        if (!CanComplete) {
            m_panel.IsVisible = false;
            m_text = null;
            m_result = null;
        }
        else if (!MatchesEditor || (!m_panel.IsVisible && Shortcut)) {
            m_text = m_editor.Text;
            m_caret = m_editor.Caret;
            m_result = m_provider.Complete(m_text, m_caret);
            m_selected = 0;
            m_scroll.ScrollPosition = m_scroll.ScrollSpeed = 0;
            Render();
        }
        else if (m_result?.HasHint == true && (m_viewSize != m_editor.ActualSize
            || m_viewScroll != new Vector2(m_editor.Scroll, m_editor.ScrollY))) {
            Render();
        }
        return false;
    }

    void Accept(int index) {
        var edit = m_result!.Apply(m_text!, index, m_editor.MaximumLength);
        m_editor.Text = edit.Text;
        m_editor.Caret = edit.Caret;
        m_editor.SelectionLength = 0;
    }

    void Render(bool reveal = true) {
        m_viewSize = m_editor.ActualSize;
        m_viewScroll = new(m_editor.Scroll, m_editor.ScrollY);
        if (!m_result!.HasHint || m_viewSize.X <= 0) {
            m_panel.IsVisible = false;
            return;
        }
        LuaSymbol[] items = m_result.Items;
        LuaSymbol? selected = items.Length > 0 ? items[m_selected] : null;
        LuaSymbol? symbol = selected?.Kind == LuaSymbolKind.Function ? selected : m_result.Call;
        int argument = symbol == m_result.Call ? m_result.Argument : -1;
        m_signature.Text = symbol?.Signature(argument) ?? "";
        m_help.Text = "";
        if (symbol?.Method is { } method) {
            string translated = LanguageControl.Get(out bool found, "TerminalMethods", method.Id);
            m_help.Text = found ? translated : method.Description;
        }
        float TextWidth(string text) => m_signature.Font.MeasureText(text, new Vector2(m_signature.FontScale), m_signature.FontSpacing).X;
        float longestName = items.Length > 0 ? items.Max(item => TextWidth(item.Name)) : 0;
        float hintWidth = Math.Max(TextWidth("Tab"), TextWidth($"{items.Length}/{items.Length}"));
        float details = symbol?.Method != null ? 512 : Math.Min(512, TextWidth(m_signature.Text) + 28);
        var columns = LuaCompletionColumns.Fit(m_viewSize.X, longestName, hintWidth, details);
        float width = columns.Width;
        if (TextWidth(m_signature.Text) + 28 > width) m_signature.Text = symbol?.Signature(argument, true) ?? "";

        // 与代码框使用同一字号、制表宽度、行号栏及滚动量。输入前缀时左边缘对齐单词开头。
        int anchor = items.Length > 0 ? m_result.Start : m_caret;
        string prefix = m_text![..anchor].ReplaceLineEndings("\n");
        string line = prefix[(prefix.LastIndexOf('\n') + 1)..].Replace("\t", new string(' ', m_editor.IndentWidth));
        float lineHeight = m_editor.Font.GlyphHeight * m_editor.FontScale * m_editor.Font.Scale + m_editor.FontSpacing.Y;
        float x = m_editor.LineNumberGutterWidth + m_editor.Font.MeasureText(line, new Vector2(m_editor.FontScale),
            m_editor.FontSpacing).X - m_viewScroll.X;
        float y = prefix.Count(c => c == '\n') * lineHeight - m_viewScroll.Y;
        var layout = LuaCompletionLayout.Place(m_viewSize.X, m_viewSize.Y, x, y, lineHeight, width,
            items.Length, Measure(m_signature, width), Measure(m_help, width));
        m_panel.IsVisible = layout.Height > 0;
        if (!m_panel.IsVisible) return;
        m_panel.Size = new(layout.Width, layout.Height);
        CanvasWidget.SetPosition(m_panel, new(layout.X + m_editor.MarginLeft, layout.Y + m_editor.MarginTop));
        m_rows = layout.Rows;
        m_scroll.IsVisible = m_rows > 0;
        m_divider.IsVisible = m_rows > 0 && layout.ShowSignature;
        m_signature.IsVisible = layout.ShowSignature;
        m_help.IsVisible = layout.ShowHelp;

        while (m_cells.Count < items.Length) {
            Choice cell = new(m_editor);
            m_cells.Add(cell);
            m_choices.Children.Add(cell);
        }
        string hint = items.Length > m_rows ? $"{m_selected + 1}/{items.Length}" : "Tab";
        for (int i = 0; i < m_cells.Count; i++) {
            m_cells[i].IsVisible = i < items.Length;
            if (i < items.Length) m_cells[i].Set(items[i], i == m_selected, hint, columns);
        }
        if (reveal && m_rows > 0) {
            int first = Math.Clamp((int)(m_scroll.ScrollPosition / LuaCompletionLayout.RowHeight),
                Math.Max(0, m_selected - m_rows + 1), Math.Min(m_selected, items.Length - m_rows));
            m_scroll.ScrollPosition = first * LuaCompletionLayout.RowHeight;
            m_scroll.ScrollSpeed = 0;
        }
    }

    static float Measure(LabelWidget label, float width) {
        if (label.Text.Length == 0) return 0;
        label.Measure(new(Math.Max(1, width - LuaCompletionLayout.Border - label.MarginHorizontalSum), float.MaxValue));
        return label.DesiredSize.Y + label.MarginVerticalSum;
    }
}
