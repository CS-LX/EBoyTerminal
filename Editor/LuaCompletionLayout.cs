namespace EBoyTerminal.Editor;

/// <summary>坐标相对于代码框。只放完整的候选行，窄屏优先保留候选和当前参数。</summary>
internal readonly record struct LuaCompletionLayout(float X, float Y, float Width, float Height,
    int Rows, bool ShowSignature, bool ShowHelp) {
    public const int RowHeight = 40;
    const int MaxRows = 8;
    const int Gap = 4;
    public const int Border = 6;
    const int Divider = 7;

    // 鼠标滚轮及触摸惯性滚动可独立改变视口。让 Enter 始终确认可见的选中行。
    public static int SelectionInView(int selected, int count, int rows, float scrollPosition) {
        float offset = Math.Clamp(scrollPosition / RowHeight, 0, count - rows);
        int first = (int)MathF.Ceiling(offset);
        int last = (int)MathF.Floor(offset) + rows - 1;
        return first <= last ? Math.Clamp(selected, first, last) : (int)MathF.Round(offset);
    }

    public static LuaCompletionLayout Place(float width, float height, float x, float y, float lineHeight,
        float desiredWidth, int count, float signature, float help) {
        if (width <= 0 || y + lineHeight <= 0 || y >= height) return default;
        float below = height - y - lineHeight - Gap;
        float above = y - Gap;
        float room = Math.Max(below, above) - Border;
        int rows = Math.Min(count, MaxRows);
        float minimum = Math.Min(rows, 2) * RowHeight;
        if (count > 0 && signature > 0) signature += Divider;
        if (minimum + signature + help > room) help = 0;
        if (minimum + signature > room) signature = 0;
        rows = Math.Min(rows, (int)MathF.Floor((room - signature - help) / RowHeight));
        if (rows < 0 || rows == 0 && (count > 0 || signature == 0)) return default;
        float h = Border + rows * RowHeight + signature + help;
        float w = Math.Min(width, desiredWidth);
        return new(Math.Clamp(x, 0, width - w), below >= h ? y + lineHeight + Gap : above - h,
            w, h, rows, signature > 0, help > 0);
    }
}
