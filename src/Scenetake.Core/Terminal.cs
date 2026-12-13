using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.Unicode;

namespace Scenetake.Core;

internal readonly record struct TerminalTheme(string Foreground, string Background, string[] AnsiPalette)
{
    private static readonly string[] DefaultPalette = RenderSettingsResolver.DefaultPalette.Split(':');

    internal static TerminalTheme FromResolved(ResolvedTheme theme)
    {
        var parts = theme.Palette.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 16)
        {
            var palette = (string[])DefaultPalette.Clone();
            Array.Copy(parts, palette, parts.Length);
            return new TerminalTheme(theme.Fg, theme.Bg, palette);
        }

        return new TerminalTheme(theme.Fg, theme.Bg, parts[..16]);
    }

    /// <summary>A theme for a screen that is only measured, never drawn. Colors do not move the cursor.</summary>
    internal static TerminalTheme ForMeasuring() => new(RenderSettingsResolver.DefaultFg, RenderSettingsResolver.DefaultBg, (string[])DefaultPalette.Clone());
}

/// <summary>The lines a cell's text is drawn with.</summary>
[Flags]
internal enum TextDecoration : byte
{
    None = 0,
    Underline = 1,
    Strike = 2,
    Overline = 4,
}

internal readonly record struct CellStyle(
    string Foreground, string Background, bool Bold, bool Italic, TextDecoration Decoration,
    bool Reversed = false, bool Faint = false, bool Concealed = false)
{
    internal static CellStyle Default(TerminalTheme theme) =>
        new(theme.Foreground, theme.Background, false, false, TextDecoration.None);

    internal CellStyle With(TextDecoration decoration, bool on) =>
        this with { Decoration = on ? Decoration | decoration : Decoration & ~decoration };
}

internal enum CellConcealment : byte
{
    None,
    Text,
    SoftGlyph,
}

internal readonly struct ScreenCell(string text, CellStyle style, bool isWide = false, bool isWideContinuation = false, SoftGlyph? glyph = null, CellConcealment concealment = CellConcealment.None)
{
    internal string Text => text;

    /// <summary>
    /// The soft font (DECDLD) glyph drawn in this cell instead of <see cref="Text"/>, or null.
    /// <see cref="Text"/> then holds the character code the program wrote.
    /// </summary>
    internal SoftGlyph? Glyph => glyph;
    internal CellStyle Style => style;
    internal string Foreground => style.Foreground;
    internal string Background => style.Background;
    internal bool Bold => style.Bold;
    internal bool Italic => style.Italic;
    internal TextDecoration Decoration => style.Decoration;
    internal bool Reversed => style.Reversed;
    internal bool Faint => style.Faint;
    internal bool IsWide => isWide;
    internal bool IsWideContinuation => isWideContinuation;
    internal CellConcealment Concealment => concealment;
    internal CellStyle ToStyle() => style;
}

/// <summary>
/// One glyph of a soft font (DECDLD): the bitmap of its character matrix, which renderers scale to
/// the cell. Glyphs are interned, so equal bitmaps are one instance and cells compare them by reference.
/// </summary>
internal sealed class SoftGlyph
{
    /// <summary>Largest matrix kept, in pixels. DEC terminals use at most 16×32; data beyond these is dropped.</summary>
    internal const int MaxWidth = 64;
    internal const int MaxHeight = 64;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<SoftGlyph, SoftGlyph> s_interned = new(ContentComparer.Instance);

    private SoftGlyph(int width, int height, ulong[] rows, ulong hash)
    {
        Width = width;
        Height = height;
        Rows = rows;
        Hash = hash;
    }

    internal int Width { get; }
    internal int Height { get; }

    /// <summary>One entry per pixel row, top first. Bit x is the pixel in column x, so column 0 is bit 0.</summary>
    internal ulong[] Rows { get; }

    /// <summary>A hash of the bitmap, the same in every replay, for row hashes and frame signatures.</summary>
    internal ulong Hash { get; }

    internal bool IsSet(int x, int y) => ((Rows[y] >> x) & 1) != 0;

    /// <summary>The glyph for this bitmap. Bits at or beyond <paramref name="width"/> are ignored.</summary>
    internal static SoftGlyph Intern(int width, int height, ReadOnlySpan<ulong> rows)
    {
        width = Math.Clamp(width, 1, MaxWidth);
        height = Math.Clamp(height, 1, MaxHeight);
        var mask = width == 64 ? ulong.MaxValue : (1UL << width) - 1;
        var copy = new ulong[height];
        const ulong fnvPrime = 1099511628211UL;
        var hash = 1469598103934665603UL;
        hash = (hash ^ (ulong)width) * fnvPrime;
        hash = (hash ^ (ulong)height) * fnvPrime;
        for (var y = 0; y < height; y++)
        {
            copy[y] = y < rows.Length ? rows[y] & mask : 0;
            hash = (hash ^ copy[y]) * fnvPrime;
        }

        var candidate = new SoftGlyph(width, height, copy, hash);
        return s_interned.GetOrAdd(candidate, candidate);
    }

    private sealed class ContentComparer : IEqualityComparer<SoftGlyph>
    {
        internal static readonly ContentComparer Instance = new();

        public bool Equals(SoftGlyph? x, SoftGlyph? y) =>
            ReferenceEquals(x, y)
            || (x is not null && y is not null && x.Hash == y.Hash && x.Width == y.Width && x.Height == y.Height
                && x.Rows.AsSpan().SequenceEqual(y.Rows));

        public int GetHashCode(SoftGlyph obj) => obj.Hash.GetHashCode();
    }
}

internal sealed class ScreenBuffer
{
    private static readonly string[] CharCache = CreateCharCache();
    private static readonly string Space = " ";

    private readonly TerminalTheme _theme;
    private ScreenCell[,] _mainCells;
    // Only while the program is on the alternate screen. Entering it starts a blank one, so none is kept outside it,
    // and a screen that never enters it, such as every canvas-sized copy a render makes, allocates none.
    private ScreenCell[,]? _altCells;
    private ScreenCell[,] _cells;
    private bool _isAltScreen;
    private int _savedRow;
    private int _savedCol;
    private int _savedMainRow;
    private int _savedMainCol;
    private bool _savedMainPendingWrap;
    private int _scrollTop;
    private int _scrollBottom;
    private bool _pendingWrap;

    // What an erase or a scroll fills cells with: the default style with the program's current background color, as a
    // terminal with background color erase (bce) does. The foreground, bold, reverse, and underline stay out of it.
    private CellStyle _eraseStyle;

    internal ScreenBuffer(int width, int height, TerminalTheme theme)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        _theme = theme;
        DefaultStyle = CellStyle.Default(theme);
        _eraseStyle = DefaultStyle;
        _mainCells = CreateBlankCells();
        _cells = _mainCells;
        _scrollTop = 0;
        _scrollBottom = Height - 1;
        CursorRow = 0;
        CursorCol = 0;
        CursorVisible = true;
    }

    internal int Width { get; private set; }
    internal int Height { get; private set; }

    /// <summary>How many times the screen has entered or left the alternate screen. Repeated enters or leaves do not count.</summary>
    internal int AlternateScreenSwitches { get; private set; }

    internal int CursorRow { get; private set; }
    internal int CursorCol { get; private set; }

    /// <summary>Whether the last column was written and the next character goes to the next row.</summary>
    internal bool PendingWrap => _pendingWrap;

    internal bool IsAlternateScreen => _isAltScreen;
    internal bool CursorVisible { get; set; }
    internal CellStyle DefaultStyle { get; }

    /// <summary>Sets the background color that erases and scrolls fill with from now on: the program's current one.</summary>
    internal void SetEraseBackground(string background) =>
        _eraseStyle = background == DefaultStyle.Background ? DefaultStyle : DefaultStyle with { Background = background };

    internal ScreenCell GetCell(int row, int col)
    {
        if ((uint)row >= (uint)Height || (uint)col >= (uint)Width)
            return BlankCell();

        return _cells[row, col];
    }

    /// <summary>
    /// Writes <paramref name="text"/> in every cell of the main and the alternate screen, keeping each cell's width. A
    /// copy of a screen that reads the same output then tells the cells that the program wrote since from the others:
    /// those still hold the text. Scrolls and erases move and clear them as they do the program's own.
    /// </summary>
    internal void FillText(string text)
    {
        FillText(_mainCells, text);
        if (_altCells is not null)
            FillText(_altCells, text);
    }

    private static void FillText(ScreenCell[,] cells, string text)
    {
        for (var row = 0; row < cells.GetLength(0); row++)
        {
            for (var col = 0; col < cells.GetLength(1); col++)
            {
                ref var cell = ref cells[row, col];
                if (!cell.IsWideContinuation)
                    cell = new ScreenCell(text, cell.Style, cell.IsWide);
            }
        }
    }

    internal bool RowEquals(ScreenBuffer other, int row)
    {
        if (Width != other.Width)
            return false;

        var w = Width;
        for (var col = 0; col < w; col++)
        {
            ref readonly var a = ref _cells[row, col];
            ref readonly var b = ref other._cells[row, col];
            if (a.Text != b.Text || a.Style != b.Style || a.IsWide != b.IsWide || a.IsWideContinuation != b.IsWideContinuation || a.Glyph != b.Glyph)
                return false;
        }

        return true;
    }

    /// <summary>Same comparison as <see cref="RowEquals(ScreenBuffer, int)"/>, against a row copied with <see cref="CopyRowTo"/>.</summary>
    internal bool RowEquals(int row, ReadOnlySpan<ScreenCell> other)
    {
        if (Width != other.Length)
            return false;

        var w = Width;
        for (var col = 0; col < w; col++)
        {
            ref readonly var a = ref _cells[row, col];
            ref readonly var b = ref other[col];
            if (a.Text != b.Text || a.Style != b.Style || a.IsWide != b.IsWide || a.IsWideContinuation != b.IsWideContinuation || a.Glyph != b.Glyph)
                return false;
        }

        return true;
    }

    internal void CopyRowTo(int row, ScreenCell[] destination) =>
        System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref _cells[row, 0], Width).CopyTo(destination);

    /// <summary>Same test as <see cref="IsRowBlank(int)"/>, for a row copied with <see cref="CopyRowTo"/>.</summary>
    internal static bool IsRowBlank(ReadOnlySpan<ScreenCell> cells, CellStyle defaultStyle)
    {
        foreach (ref readonly var cell in cells)
        {
            if (cell.Text != Space || cell.Style != defaultStyle || cell.IsWide || cell.IsWideContinuation || cell.Glyph is not null)
                return false;
        }

        return true;
    }

    internal bool IsRowBlank(int row)
    {
        if ((uint)row >= (uint)Height)
            return true;

        for (var col = 0; col < Width; col++)
        {
            ref readonly var cell = ref _cells[row, col];
            if (cell.Text != Space || cell.Style != DefaultStyle || cell.IsWide || cell.IsWideContinuation || cell.Glyph is not null)
                return false;
        }

        return true;
    }

    /// <summary>A hash of one row's cells (text, style, width), for finding rows with identical content.</summary>
    internal ulong RowHash(int row)
    {
        const ulong fnvOffset = 1469598103934665603UL;
        const ulong fnvPrime = 1099511628211UL;

        var hash = fnvOffset;
        for (var col = 0; col < Width; col++)
        {
            ref readonly var cell = ref _cells[row, col];
            var style = cell.Style;
            hash = MixString(hash, cell.Text.AsSpan(), fnvPrime);
            hash = MixString(hash, style.Foreground.AsSpan(), fnvPrime);
            hash = MixString(hash, style.Background.AsSpan(), fnvPrime);
            hash = MixStyleFlags(hash, style, cell.IsWide, cell.IsWideContinuation, fnvPrime);
            if (cell.Glyph is { } glyph)
                hash = MixUlong(hash, glyph.Hash, fnvPrime);
        }

        return hash;
    }

    internal ulong ComputeCanvasSignature(int canvasWidth, int canvasHeight) =>
        ComputeCanvasSignature(CanvasWindow.Whole(canvasWidth, canvasHeight));

    /// <summary>A hash of what <paramref name="canvas"/> shows: its cells, and the cursor when it is inside.</summary>
    internal ulong ComputeCanvasSignature(CanvasWindow canvas)
    {
        const ulong fnvOffset = 1469598103934665603UL;
        const ulong fnvPrime = 1099511628211UL;

        var cursorRow = CursorRow - canvas.Top;
        var cursorCol = CursorCol - canvas.Left;
        var cursorShown = CursorVisible && (uint)cursorRow < (uint)canvas.Height && (uint)cursorCol < (uint)canvas.Width;
        var signature = fnvOffset;
        signature = MixInt(signature, cursorRow, fnvPrime);
        signature = MixInt(signature, cursorCol, fnvPrime);
        signature = MixInt(signature, cursorShown ? 1 : 0, fnvPrime);

        var blank = BlankCell();
        for (var viewRow = 0; viewRow < canvas.Height; viewRow++)
        {
            var row = viewRow + canvas.Top;
            var inRow = (uint)row < (uint)Height;
            for (var viewCol = 0; viewCol < canvas.Width; viewCol++)
            {
                var col = viewCol + canvas.Left;
                var cell = inRow && (uint)col < (uint)Width ? _cells[row, col] : blank;
                var style = cell.Style;
                signature = MixString(signature, cell.Text.AsSpan(), fnvPrime);
                signature = MixString(signature, style.Foreground.AsSpan(), fnvPrime);
                signature = MixString(signature, style.Background.AsSpan(), fnvPrime);
                signature = MixStyleFlags(signature, style, cell.IsWide, cell.IsWideContinuation, fnvPrime);
                if (cell.Glyph is { } glyph)
                    signature = MixUlong(signature, glyph.Hash, fnvPrime);
            }
        }

        return signature;
    }

    private static ulong MixString(ulong signature, ReadOnlySpan<char> value, ulong fnvPrime)
    {
        foreach (var ch in value)
        {
            signature ^= ch;
            signature *= fnvPrime;
        }

        signature ^= 0xFF;
        signature *= fnvPrime;
        return signature;
    }

    // A concealed cell holds no text (PutCodePoint), so it needs no flag here.
    private static ulong MixStyleFlags(ulong signature, CellStyle style, bool isWide, bool isWideContinuation, ulong fnvPrime)
    {
        var flags = (uint)style.Decoration;
        if (style.Bold) flags |= 8;
        if (style.Italic) flags |= 16;
        if (style.Reversed) flags |= 32;
        if (style.Faint) flags |= 64;
        if (isWide) flags |= 128;
        if (isWideContinuation) flags |= 256;
        signature ^= flags;
        signature *= fnvPrime;
        return signature;
    }

    private static ulong MixUlong(ulong signature, ulong value, ulong fnvPrime)
    {
        unchecked
        {
            signature ^= value;
            signature *= fnvPrime;
        }

        return signature;
    }

    private static ulong MixInt(ulong signature, int value, ulong fnvPrime)
    {
        unchecked
        {
            signature ^= (ulong)(uint)value;
            signature *= fnvPrime;
        }

        return signature;
    }

    internal static string CharStr(char value) =>
        value < CharCache.Length ? CharCache[value] : value.ToString();

    private static string[] CreateCharCache()
    {
        var cache = new string[128];
        for (var i = 0; i < cache.Length; i++)
            cache[i] = ((char)i).ToString();
        return cache;
    }

    internal void Resize(int newWidth, int newHeight)
    {
        newWidth = Math.Max(1, newWidth);
        newHeight = Math.Max(1, newHeight);
        if (newWidth == Width && newHeight == Height)
            return;

        var resizedMain = ResizeCells(_mainCells, Width, Height, newWidth, newHeight, DefaultStyle);
        var resizedAlt = _altCells is null ? null : ResizeCells(_altCells, Width, Height, newWidth, newHeight, DefaultStyle);
        Width = newWidth;
        Height = newHeight;
        _mainCells = resizedMain;
        _altCells = resizedAlt;
        _cells = ShownCells();
        _scrollTop = 0;
        _scrollBottom = Height - 1;
        CursorRow = Math.Clamp(CursorRow, 0, Height - 1);
        CursorCol = Math.Clamp(CursorCol, 0, Width - 1);
        _pendingWrap = false;
    }

    // The cells on show. A canvas-sized copy (CopyWindow) keeps the alternate screen's flag, but its cells are its own
    // main cells.
    private ScreenCell[,] ShownCells() => _isAltScreen && _altCells is not null ? _altCells : _mainCells;

    /// <summary>
    /// A copy of the cells <paramref name="canvas"/> covers, as a screen of its size. Cells outside this screen are
    /// blank. A wide character that the window's edge cuts in half becomes blank. The cursor keeps its place on the
    /// cells, and it is hidden when it is outside the window.
    /// </summary>
    /// <param name="reuse">
    /// A copy that an earlier call made and that nobody reads any more. When it has the window's size it is filled
    /// again and returned, so a replay copies every frame into one screen instead of allocating one per frame.
    /// </param>
    internal ScreenBuffer CopyWindow(CanvasWindow canvas, ScreenBuffer? reuse = null)
    {
        var view = reuse is not null && !ReferenceEquals(reuse, this) && reuse._theme == _theme
            && reuse.Width == Math.Max(1, canvas.Width) && reuse.Height == Math.Max(1, canvas.Height)
            ? reuse
            : new ScreenBuffer(canvas.Width, canvas.Height, _theme);
        var blank = view.BlankCell();
        for (var viewRow = 0; viewRow < view.Height; viewRow++)
        {
            var row = viewRow + canvas.Top;
            if ((uint)row >= (uint)Height)
            {
                for (var viewCol = 0; viewCol < view.Width; viewCol++)
                    view._cells[viewRow, viewCol] = blank;
                continue;
            }

            for (var viewCol = 0; viewCol < view.Width; viewCol++)
            {
                var col = viewCol + canvas.Left;
                view._cells[viewRow, viewCol] = (uint)col < (uint)Width ? _cells[row, col] : blank;
            }

            if (view._cells[viewRow, 0].IsWideContinuation)
                view._cells[viewRow, 0] = view.BlankCell();
            if (view._cells[viewRow, view.Width - 1].IsWide)
                view._cells[viewRow, view.Width - 1] = view.BlankCell();
        }

        var cursorRow = CursorRow - canvas.Top;
        var cursorCol = CursorCol - canvas.Left;
        var inside = (uint)cursorRow < (uint)view.Height && (uint)cursorCol < (uint)view.Width;
        view.CursorRow = inside ? cursorRow : 0;
        view.CursorCol = inside ? cursorCol : 0;
        view.CursorVisible = CursorVisible && inside;
        view._isAltScreen = _isAltScreen;
        view.AlternateScreenSwitches = AlternateScreenSwitches;
        return view;
    }

    /// <summary>
    /// A copy of what this screen shows, its cells and its cursor, for a caller that keeps a screen while the replay
    /// goes on. <paramref name="reuse"/>, an earlier copy of this size, is filled again.
    /// </summary>
    internal ScreenBuffer CopyScreen(ScreenBuffer? reuse)
    {
        var copy = reuse is not null && !ReferenceEquals(reuse, this) && reuse._theme == _theme && reuse.Width == Width && reuse.Height == Height
            ? reuse
            : new ScreenBuffer(Width, Height, _theme);
        Array.Copy(_cells, copy._mainCells, _cells.Length);
        copy._cells = copy._mainCells;
        copy.CursorRow = CursorRow;
        copy.CursorCol = CursorCol;
        copy.CursorVisible = CursorVisible;
        copy._isAltScreen = _isAltScreen;
        copy.AlternateScreenSwitches = AlternateScreenSwitches;
        return copy;
    }

    /// <summary>
    /// How many rows and columns of <paramref name="canvas"/> hold something to see: the last row and the last
    /// column with a cell that is not blank (<see cref="IsRowBlank(int)"/>), or with the visible cursor, plus one.
    /// Zero when the window shows nothing.
    /// </summary>
    internal (int Rows, int Cols) ContentExtent(CanvasWindow canvas)
    {
        var rows = 0;
        var cols = 0;
        for (var viewRow = 0; viewRow < canvas.Height; viewRow++)
        {
            var row = viewRow + canvas.Top;
            if ((uint)row >= (uint)Height)
                break;

            var end = Math.Min(canvas.Width, Width - canvas.Left);
            for (var viewCol = end - 1; viewCol >= 0; viewCol--)
            {
                ref readonly var cell = ref _cells[row, viewCol + canvas.Left];
                if (cell.Text != Space || cell.Style != DefaultStyle || cell.IsWide || cell.IsWideContinuation || cell.Glyph is not null)
                {
                    rows = viewRow + 1;
                    cols = Math.Max(cols, viewCol + 1);
                    break;
                }
            }
        }

        var cursorRow = CursorRow - canvas.Top;
        var cursorCol = CursorCol - canvas.Left;
        if (CursorVisible && (uint)cursorRow < (uint)canvas.Height && (uint)cursorCol < (uint)canvas.Width)
        {
            rows = Math.Max(rows, cursorRow + 1);
            cols = Math.Max(cols, cursorCol + 1);
        }

        return (rows, cols);
    }

    internal ScreenBuffer Clone()
    {
        var cloned = new ScreenBuffer(Width, Height, _theme)
        {
            CursorRow = CursorRow,
            CursorCol = CursorCol,
            CursorVisible = CursorVisible,
            _savedRow = _savedRow,
            _savedCol = _savedCol,
            _savedMainRow = _savedMainRow,
            _savedMainCol = _savedMainCol,
            _savedMainPendingWrap = _savedMainPendingWrap,
            _isAltScreen = _isAltScreen,
            AlternateScreenSwitches = AlternateScreenSwitches,
            _scrollTop = _scrollTop,
            _scrollBottom = _scrollBottom,
            _pendingWrap = _pendingWrap,
            _eraseStyle = _eraseStyle,
            _mainCells = CloneCells(_mainCells),
            _altCells = _altCells is null ? null : CloneCells(_altCells),
        };
        cloned._cells = cloned.ShownCells();
        return cloned;
    }

    internal void PutChar(char value, CellStyle style)
    {
        switch (value)
        {
            case '\n':
                LineFeed();
                return;
            case '\r':
                CarriageReturn();
                return;
            case '\b':
                Backspace();
                return;
            case '\t':
                // HT moves the cursor to the next tab stop, every 8 columns, and stops at the last column. It writes
                // nothing, so the cells it passes keep what they show, and it never starts a new line. A pending wrap
                // stays: the cursor is on the last column then, where a tab does not move it.
                CursorCol = Math.Min(((CursorCol / 8) + 1) * 8, Width - 1);
                return;
            default:
                if (char.IsControl(value))
                    return;
                PutPrintable(CharStr(value), style);
                return;
        }
    }

    /// <summary>Writes a soft font glyph for character code <paramref name="code"/> at the cursor, one cell wide.</summary>
    internal void PutSoftGlyph(char code, SoftGlyph glyph, CellStyle style)
    {
        WrapIfPending();
        SplitWideBefore(CursorRow, CursorCol);
        SplitWideBefore(CursorRow, CursorCol + 1);
        _cells[CursorRow, CursorCol] = style.Concealed
            ? new ScreenCell(Space, style with { Concealed = false, Decoration = TextDecoration.None }, concealment: CellConcealment.SoftGlyph)
            : new ScreenCell(CharStr(code), style, glyph: glyph);
        CursorCol++;
        if (CursorCol >= Width)
        {
            _pendingWrap = true;
            CursorCol = Width - 1;
        }
    }

    internal void PutSurrogatePair(char high, char low, CellStyle style)
    {
        // An emoji or another character outside the BMP after a full line starts the next line, as any other does.
        WrapIfPending();
        PutCodePoint(char.ConvertToUtf32(high, low), string.Create(2, (high, low), static (s, t) => { s[0] = t.high; s[1] = t.low; }), style);
    }

    internal void AppendToPreviousCell(string combining)
    {
        // After a write to the last column the cursor stays on it, and the character is there, not before it.
        var col = _pendingWrap ? CursorCol : CursorCol - 1;
        var row = CursorRow;
        if (col < 0)
        {
            if (row == 0)
                return;
            row--;
            col = Width - 1;
        }

        if (_cells[row, col].IsWideContinuation && col > 0)
            col--;

        var prev = _cells[row, col];
        // A soft font glyph is a bitmap that marks cannot combine with, and it stays one cell wide.
        if (prev.Glyph is not null || (prev.Text == Space && prev.Concealment != CellConcealment.Text))
            return;

        // A selector can still change the width of a concealed glyph without exposing its text.
        if (prev.Concealment == CellConcealment.None)
            _cells[row, col] = new ScreenCell(prev.Text + combining, prev.ToStyle(), prev.IsWide, prev.IsWideContinuation);

        if (combining == "\uFE0F" && !prev.IsWide && !prev.IsWideContinuation)
            TryPromoteCellToWide(row, col);
    }

    internal void MoveCursorTo(int row, int col)
    {
        _pendingWrap = false;
        CursorRow = Clamp(row, 0, Height - 1);
        CursorCol = Clamp(col, 0, Width - 1);
    }

    internal void MoveCursorBy(int rowDelta, int colDelta) =>
        MoveCursorTo(CursorRow + rowDelta, CursorCol + colDelta);

    internal void SaveCursor()
    {
        _savedRow = CursorRow;
        _savedCol = CursorCol;
    }

    internal void RestoreCursor() => MoveCursorTo(_savedRow, _savedCol);

    internal void CarriageReturn()
    {
        _pendingWrap = false;
        CursorCol = 0;
    }

    internal void LineFeed() => Index();

    internal void Index()
    {
        _pendingWrap = false;
        if (CursorRow == _scrollBottom)
        {
            ScrollRegionUp(_scrollTop, _scrollBottom, 1);
            return;
        }

        CursorRow = Math.Min(Height - 1, CursorRow + 1);
    }

    internal void NextLine()
    {
        CarriageReturn();
        Index();
    }

    internal void ReverseIndex()
    {
        _pendingWrap = false;
        if (CursorRow == _scrollTop)
        {
            ScrollRegionDown(_scrollTop, _scrollBottom, 1);
            return;
        }

        CursorRow = Math.Max(0, CursorRow - 1);
    }

    internal void SetScrollRegion(int top, int bottom)
    {
        top = Clamp(top, 0, Height - 1);
        bottom = Clamp(bottom, 0, Height - 1);

        if (top >= bottom)
        {
            _scrollTop = 0;
            _scrollBottom = Height - 1;
        }
        else
        {
            _scrollTop = top;
            _scrollBottom = bottom;
        }

        MoveCursorTo(0, 0);
    }

    internal void Backspace()
    {
        // As every other cursor move does: the next character goes where the cursor now is, not to a new line.
        _pendingWrap = false;
        CursorCol = Math.Max(0, CursorCol - 1);
    }

    internal void ClearLine(int mode)
    {
        switch (mode)
        {
            case 0:
                EraseCells(CursorRow, CursorCol, Width);
                return;
            case 1:
                EraseCells(CursorRow, 0, CursorCol + 1);
                return;
            case 2:
                EraseCells(CursorRow, 0, Width);
                return;
        }
    }

    internal void DeleteCharacters(int count)
    {
        if (count <= 0)
            return;

        count = Math.Min(count, Width - CursorCol);
        // A wide character that the deleted cells cut in two is blank on both sides, as with an erase.
        SplitWideBefore(CursorRow, CursorCol);
        SplitWideBefore(CursorRow, CursorCol + count);

        for (var col = CursorCol; col < Width - count; col++)
            _cells[CursorRow, col] = _cells[CursorRow, col + count];

        var erased = new ScreenCell(Space, _eraseStyle);
        for (var col = Width - count; col < Width; col++)
            _cells[CursorRow, col] = erased;
    }

    internal void InsertBlankCharacters(int count)
    {
        if (count <= 0)
            return;

        count = Math.Min(count, Width - CursorCol);
        // The blanks go in at the cursor, and cells pushed past the right edge are dropped: a wide character cut at
        // either place is blank on both sides.
        SplitWideBefore(CursorRow, CursorCol);
        SplitWideBefore(CursorRow, Width - count);

        for (var col = Width - 1; col >= CursorCol + count; col--)
            _cells[CursorRow, col] = _cells[CursorRow, col - count];

        var erased = new ScreenCell(Space, _eraseStyle);
        for (var col = CursorCol; col < CursorCol + count; col++)
            _cells[CursorRow, col] = erased;
    }

    internal void InsertLines(int count)
    {
        if (CursorRow < _scrollTop || CursorRow > _scrollBottom)
            return;

        ScrollRegionDown(CursorRow, _scrollBottom, count);
    }

    internal void DeleteLines(int count)
    {
        if (CursorRow < _scrollTop || CursorRow > _scrollBottom)
            return;

        ScrollRegionUp(CursorRow, _scrollBottom, count);
    }

    internal void ScrollUpLines(int count) =>
        ScrollRegionUp(_scrollTop, _scrollBottom, count);

    internal void ScrollDownLines(int count) =>
        ScrollRegionDown(_scrollTop, _scrollBottom, count);

    internal void EraseChars(int count)
    {
        if (count <= 0)
            return;

        EraseCells(CursorRow, CursorCol, Math.Min(Width, CursorCol + count));
    }

    /// <summary>
    /// ED: 0 erases from the cursor to the end of the screen, 1 from its start to the cursor, 2 all of it. 3 erases the
    /// scrollback in a terminal, and scenetake keeps none, so it changes nothing, as an unknown mode does not.
    /// </summary>
    internal void ClearDisplay(int mode)
    {
        switch (mode)
        {
            case 0:
                EraseCells(CursorRow, CursorCol, Width);
                for (var row = CursorRow + 1; row < Height; row++)
                    EraseCells(row, 0, Width);
                return;
            case 1:
                for (var row = 0; row < CursorRow; row++)
                    EraseCells(row, 0, Width);
                EraseCells(CursorRow, 0, CursorCol + 1);
                return;
            case 2:
                for (var row = 0; row < Height; row++)
                    EraseCells(row, 0, Width);
                return;
        }
    }

    /// <summary>
    /// Columns <paramref name="from"/> up to <paramref name="to"/> of <paramref name="row"/> become blanks in the erase
    /// style. A wide character with one cell inside the range and one outside is blank on both sides.
    /// </summary>
    private void EraseCells(int row, int from, int to)
    {
        SplitWideBefore(row, from);
        SplitWideBefore(row, to);
        var erased = new ScreenCell(Space, _eraseStyle);
        for (var col = from; col < to; col++)
            _cells[row, col] = erased;
    }

    /// <summary>
    /// A wide character takes two cells, and a write, an erase, an insert, or a delete may reach only one of them.
    /// When <paramref name="col"/> is the second cell of one, a change starts or ends between its two cells: both become
    /// blanks that keep its colors, as in a terminal, so no half of a character is drawn over its neighbor.
    /// </summary>
    private void SplitWideBefore(int row, int col)
    {
        if (col <= 0 || col >= Width || !_cells[row, col].IsWideContinuation)
            return;

        _cells[row, col - 1] = new ScreenCell(Space, _cells[row, col - 1].Style);
        _cells[row, col] = new ScreenCell(Space, _cells[row, col].Style);
    }

    internal void SetAlternateScreen(bool enabled)
    {
        if (enabled)
        {
            if (_isAltScreen)
                return;

            _savedMainRow = CursorRow;
            _savedMainCol = CursorCol;
            _savedMainPendingWrap = _pendingWrap;
            _altCells = CreateBlankCells();
            _cells = _altCells;
            CursorRow = 0;
            CursorCol = 0;
            _pendingWrap = false;
            _scrollTop = 0;
            _scrollBottom = Height - 1;
            _isAltScreen = true;
            AlternateScreenSwitches++;
            return;
        }

        if (!_isAltScreen)
            return;

        _cells = _mainCells;
        _altCells = null;
        _isAltScreen = false;
        AlternateScreenSwitches++;
        CursorRow = Clamp(_savedMainRow, 0, Height - 1);
        CursorCol = Clamp(_savedMainCol, 0, Width - 1);
        _pendingWrap = _savedMainPendingWrap;
        _scrollTop = 0;
        _scrollBottom = Height - 1;
    }

    private void TryPromoteCellToWide(int row, int col)
    {
        if (col + 1 >= Width)
            return;

        var next = _cells[row, col + 1];
        if (next.Text != Space || next.Concealment != CellConcealment.None || next.Glyph is not null || next.IsWideContinuation)
            return;

        var cell = _cells[row, col];
        _cells[row, col] = new ScreenCell(cell.Text, cell.ToStyle(), isWide: true, concealment: cell.Concealment);
        _cells[row, col + 1] = new ScreenCell(Space, cell.ToStyle(), isWideContinuation: true);

        if (CursorRow == row && CursorCol == col + 1)
        {
            CursorCol++;
            if (CursorCol >= Width)
            {
                _pendingWrap = true;
                CursorCol = Width - 1;
            }
        }
    }

    private void WrapIfPending()
    {
        if (!_pendingWrap)
            return;

        _pendingWrap = false;
        CursorCol = 0;
        Index();
    }

    private void PutPrintable(string text, CellStyle style)
    {
        WrapIfPending();
        var cp = Utf16CodePoint(text);
        if (cp < 0)
            return;

        PutCodePoint(cp, text, style);
    }

    private void PutCodePoint(int cp, string text, CellStyle style)
    {
        var isWide = IsWideCodePoint(cp);
        if (isWide && CursorCol + 1 >= Width)
        {
            SplitWideBefore(CursorRow, CursorCol);
            _cells[CursorRow, CursorCol] = BlankCell();
            CursorCol = 0;
            Index();
        }

        SplitWideBefore(CursorRow, CursorCol);
        SplitWideBefore(CursorRow, CursorCol + (isWide ? 2 : 1));
        var concealment = style.Concealed && text != Space ? CellConcealment.Text : CellConcealment.None;
        if (style.Concealed)
        {
            // Keep the cell's background without storing the hidden glyph in the screen buffer.
            text = Space;
            style = style with { Concealed = false, Decoration = TextDecoration.None };
        }

        _cells[CursorRow, CursorCol] = new ScreenCell(text, style, isWide, concealment: concealment);
        CursorCol++;

        if (isWide && CursorCol < Width)
        {
            _cells[CursorRow, CursorCol] = new ScreenCell(Space, style, isWideContinuation: true);
            CursorCol++;
        }

        if (CursorCol >= Width)
        {
            _pendingWrap = true;
            CursorCol = Width - 1;
        }
    }

    private static int Utf16CodePoint(string text) =>
        text.Length switch
        {
            0 => -1,
            1 => text[0],
            2 when char.IsHighSurrogate(text[0]) && char.IsLowSurrogate(text[1]) => char.ConvertToUtf32(text[0], text[1]),
            _ => -1
        };

    /// <summary>
    /// Whether the character takes two cells: East_Asian_Width W or F in Unicode 15.1, as glibc's wcwidth and Windows'
    /// ConPTY count it. A program puts the text after it where its own count says, so a cell more or less here moves
    /// that text. An emoji that is text by default, such as 🌡, takes one cell until U+FE0F follows it.
    /// </summary>
    internal static bool IsWideCodePoint(int cp)
    {
        if (cp < 0x1100)
            return false;

        var ranges = WideRanges;
        int low = 0, high = ranges.Length / 2 - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            if (cp < ranges[mid * 2])
                high = mid - 1;
            else if (cp > ranges[mid * 2 + 1])
                low = mid + 1;
            else
                return true;
        }

        return false;
    }

    // The first and last code point of each run of East_Asian_Width W or F in Unicode 15.1 (EastAsianWidth.txt), in order.
    internal static ReadOnlySpan<int> WideRanges =>
    [
        0x1100, 0x115F, 0x231A, 0x231B, 0x2329, 0x232A, 0x23E9, 0x23EC, 0x23F0, 0x23F0, 0x23F3, 0x23F3,
        0x25FD, 0x25FE, 0x2614, 0x2615, 0x2648, 0x2653, 0x267F, 0x267F, 0x2693, 0x2693, 0x26A1, 0x26A1,
        0x26AA, 0x26AB, 0x26BD, 0x26BE, 0x26C4, 0x26C5, 0x26CE, 0x26CE, 0x26D4, 0x26D4, 0x26EA, 0x26EA,
        0x26F2, 0x26F3, 0x26F5, 0x26F5, 0x26FA, 0x26FA, 0x26FD, 0x26FD, 0x2705, 0x2705, 0x270A, 0x270B,
        0x2728, 0x2728, 0x274C, 0x274C, 0x274E, 0x274E, 0x2753, 0x2755, 0x2757, 0x2757, 0x2795, 0x2797,
        0x27B0, 0x27B0, 0x27BF, 0x27BF, 0x2B1B, 0x2B1C, 0x2B50, 0x2B50, 0x2B55, 0x2B55, 0x2E80, 0x2E99,
        0x2E9B, 0x2EF3, 0x2F00, 0x2FD5, 0x2FF0, 0x303E, 0x3041, 0x3096, 0x3099, 0x30FF, 0x3105, 0x312F,
        0x3131, 0x318E, 0x3190, 0x31E3, 0x31EF, 0x321E, 0x3220, 0x3247, 0x3250, 0x4DBF, 0x4E00, 0xA48C,
        0xA490, 0xA4C6, 0xA960, 0xA97C, 0xAC00, 0xD7A3, 0xF900, 0xFAFF, 0xFE10, 0xFE19, 0xFE30, 0xFE52,
        0xFE54, 0xFE66, 0xFE68, 0xFE6B, 0xFF01, 0xFF60, 0xFFE0, 0xFFE6, 0x16FE0, 0x16FE4, 0x16FF0, 0x16FF1,
        0x17000, 0x187F7, 0x18800, 0x18CD5, 0x18D00, 0x18D08, 0x1AFF0, 0x1AFF3, 0x1AFF5, 0x1AFFB, 0x1AFFD, 0x1AFFE,
        0x1B000, 0x1B122, 0x1B132, 0x1B132, 0x1B150, 0x1B152, 0x1B155, 0x1B155, 0x1B164, 0x1B167, 0x1B170, 0x1B2FB,
        0x1F004, 0x1F004, 0x1F0CF, 0x1F0CF, 0x1F18E, 0x1F18E, 0x1F191, 0x1F19A, 0x1F200, 0x1F202, 0x1F210, 0x1F23B,
        0x1F240, 0x1F248, 0x1F250, 0x1F251, 0x1F260, 0x1F265, 0x1F300, 0x1F320, 0x1F32D, 0x1F335, 0x1F337, 0x1F37C,
        0x1F37E, 0x1F393, 0x1F3A0, 0x1F3CA, 0x1F3CF, 0x1F3D3, 0x1F3E0, 0x1F3F0, 0x1F3F4, 0x1F3F4, 0x1F3F8, 0x1F43E,
        0x1F440, 0x1F440, 0x1F442, 0x1F4FC, 0x1F4FF, 0x1F53D, 0x1F54B, 0x1F54E, 0x1F550, 0x1F567, 0x1F57A, 0x1F57A,
        0x1F595, 0x1F596, 0x1F5A4, 0x1F5A4, 0x1F5FB, 0x1F64F, 0x1F680, 0x1F6C5, 0x1F6CC, 0x1F6CC, 0x1F6D0, 0x1F6D2,
        0x1F6D5, 0x1F6D7, 0x1F6DC, 0x1F6DF, 0x1F6EB, 0x1F6EC, 0x1F6F4, 0x1F6FC, 0x1F7E0, 0x1F7EB, 0x1F7F0, 0x1F7F0,
        0x1F90C, 0x1F93A, 0x1F93C, 0x1F945, 0x1F947, 0x1F9FF, 0x1FA70, 0x1FA7C, 0x1FA80, 0x1FA88, 0x1FA90, 0x1FABD,
        0x1FABF, 0x1FAC5, 0x1FACE, 0x1FADB, 0x1FAE0, 0x1FAE8, 0x1FAF0, 0x1FAF8, 0x20000, 0x2FFFD, 0x30000, 0x3FFFD,
    ];

    // Rows scrolled off the top are dropped. Nothing renders scrollback, and keeping it would grow
    // replay memory with every line a recording scrolls. Rows that a scroll brings in have the erase style, so
    // output that scrolls under a background color keeps that color on its new lines.
    private void ScrollRegionUp(int top, int bottom, int count)
    {
        if (count <= 0 || top < 0 || bottom >= Height || top > bottom)
            return;

        count = Math.Min(count, bottom - top + 1);
        var cells = RegionCells(top, bottom);
        var cleared = count * Width;
        cells[cleared..].CopyTo(cells);
        cells[^cleared..].Fill(new ScreenCell(Space, _eraseStyle));
    }

    private void ScrollRegionDown(int top, int bottom, int count)
    {
        if (count <= 0 || top < 0 || bottom >= Height || top > bottom)
            return;

        count = Math.Min(count, bottom - top + 1);
        var cells = RegionCells(top, bottom);
        var cleared = count * Width;
        cells[..^cleared].CopyTo(cells[cleared..]);
        cells[..cleared].Fill(new ScreenCell(Space, _eraseStyle));
    }

    // Rows top..bottom of the active screen as one span. Rows are contiguous in the row-major
    // array, so a scroll moves the whole region in one block copy (which handles the overlap)
    // instead of copying cell by cell for every line.
    private Span<ScreenCell> RegionCells(int top, int bottom) =>
        System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref _cells[top, 0], (bottom - top + 1) * Width);

    private ScreenCell BlankCell() => new(Space, DefaultStyle);

    private ScreenCell[,] CreateBlankCells()
    {
        var cells = new ScreenCell[Height, Width];
        for (var row = 0; row < Height; row++)
        {
            for (var col = 0; col < Width; col++)
                cells[row, col] = BlankCell();
        }

        return cells;
    }

    private static ScreenCell[,] CloneCells(ScreenCell[,] source)
    {
        var cloned = new ScreenCell[source.GetLength(0), source.GetLength(1)];
        Array.Copy(source, cloned, source.Length);
        return cloned;
    }

    private static ScreenCell[,] ResizeCells(
        ScreenCell[,] source,
        int oldWidth,
        int oldHeight,
        int newWidth,
        int newHeight,
        CellStyle blankStyle)
    {
        var blank = new ScreenCell(Space, blankStyle);
        var resized = new ScreenCell[newHeight, newWidth];
        for (var row = 0; row < newHeight; row++)
        {
            for (var col = 0; col < newWidth; col++)
            {
                resized[row, col] = row < oldHeight && col < oldWidth
                    ? source[row, col]
                    : blank;
            }
        }

        return resized;
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}

internal sealed class AnsiParser
{
    private const int MissingParameter = int.MinValue;

    private readonly ScreenBuffer _buffer;
    private readonly TerminalTheme _theme;
    private readonly List<int> _csiParams = new(8);
    // For each parameter, 1 when a colon comes before it, which makes it part of the parameter before (ITU T.416).
    private readonly List<int> _csiAfterColon = new(8);
    private readonly CharsetState _charsets = new();
    private CellStyle _style;
    private byte[] _buf = [];
    private int _pendingLength;

    /// <summary>The set that text now draws with: the designation in GL (<see cref="CharsetState.InGl"/>).</summary>
    internal string CharsetInGl => _charsets.InGl;

    internal AnsiParser(ScreenBuffer buffer, TerminalTheme theme)
    {
        _buffer = buffer;
        _theme = theme;
        _style = _buffer.DefaultStyle;
    }

    /// <summary>
    /// Called with the code of a device status query, <c>CSI 5 n</c> or <c>CSI 6 n</c> (where is the cursor), when the
    /// output reaches it, so the buffer's cursor is the one the program asks about. Null where nothing answers.
    /// </summary>
    internal Action<int>? StatusQuery { get; init; }

    internal void Process(string text)
    {
        if (text.Length == 0)
            return;

        var byteCount = Encoding.UTF8.GetByteCount(text);
        EnsureBuffer(_pendingLength + byteCount);
        Encoding.UTF8.GetBytes(text, _buf.AsSpan(_pendingLength));
        var combined = _buf.AsSpan(0, _pendingLength + byteCount);
        _pendingLength = 0;
        ProcessCoreUtf8(combined);
    }

    internal void ProcessUtf8(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty)
            return;

        if (_pendingLength > 0)
        {
            EnsureBuffer(_pendingLength + utf8.Length);
            utf8.CopyTo(_buf.AsSpan(_pendingLength));
            var combined = _buf.AsSpan(0, _pendingLength + utf8.Length);
            _pendingLength = 0;
            ProcessCoreUtf8(combined);
            return;
        }

        ProcessCoreUtf8(utf8);
    }

    private void EnsureBuffer(int capacity)
    {
        if (_buf.Length >= capacity)
            return;

        var newBuf = new byte[Math.Max(capacity, _buf.Length < 16 ? 16 : _buf.Length * 2)];
        if (_pendingLength > 0)
            _buf.AsSpan(0, _pendingLength).CopyTo(newBuf);
        _buf = newBuf;
    }

    private void SavePending(ReadOnlySpan<byte> tail)
    {
        if (tail.IsEmpty)
            return;

        EnsureBuffer(tail.Length);
        tail.CopyTo(_buf);
        _pendingLength = tail.Length;
    }

    private void ProcessCoreUtf8(ReadOnlySpan<byte> input)
    {
        var i = 0;
        while (i < input.Length)
        {
            var b = input[i];
            if (b == 0x1B)
            {
                if (!TryHandleEscape(input, i, out var escapeEndIndex))
                {
                    SavePending(input[i..]);
                    return;
                }

                i = escapeEndIndex + 1;
                continue;
            }

            if (b == (byte)'^' && i + 2 < input.Length && input[i + 1] == (byte)'[' && input[i + 2] == (byte)']')
            {
                if (!TrySkipString(input, i + 3, out var oscEnd, out _, caretTerminator: true))
                {
                    SavePending(input[i..]);
                    return;
                }

                i = oscEnd + 1;
                continue;
            }

            var status = Rune.DecodeFromUtf8(input[i..], out var rune, out var consumed);
            if (status == OperationStatus.NeedMoreData)
            {
                SavePending(input[i..]);
                return;
            }

            if (status != OperationStatus.Done)
            {
                ProcessDecodedRune(new Rune(0xFFFD));
                i += Math.Max(consumed, 1);
                continue;
            }

            i += consumed;
            ProcessDecodedRune(rune);
        }
    }

    private void ProcessDecodedRune(Rune rune)
    {
        if (rune.Utf16SequenceLength == 2)
        {
            Span<char> chars = stackalloc char[2];
            rune.TryEncodeToUtf16(chars, out _);
            // A mark outside the BMP, such as an ideographic variation selector (U+E0100–U+E01EF) after a kanji, joins
            // the character before it as a mark inside the BMP does, and takes no cell, as DisplayWidth counts it.
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                _buffer.AppendToPreviousCell(new string(chars));
                return;
            }

            _buffer.PutSurrogatePair(chars[0], chars[1], _style);
            return;
        }

        var ch = (char)rune.Value;
        if (ch < ' ')
        {
            // SO and SI invoke G1 or G0 into GL. The in-box Windows ConPTY sends a soft font through G1 this way.
            if (ch == '\u000E')
            {
                _charsets.LockingShift(1);
                return;
            }

            if (ch == '\u000F')
            {
                _charsets.LockingShift(0);
                return;
            }
        }
        else if (ch <= '\u007F' && _charsets.MapsAscii && _charsets.TryMap(ref ch, out var glyph))
        {
            // A code with no glyph in the loaded font is blank, as on DEC terminals.
            if (glyph is null)
                _buffer.PutChar(' ', _style);
            else
                _buffer.PutSoftGlyph(ch, glyph, _style);
            return;
        }

        if (IsVariationSelector(ch))
        {
            _buffer.AppendToPreviousCell(ScreenBuffer.CharStr(ch));
            return;
        }

        if (IsZeroWidthChar(ch))
            return;

        var category = CharUnicodeInfo.GetUnicodeCategory(ch);
        if (category is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark)
        {
            _buffer.AppendToPreviousCell(ScreenBuffer.CharStr(ch));
            return;
        }

        _buffer.PutChar(ch, _style);
    }

    internal static bool IsZeroWidthChar(char ch) =>
        ch is '\u00AD' or '\u200B' or '\u200C' or '\u200D' or '\uFEFF';

    private static bool IsVariationSelector(char ch) => ch is >= '\uFE00' and <= '\uFE0F';

    private bool TryHandleEscape(ReadOnlySpan<byte> input, int index, out int endIndex)
    {
        endIndex = index;
        if (index + 1 >= input.Length)
            return false;

        switch (input[index + 1])
        {
            case (byte)'[':
                return TryHandleCsi(input, index + 2, out endIndex);
            case (byte)']':
                return TrySkipString(input, index + 2, out endIndex, out _);
            case (byte)'P':
                return TryHandleDcs(input, index + 2, out endIndex);
            case (byte)'X' or (byte)'^' or (byte)'_':
                return TrySkipString(input, index + 2, out endIndex, out _);
            case 0x1B:
                // A terminal starts again at the second ESC. A program that asks tmux to pass a sequence through
                // writes each ESC in it twice.
                endIndex = index;
                return true;
            case >= 0x20 and <= 0x2F:
                return TryHandleIntermediateEscape(input, index, out endIndex);
            case (byte)'7':
                _buffer.SaveCursor();
                _charsets.Save();
                endIndex = index + 1;
                return true;
            case (byte)'8':
                _buffer.RestoreCursor();
                _charsets.Restore();
                endIndex = index + 1;
                return true;
            case (byte)'n' or (byte)'o':
                // LS2 and LS3 invoke G2 or G3 into GL until the next shift.
                _charsets.LockingShift(input[index + 1] == (byte)'n' ? 2 : 3);
                endIndex = index + 1;
                return true;
            case (byte)'N' or (byte)'O':
                // SS2 and SS3: G2 or G3 for the next character only.
                _charsets.SingleShift(input[index + 1] == (byte)'N' ? 2 : 3);
                endIndex = index + 1;
                return true;
            case (byte)'D':
                _buffer.Index();
                endIndex = index + 1;
                return true;
            case (byte)'E':
                _buffer.NextLine();
                endIndex = index + 1;
                return true;
            case (byte)'M':
                _buffer.ReverseIndex();
                endIndex = index + 1;
                return true;
            case (byte)'c':
                _style = _buffer.DefaultStyle;
                _buffer.SetEraseBackground(_style.Background);
                _buffer.ClearDisplay(2);
                _buffer.MoveCursorTo(0, 0);
                _charsets.Reset();
                endIndex = index + 1;
                return true;
            default:
                endIndex = index + 1;
                return true;
        }
    }

    /// <summary>
    /// <c>ESC I… F</c>: intermediates 0x20–0x2F, then one final byte 0x30–0x7E. <c>ESC ( F</c> to
    /// <c>ESC / F</c> designate a character set into G0–G3, and the set's name may itself carry an
    /// intermediate, as a soft font's <c>ESC ( SP @</c> does. Other sequences of this shape are skipped.
    /// </summary>
    private bool TryHandleIntermediateEscape(ReadOnlySpan<byte> input, int index, out int endIndex)
    {
        endIndex = index;
        var i = index + 1;
        while (i < input.Length && input[i] is >= 0x20 and <= 0x2F)
            i++;
        if (i >= input.Length)
            return false;

        if (input[i] is < 0x30 or > 0x7E)
        {
            // Malformed: drop the intermediates and handle the byte after them normally.
            endIndex = i - 1;
            return true;
        }

        endIndex = i;
        var introducer = input[index + 1];
        var slot = introducer switch
        {
            (byte)'(' => 0,
            (byte)')' or (byte)'-' => 1,
            (byte)'*' or (byte)'.' => 2,
            (byte)'+' or (byte)'/' => 3,
            _ => -1,
        };
        if (slot >= 0)
            _charsets.Designate(slot, input[(index + 2)..(i + 1)], is96: introducer is (byte)'-' or (byte)'.' or (byte)'/');
        return true;
    }

    /// <summary>A DCS string. A DECDLD soft font is loaded; every other DCS is skipped as before.</summary>
    private bool TryHandleDcs(ReadOnlySpan<byte> input, int start, out int endIndex)
    {
        if (!TrySkipString(input, start, out endIndex, out var terminated))
            return false;

        // A font loads only from a string that its own end closes, BEL or ESC \, as a terminal loads it. endIndex is
        // the terminator's last byte: BEL, or the backslash of ESC \.
        if (terminated)
            _charsets.TryLoadSoftFont(input[start..(input[endIndex] == 0x07 ? endIndex : endIndex - 1)]);
        return true;
    }

    /// <summary>
    /// The body of an OSC, DCS, SOS, PM, or APC string. Besides BEL and ST (ESC \), it ends where a terminal cuts it
    /// off: at CAN or SUB, or at the ESC of another sequence, which is read next. A string that a program left open then
    /// hides the output only up to the next sequence, as in a terminal, not to the end of the recording. The cast
    /// filter (<see cref="CastOscFilter"/>) and the masker end a string at the same bytes. <paramref name="terminated"/>
    /// is true when BEL or ST ended it.
    /// </summary>
    private static bool TrySkipString(ReadOnlySpan<byte> input, int start, out int endIndex, out bool terminated, bool caretTerminator = false)
    {
        for (var i = start; i < input.Length; i++)
        {
            var b = input[i];
            if (b is 0x07 or 0x18 or 0x1A)
            {
                endIndex = i;
                terminated = b == 0x07;
                return true;
            }

            if (caretTerminator && b == (byte)'^' && i + 2 < input.Length && input[i + 1] == (byte)'[' && input[i + 2] == (byte)'\\')
            {
                endIndex = i + 2;
                terminated = true;
                return true;
            }

            if (b == 0x1B)
            {
                if (i + 1 >= input.Length)
                    break;

                // ESC \ is the string's own end. Any other ESC starts the next sequence, which is read next.
                terminated = input[i + 1] == (byte)'\\';
                endIndex = terminated ? i + 1 : i - 1;
                return true;
            }
        }

        endIndex = start;
        terminated = false;
        return false;
    }

    private bool TryHandleCsi(ReadOnlySpan<byte> input, int start, out int endIndex)
    {
        endIndex = input.Length - 1;
        char? privateMarker = null;
        var paramStart = start;
        if (start < input.Length && input[start] is (byte)'<' or (byte)'=' or (byte)'>' or (byte)'?')
        {
            privateMarker = (char)input[start];
            paramStart++;
            start++;
        }

        var i = start;
        while (i < input.Length)
        {
            var c = input[i];
            if (c is >= (byte)'@' and <= (byte)'~')
            {
                var parameterText = paramStart <= i ? input.Slice(paramStart, i - paramStart) : ReadOnlySpan<byte>.Empty;
                ApplyCsi(privateMarker, (char)c, parameterText);
                endIndex = i;
                return true;
            }

            i++;
        }

        return false;
    }

    private void ApplyCsi(char? privateMarker, char command, ReadOnlySpan<byte> parameterText)
    {
        ParseParameters(parameterText);
        var parameters = _csiParams;
        if (privateMarker == '?' && parameters.Count > 0)
        {
            if (parameters[0] == 1049 && command is 'h' or 'l')
            {
                _buffer.SetAlternateScreen(command == 'h');
                return;
            }

            if (parameters[0] == 25 && command is 'h' or 'l')
            {
                _buffer.CursorVisible = command == 'h';
                return;
            }
        }

        if (privateMarker is not null)
            return;

        switch (command)
        {
            case 'm':
                ApplySgr(parameters);
                return;
            case 'A':
                _buffer.MoveCursorBy(-Math.Max(1, GetParameter(parameters, 0, 1)), 0);
                return;
            case 'B' or 'e':
                _buffer.MoveCursorBy(Math.Max(1, GetParameter(parameters, 0, 1)), 0);
                return;
            case 'C' or 'a':
                _buffer.MoveCursorBy(0, Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'D':
                _buffer.MoveCursorBy(0, -Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'E':
                _buffer.MoveCursorBy(Math.Max(1, GetParameter(parameters, 0, 1)), 0);
                _buffer.CarriageReturn();
                return;
            case 'F':
                _buffer.MoveCursorBy(-Math.Max(1, GetParameter(parameters, 0, 1)), 0);
                _buffer.CarriageReturn();
                return;
            case 'G' or '`':
            {
                var col = Math.Max(1, GetParameter(parameters, 0, 1)) - 1;
                _buffer.MoveCursorTo(_buffer.CursorRow, col);
                return;
            }
            case 'H' or 'f':
            {
                var row = Math.Max(1, GetParameter(parameters, 0, 1)) - 1;
                var col = Math.Max(1, GetParameter(parameters, 1, 1)) - 1;
                _buffer.MoveCursorTo(row, col);
                return;
            }
            case 'd':
            {
                var row = Math.Max(1, GetParameter(parameters, 0, 1)) - 1;
                _buffer.MoveCursorTo(row, _buffer.CursorCol);
                return;
            }
            case 'J':
                _buffer.ClearDisplay(GetParameter(parameters, 0, 0));
                return;
            case 'K':
                _buffer.ClearLine(GetParameter(parameters, 0, 0));
                return;
            case 'P':
                _buffer.DeleteCharacters(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case '@':
                _buffer.InsertBlankCharacters(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'L':
                _buffer.InsertLines(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'M':
                _buffer.DeleteLines(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'S':
                _buffer.ScrollUpLines(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'T':
                _buffer.ScrollDownLines(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'r':
            {
                var top = Math.Max(1, GetParameter(parameters, 0, 1)) - 1;
                var bottom = Math.Max(1, GetParameter(parameters, 1, _buffer.Height)) - 1;
                _buffer.SetScrollRegion(top, bottom);
                return;
            }
            case 'X':
                _buffer.EraseChars(Math.Max(1, GetParameter(parameters, 0, 1)));
                return;
            case 'n':
                StatusQuery?.Invoke(GetParameter(parameters, 0, 0));
                return;
            case 's':
                _buffer.SaveCursor();
                return;
            case 'u':
                _buffer.RestoreCursor();
                return;
        }
    }

    private void ApplySgr(List<int> parameters)
    {
        if (parameters.Count == 0)
        {
            _style = _buffer.DefaultStyle;
            _buffer.SetEraseBackground(_style.Background);
            return;
        }

        for (var i = 0; i < parameters.Count; i++)
        {
            var code = GetParameter(parameters, i, 0);

            // Parameters after a colon belong to the code before them: 4:3 is a curly underline, not an underline and
            // italic, and 38:2::255:0:0 is one color. A code that takes none ignores them.
            var subCount = 0;
            while (i + 1 + subCount < parameters.Count && _csiAfterColon[i + 1 + subCount] != 0)
                subCount++;
            if (subCount > 0)
            {
                ApplySgrWithSubParameters(code, parameters, i + 1, subCount);
                i += subCount;
                continue;
            }

            if (code is 38 or 48 or 58)
            {
                // 38;5;n and 38;2;r;g;b in the older form with semicolons. The underline color (58) is not drawn, but
                // its numbers are read, so they are not taken for codes of their own.
                if (TryReadExtendedColor(parameters, ref i, out var color) && code != 58)
                    _style = code == 48 ? _style with { Background = color } : _style with { Foreground = color };
                continue;
            }

            ApplySgrCode(code);
        }

        _buffer.SetEraseBackground(_style.Background);
    }

    private void ApplySgrCode(int code)
    {
        switch (code)
        {
            case 0:
                _style = _buffer.DefaultStyle;
                break;
            case 1:
                _style = _style with { Bold = true, Faint = false };
                break;
            case 2:
                _style = _style with { Bold = false, Faint = true };
                break;
            case 3:
                _style = _style with { Italic = true };
                break;
            case 4:
            case 21:
                // 21 is a double underline, drawn single as 4:2 is. The Linux console ended bold with it once, and
                // terminal emulators do not.
                _style = _style.With(TextDecoration.Underline, true);
                break;
            case 7:
                _style = _style with { Reversed = true };
                break;
            case 8:
                _style = _style with { Concealed = true };
                break;
            case 9:
                _style = _style.With(TextDecoration.Strike, true);
                break;
            case 22:
                _style = _style with { Bold = false, Faint = false };
                break;
            case 23:
                _style = _style with { Italic = false };
                break;
            case 24:
                _style = _style.With(TextDecoration.Underline, false);
                break;
            case 27:
                _style = _style with { Reversed = false };
                break;
            case 28:
                _style = _style with { Concealed = false };
                break;
            case 29:
                _style = _style.With(TextDecoration.Strike, false);
                break;
            case 39:
                _style = _style with { Foreground = _buffer.DefaultStyle.Foreground };
                break;
            case 49:
                _style = _style with { Background = _buffer.DefaultStyle.Background };
                break;
            case 53:
                _style = _style.With(TextDecoration.Overline, true);
                break;
            case 55:
                _style = _style.With(TextDecoration.Overline, false);
                break;
            default:
                if (code is >= 30 and <= 37)
                    _style = _style with { Foreground = _theme.AnsiPalette[code - 30] };
                else if (code is >= 40 and <= 47)
                    _style = _style with { Background = _theme.AnsiPalette[code - 40] };
                else if (code is >= 90 and <= 97)
                    _style = _style with { Foreground = _theme.AnsiPalette[8 + (code - 90)] };
                else if (code is >= 100 and <= 107)
                    _style = _style with { Background = _theme.AnsiPalette[8 + (code - 100)] };
                break;
        }
    }

    /// <summary>
    /// A code with parameters after colons (ITU T.416). 4:0 ends the underline and 4:1 to 4:5 start one (double, curly,
    /// dotted, and dashed draw as single). 38 and 48 take 5:n or 2:r:g:b, and before r a color space that may be empty:
    /// 2::r:g:b or 2:0:r:g:b. 58, the underline color, is not drawn.
    /// </summary>
    private void ApplySgrWithSubParameters(int code, List<int> parameters, int first, int count)
    {
        switch (code)
        {
            case 4:
                _style = _style.With(TextDecoration.Underline, GetParameter(parameters, first, 1) != 0);
                return;
            case 38 or 48:
            {
                string? color = null;
                var mode = GetParameter(parameters, first, 0);
                if (mode == 5 && count >= 2)
                    color = FromAnsi256(GetParameter(parameters, first + 1, 0));
                else if (mode == 2 && count >= 4)
                    color = Rgb(parameters, first + (count >= 5 ? 2 : 1));
                if (color is not null)
                    _style = code == 48 ? _style with { Background = color } : _style with { Foreground = color };
                return;
            }
            case 58:
                return;
            default:
                ApplySgrCode(code);
                return;
        }
    }

    /// <summary>
    /// The color of 38, 48, or 58 in the form with semicolons at <paramref name="index"/>: 5;n or 2;r;g;b, where an empty
    /// parameter before r is a color space. <paramref name="index"/> moves to the last parameter read.
    /// </summary>
    private bool TryReadExtendedColor(List<int> parameters, ref int index, out string color)
    {
        color = "";
        if (index + 1 >= parameters.Count)
            return false;

        var mode = GetParameter(parameters, index + 1, 0);
        if (mode == 5 && index + 2 < parameters.Count)
        {
            color = FromAnsi256(GetParameter(parameters, index + 2, 0));
            index += 2;
            return true;
        }

        if (mode == 2)
        {
            var rgbStart = index + 2;
            if (rgbStart < parameters.Count && parameters[rgbStart] == MissingParameter)
                rgbStart++;

            if (rgbStart + 2 >= parameters.Count)
                return false;

            color = Rgb(parameters, rgbStart);
            index = rgbStart + 2;
            return true;
        }

        return false;
    }

    private static string Rgb(List<int> parameters, int first)
    {
        var r = Clamp(GetParameter(parameters, first, 0), 0, 255);
        var g = Clamp(GetParameter(parameters, first + 1, 0), 0, 255);
        var b = Clamp(GetParameter(parameters, first + 2, 0), 0, 255);
        return string.Create(CultureInfo.InvariantCulture, $"#{r:X2}{g:X2}{b:X2}");
    }

    // Colors 16-255 are the same in every theme, so each one's "#rrggbb" text is made once. A program that draws in 256
    // colors, such as nyancat, sets one in most of its sequences. Two threads may both make one: they make the same text.
    private static readonly string?[] s_ansi256 = new string?[256];

    private string FromAnsi256(int index)
    {
        index = Clamp(index, 0, 255);
        return index < 16 ? _theme.AnsiPalette[index] : s_ansi256[index] ??= Ansi256Color(index);
    }

    private static string Ansi256Color(int index)
    {
        if (index >= 232)
        {
            var gray = Clamp(8 + ((index - 232) * 10), 0, 255);
            return string.Create(CultureInfo.InvariantCulture, $"#{gray:X2}{gray:X2}{gray:X2}");
        }

        var cube = index - 16;
        var r = cube / 36;
        var g = (cube % 36) / 6;
        var b = cube % 6;
        var rgbR = r == 0 ? 0 : 55 + r * 40;
        var rgbG = g == 0 ? 0 : 55 + g * 40;
        var rgbB = b == 0 ? 0 : 55 + b * 40;
        return string.Create(CultureInfo.InvariantCulture, $"#{rgbR:X2}{rgbG:X2}{rgbB:X2}");
    }

    private void ParseParameters(ReadOnlySpan<byte> parameterText)
    {
        _csiParams.Clear();
        _csiAfterColon.Clear();
        if (parameterText.IsEmpty)
            return;

        var i = 0;
        var afterColon = 0;
        while (i <= parameterText.Length)
        {
            var start = i;
            while (i < parameterText.Length && parameterText[i] is not (byte)';' and not (byte)':')
                i++;

            var part = TrimAsciiWhitespace(parameterText[start..i]);
            if (part.IsEmpty)
                _csiParams.Add(MissingParameter);
            else if (Utf8Parser.TryParse(part, out int value, out _))
                _csiParams.Add(value);
            else
                _csiParams.Add(MissingParameter);
            _csiAfterColon.Add(afterColon);

            if (i >= parameterText.Length)
                break;

            afterColon = parameterText[i] == (byte)':' ? 1 : 0;
            i++;
        }
    }

    private static ReadOnlySpan<byte> TrimAsciiWhitespace(ReadOnlySpan<byte> bytes)
    {
        var start = 0;
        while (start < bytes.Length && IsAsciiWhitespaceByte(bytes[start]))
            start++;

        var end = bytes.Length;
        while (end > start && IsAsciiWhitespaceByte(bytes[end - 1]))
            end--;

        return bytes[start..end];
    }

    private static bool IsAsciiWhitespaceByte(byte b) =>
        b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    private static int GetParameter(List<int> parameters, int index, int defaultValue)
    {
        if ((uint)index >= (uint)parameters.Count)
            return defaultValue;

        var parameter = parameters[index];
        return parameter == MissingParameter ? defaultValue : parameter;
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}

/// <summary>
/// Character sets G0–G3, the shifts that invoke them into GL, and DECDLD soft fonts. DEC line drawing and soft fonts
/// change what is drawn: any other set draws as ASCII.
/// <list type="bullet">
/// <item>A designation names a set: <c>ESC ( B</c> is ASCII into G0, <c>ESC ) @</c> is the set named
/// <c>@</c> into G1. A soft font is used wherever a designation names it, before or after it loads.</item>
/// <item>DEC line drawing is the set named <c>0</c>, which curses programs draw their boxes with: <c>ESC ( 0</c> and
/// <c>ESC ( B</c> around them, or <c>ESC ) 0</c> once and SO and SI around them. A soft font of that name replaces it.</item>
/// <item>The in-box Windows ConPTY renames a soft font to <c>@</c>, designates it into G1, and wraps
/// each run of its characters in SO/SI. A program on Unix designates it into G0 under its own name,
/// for example <c>ESC ( SP @</c>. Both reach the same cells.</item>
/// <item>DECSC and DECRC save and restore the designations and the GL shift, as DEC terminals do.
/// RIS resets them and drops every soft font.</item>
/// </list>
/// </summary>
internal sealed class CharsetState
{
    private const int MaxParameterValue = 100_000;
    private static readonly Charset Ascii = new("B", false);
    private static readonly Charset LineDrawing = new("0", false);

    // What DEC line drawing draws for 0x5F–0x7E. The other codes are ASCII.
    private const string LineDrawingChars = " ◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·";

    private readonly Charset[] _sets = [Ascii, Ascii, Ascii, Ascii];

    /// <summary>The loaded soft font each of G0–G3 names, or null, kept current so printing needs no lookup.</summary>
    private readonly SoftGlyph?[]?[] _active = new SoftGlyph?[]?[4];

    /// <summary>Whether each of G0–G3 is DEC line drawing, kept current as <see cref="_active"/> is.</summary>
    private readonly bool[] _drawsLines = new bool[4];
    private Dictionary<Charset, SoftGlyph?[]>? _fonts;
    private (Charset[] Sets, int Gl)? _saved;
    private int _gl;
    private int _singleShift = -1;

    /// <summary>A set by its designator bytes (<c>B</c>, <c>0</c>, <c> @</c>) and size: 94 or 96 characters.</summary>
    private readonly record struct Charset(string Name, bool Is96);

    /// <summary>
    /// Whether printable ASCII may draw something else. False until a soft font or line drawing is in GL or a single shift
    /// is pending.
    /// </summary>
    internal bool MapsAscii => _singleShift >= 0 || _active[_gl] is not null || _drawsLines[_gl];

    /// <summary>What DEC line drawing draws for <paramref name="ch"/>.</summary>
    internal static char DrawLine(char ch) => ch is >= '_' and <= '~' ? LineDrawingChars[ch - '_'] : ch;

    /// <summary>
    /// Maps <paramref name="ch"/> (0x20–0x7F) through the set in GL, or the single-shifted set. True when that
    /// set is a soft font: <paramref name="glyph"/> is then the glyph, or null for a code the font does not define.
    /// A 94-character set keeps space and DEL as they are. False otherwise, with <paramref name="ch"/> what line drawing
    /// draws when that is the set.
    /// </summary>
    internal bool TryMap(ref char ch, out SoftGlyph? glyph)
    {
        glyph = null;
        var set = _gl;
        if (_singleShift >= 0)
        {
            set = _singleShift;
            _singleShift = -1;
        }

        if (_drawsLines[set])
        {
            ch = DrawLine(ch);
            return false;
        }

        if (_active[set] is not { } font || (!_sets[set].Is96 && ch is ' ' or '\u007F'))
            return false;

        glyph = font[ch - 0x20];
        return true;
    }

    internal void Designate(int slot, ReadOnlySpan<byte> name, bool is96)
    {
        _sets[slot] = new Charset(NameOf(name), is96);
        Activate(slot);
    }

    internal void LockingShift(int slot) => _gl = slot;

    /// <summary>
    /// The designation of the set in GL, which plain text draws with, such as <c>B</c> (ASCII), <c>0</c>, or <c> @</c>,
    /// after <c>96:</c> for a 96-character set. G1 holding ASCII in GL draws as G0 holding it does.
    /// </summary>
    internal string InGl => _sets[_gl].Is96 ? "96:" + _sets[_gl].Name : _sets[_gl].Name;

    internal void SingleShift(int slot) => _singleShift = slot;

    internal void Save() => _saved = ((Charset[])_sets.Clone(), _gl);

    /// <summary>Restores what <see cref="Save"/> kept, or the defaults when nothing was saved.</summary>
    internal void Restore()
    {
        if (_saved is { } saved)
        {
            saved.Sets.CopyTo(_sets, 0);
            _gl = saved.Gl;
        }
        else
        {
            Array.Fill(_sets, Ascii);
            _gl = 0;
        }

        _singleShift = -1;
        Refresh();
    }

    internal void Reset()
    {
        Array.Fill(_sets, Ascii);
        _gl = 0;
        _singleShift = -1;
        _saved = null;
        _fonts = null;
        Refresh();
    }

    /// <summary>
    /// Loads a DECDLD soft font from a DCS body, the bytes between <c>ESC P</c> and the terminator:
    /// <c>Pfn;Pcn;Pe;Pcmw;Pss;Pt;Pcmh;Pcss { Dscs glyph;glyph;…</c>. Any other DCS (Sixel, DECRQSS,
    /// tmux passthrough) has something other than digits and <c>;</c> before its first <c>{</c>, and is left alone.
    /// <list type="bullet">
    /// <item>Glyphs load from code 0x20 + Pcn (0x21 at the lowest for a 94-character set, Pcss 0) up to the
    /// end of the set. A glyph with no pixels leaves its code undefined, which draws blank.</item>
    /// <item>Each glyph is sixel bands separated by <c>/</c>. A sixel character (0x3F–0x7E) holds six
    /// vertical pixels of one column, top pixel in bit 0.</item>
    /// <item>The matrix is Pcmw × Pcmh pixels (Pcmw 2–4 are the VT220 widths 5–7). A size given as 0 is
    /// taken from the data: its widest glyph, and six rows per band. Renderers scale the matrix to the cell.</item>
    /// <item>Pe 0 replaces the font of this name, 1 replaces only the codes loaded, 2 drops every soft font first.
    /// Cells already on screen keep the glyphs they were written with.</item>
    /// </list>
    /// </summary>
    internal void TryLoadSoftFont(ReadOnlySpan<byte> body)
    {
        var brace = body.IndexOf((byte)'{');
        if (brace < 0)
            return;

        // Pfn, Pcn, Pe, Pcmw, Pss, Pt, Pcmh, Pcss. -1 is a parameter left out.
        Span<int> p = stackalloc int[8];
        p.Fill(-1);
        var index = 0;
        foreach (var b in body[..brace])
        {
            if (b is >= (byte)'0' and <= (byte)'9')
            {
                if (index < p.Length)
                    p[index] = Math.Min(Math.Max(p[index], 0) * 10 + (b - '0'), MaxParameterValue);
            }
            else if (b == (byte)';')
            {
                index++;
            }
            else
            {
                return;
            }
        }

        var rest = body[(brace + 1)..];
        var nameEnd = 0;
        while (nameEnd < rest.Length && rest[nameEnd] is >= 0x20 and <= 0x2F)
            nameEnd++;
        if (nameEnd >= rest.Length || rest[nameEnd] is < 0x30 or > 0x7E)
            return;

        var is96 = p[7] == 1;
        var charset = new Charset(NameOf(rest[..(nameEnd + 1)]), is96);
        var glyphs = DecodeGlyphs(rest[(nameEnd + 1)..], out var columns, out var bands);

        var width = p[3] switch
        {
            2 => 5,
            3 => 6,
            4 => 7,
            >= 5 => Math.Min(p[3], SoftGlyph.MaxWidth),
            _ => Math.Max(1, columns),
        };
        var height = p[6] >= 1 ? Math.Min(p[6], SoftGlyph.MaxHeight) : Math.Clamp(bands * 6, 1, SoftGlyph.MaxHeight);

        _fonts ??= [];
        if (p[2] == 2)
            _fonts.Clear();
        if (p[2] != 1 || !_fonts.TryGetValue(charset, out var font))
            font = new SoftGlyph?[96];

        var code = 0x20 + Math.Max(p[1], 0);
        if (!is96 && code == 0x20)
            code = 0x21;
        var last = is96 ? 0x7F : 0x7E;
        foreach (var rows in glyphs)
        {
            if (code > last)
                break;
            font[code - 0x20] = rows is null ? null : SoftGlyph.Intern(width, height, rows);
            code++;
        }

        _fonts[charset] = font;
        Refresh();
    }

    /// <summary>
    /// Sixel data to bitmaps, one per glyph (null when it has no pixels), with the widest glyph's
    /// column count and the largest band count. Pixels beyond the kept matrix size are dropped.
    /// </summary>
    private static List<ulong[]?> DecodeGlyphs(ReadOnlySpan<byte> data, out int columns, out int bands)
    {
        var glyphs = new List<ulong[]?>();
        columns = 0;
        bands = 0;
        ulong[]? rows = null;
        var x = 0;
        var band = 0;
        for (var i = 0; i <= data.Length; i++)
        {
            var b = i < data.Length ? data[i] : (byte)';';
            if (b == (byte)';')
            {
                glyphs.Add(rows);
                rows = null;
                x = 0;
                band = 0;
                continue;
            }

            if (b == (byte)'/')
            {
                band++;
                x = 0;
                continue;
            }

            if (b is < 0x3F or > 0x7E)
                continue;

            var bits = b - 0x3F;
            for (var k = 0; k < 6 && bits != 0; k++)
            {
                var y = band * 6 + k;
                if ((bits & (1 << k)) != 0 && x < SoftGlyph.MaxWidth && y < SoftGlyph.MaxHeight)
                {
                    rows ??= new ulong[SoftGlyph.MaxHeight];
                    rows[y] |= 1UL << x;
                }
            }

            x++;
            columns = Math.Max(columns, x);
            bands = Math.Max(bands, band + 1);
        }

        return glyphs;
    }

    private void Refresh()
    {
        for (var slot = 0; slot < _sets.Length; slot++)
            Activate(slot);
    }

    private void Activate(int slot)
    {
        _active[slot] = _fonts?.GetValueOrDefault(_sets[slot]);
        _drawsLines[slot] = _active[slot] is null && _sets[slot] == LineDrawing;
    }

    private static string NameOf(ReadOnlySpan<byte> name) =>
        name.Length == 1 ? ScreenBuffer.CharStr((char)name[0]) : Encoding.ASCII.GetString(name);
}

internal enum CastEventKind
{
    Output,
    Resize,
    Marker,
}

internal readonly record struct CastEvent(
    double Time,
    CastEventKind Kind,
    string Data,
    int ResizeWidth = 0,
    int ResizeHeight = 0,
    ReadOnlyMemory<byte> Utf8Output = default)
{
    internal bool HasUtf8Output => !Utf8Output.IsEmpty;

    internal static CastEvent Output(double time, string data) => new(time, CastEventKind.Output, data);

    internal static CastEvent OutputUtf8(double time, ReadOnlyMemory<byte> data) =>
        new(time, CastEventKind.Output, "", Utf8Output: data);

    internal static CastEvent Resize(double time, int width, int height) =>
        new(time, CastEventKind.Resize, $"{width}x{height}", width, height);

    internal static CastEvent Marker(double time, string label) => new(time, CastEventKind.Marker, label);
}

/// <summary>
/// Where escape sequences start and end in output text, read as SecretMasker reads a stream: a control string ends at
/// the earliest byte where the cast filter, the SVG renderer, or the terminal that plays the cast ends it. Code that
/// writes a color into output after masking keeps it out of a sequence: a color inside one would end it early and
/// show text that the masker skipped.
/// </summary>
internal static class EscapeSequences
{
    /// <summary>
    /// For each place in <paramref name="text"/>, and the place after it, whether it falls after a sequence's ESC and
    /// before its end.
    /// </summary>
    internal static bool[] Inside(string text)
    {
        var inside = new bool[text.Length + 1];
        for (var i = text.IndexOf('\u001b'); i >= 0 && i < text.Length; i = text.IndexOf('\u001b', i))
        {
            var end = End(text, i);
            for (var k = i + 1; k < end; k++)
                inside[k] = true;
            i = end;
        }

        return inside;
    }

    /// <summary>Where the sequence whose ESC is at <paramref name="i"/> ends, or the end of the text when nothing ends it.</summary>
    internal static int End(string text, int i)
    {
        if (i + 1 >= text.Length)
            return text.Length;

        var kind = text[i + 1];
        var j = i + 2;
        switch (kind)
        {
            case '\u001b':
                return i + 1;
            case '[':
                while (j < text.Length && text[j] is >= ' ' and <= '?')
                    j++;
                return j >= text.Length ? text.Length : text[j] == '\u001b' ? j : j + 1;
            case ']' or 'P' or 'X' or '^' or '_':
                // An OSC that the cast drops ends where the cast filter ends it, which is not at a C1 control.
                var kept = kind != ']' || KeepsOsc(text, j);
                for (; j < text.Length; j++)
                {
                    var c = text[j];
                    if (c is '\u0007' or '\u0018' or '\u001a')
                        return j + 1;
                    if (c == '\u001b')
                        return j + 1 < text.Length && text[j + 1] == '\\' ? j + 2 : j;
                    if (kept && c is >= '\u0080' and <= '\u009f')
                        return c == '\u009c' ? j + 1 : j;
                }

                return text.Length;
            case >= ' ' and <= '/':
                j = i + 1;
                while (j < text.Length && text[j] is >= ' ' and <= '/')
                    j++;
                return j < text.Length && text[j] == '\u001b' ? j : Math.Min(j + 1, text.Length);
            default:
                return i + 2;
        }
    }

    private static bool KeepsOsc(string text, int start)
    {
        var code = 0;
        var digits = 0;
        while (digits < CastOscFilter.MaxCodeDigits && start + digits < text.Length && text[start + digits] is >= '0' and <= '9')
            code = code * 10 + (text[start + digits++] - '0');
        return digits > 0 && CastOscFilter.IsColorCode(code);
    }
}

/// <summary>
/// Removes OSC sequences that a recording never shows but that can carry local paths, host names, or
/// other private text: window titles (OSC 0/1/2), which ConPTY sets to the started shell's full path and
/// vim to the edited file's folder, the working directory (OSC 7, ConEmu OSC 9;9), shell integration
/// marks (OSC 133, 633), hyperlink targets (OSC 8, whose link text stays), the clipboard (OSC 52), and
/// every other OSC. Color changes (OSC 4, 5, 10–19, 104, 105, 110–119) are kept. No renderer of
/// scenetake draws an OSC, so the SVG and mp4 do not change.
/// </summary>
/// <remarks>
/// The output events are one terminal stream, and a PTY read can end inside a sequence, so the scan
/// carries its state from one event to the next. Only 7-bit sequences are recognized: ESC ] starts one,
/// and BEL, CAN, SUB, ESC \, or the ESC of another sequence ends it. SecretMasker, which skips a removed
/// OSC, OscMasker, which hides one in the outputs file, and EscapeSequences, which keeps highlight colors out
/// of one, end it at the same byte, so they change together.
/// </remarks>
internal static class CastOscFilter
{
    private enum State
    {
        Ground,
        Escape,     // ESC seen; held until the next byte says whether an OSC starts.
        Code,       // ESC ] and digits so far; held until the code decides keep or drop.
        Keep,
        KeepEscape, // ESC inside a kept OSC; held until the next byte.
        Drop,
        DropEscape, // ESC inside a dropped OSC.
    }

    // An OSC code is decided on its first digits, so a long run of digits is not held. Color codes have three at most.
    internal const int MaxCodeDigits = 6;

    internal static List<CastEvent> RemovePrivateSequences(List<CastEvent> events) => RemovePrivateSequences(events, null);

    /// <summary>
    /// <see cref="RemovePrivateSequences(List{CastEvent})"/>, which drops an event that held nothing else.
    /// <paramref name="indexMap"/>, when given, has one more entry than <paramref name="events"/>, and receives for each
    /// event the index in the result where it, or the event after it, went, and the result's count at the end.
    /// </summary>
    internal static List<CastEvent> RemovePrivateSequences(List<CastEvent> events, int[]? indexMap) =>
        RemovePrivateSequences(events, indexMap, keepEmptyLast: true);

    /// <summary>
    /// Filters one step's output, the events from <paramref name="first"/> on, as soon as it is composed. What follows
    /// is then laid out on what the cast shows, and a sequence the step leaves open ends with the step, so it cannot
    /// swallow the next step's text.
    /// </summary>
    internal static void RemovePrivateSequencesFrom(List<CastEvent> events, int first)
    {
        var count = events.Count - first;
        if (count == 0)
            return;

        var filtered = RemovePrivateSequences(events.GetRange(first, count), null, keepEmptyLast: false);
        // An ESC left at the end starts nothing, and the filter of the whole cast would carry it into the next event.
        while (filtered.Count > 0 && filtered[^1] is { Kind: CastEventKind.Output } last && EndsWithEscape(last))
        {
            filtered.RemoveAt(filtered.Count - 1);
            var kept = last.HasUtf8Output ? CastEvent.OutputUtf8(last.Time, last.Utf8Output.Span[..^1].ToArray()) : CastEvent.Output(last.Time, last.Data[..^1]);
            if (kept.HasUtf8Output ? !kept.Utf8Output.IsEmpty : kept.Data.Length > 0)
                filtered.Add(kept);
        }

        events.RemoveRange(first, count);
        events.AddRange(filtered);
    }

    /// <summary>The OSC filter over one text that stands alone, such as a prompt the shell drew. What it leaves open shows nothing, and is dropped.</summary>
    internal static string RemovePrivateSequences(string text)
    {
        if (!text.Contains("\u001b]", StringComparison.Ordinal) && !text.EndsWith('\u001b'))
            return text;

        var state = State.Ground;
        var output = new ArrayBufferWriter<byte>();
        Scan(Encoding.UTF8.GetBytes(text), ref state, new List<byte>(16), output);
        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    private static bool EndsWithEscape(CastEvent ev) =>
        ev.HasUtf8Output ? !ev.Utf8Output.IsEmpty && ev.Utf8Output.Span[^1] == 0x1B : ev.Data.EndsWith('\u001b');

    private static List<CastEvent> RemovePrivateSequences(List<CastEvent> events, int[]? indexMap, bool keepEmptyLast)
    {
        var state = State.Ground;
        var pending = new List<byte>(16);
        var output = new ArrayBufferWriter<byte>();
        var result = new List<CastEvent>(events.Count);
        for (var index = 0; index < events.Count; index++)
        {
            if (indexMap is not null)
                indexMap[index] = result.Count;
            var ev = events[index];
            if (ev.Kind != CastEventKind.Output)
            {
                result.Add(ev);
                continue;
            }

            // Most events hold no OSC: keep them as they are, without encoding typed characters.
            if (state == State.Ground && !MayHoldOsc(ev))
            {
                result.Add(ev);
                continue;
            }

            ReadOnlySpan<byte> input = ev.HasUtf8Output ? ev.Utf8Output.Span : Encoding.UTF8.GetBytes(ev.Data);
            output.Clear();
            Scan(input, ref state, pending, output);
            if (output.WrittenSpan.SequenceEqual(input))
            {
                result.Add(ev);
            }
            else if (output.WrittenCount > 0)
            {
                result.Add(CastEvent.OutputUtf8(ev.Time, output.WrittenSpan.ToArray()));
            }
            else if (keepEmptyLast && index == events.Count - 1)
            {
                // The last event sets the recording's length, so it stays, empty.
                result.Add(CastEvent.Output(ev.Time, ""));
            }
        }

        // An ESC or an OSC still open when the recording ends shows nothing, so it is dropped.
        if (indexMap is not null)
            indexMap[events.Count] = result.Count;
        return result;
    }

    /// <summary>Whether the event holds ESC ], or ends with an ESC that the next event may continue.</summary>
    private static bool MayHoldOsc(CastEvent ev)
    {
        if (ev.HasUtf8Output)
        {
            var bytes = ev.Utf8Output.Span;
            return bytes.IndexOf("\u001b]"u8) >= 0 || bytes[^1] == 0x1B;
        }

        return ev.Data.Contains("\u001b]", StringComparison.Ordinal) || ev.Data.EndsWith('\u001b');
    }

    private static void Scan(ReadOnlySpan<byte> input, ref State state, List<byte> pending, ArrayBufferWriter<byte> output)
    {
        for (var i = 0; i < input.Length; i++)
        {
            var b = input[i];
            switch (state)
            {
                case State.Ground:
                    if (b == 0x1B)
                    {
                        pending.Add(b);
                        state = State.Escape;
                    }
                    else
                    {
                        Write(output, b);
                    }

                    break;

                case State.Escape:
                    if (b == (byte)']')
                    {
                        pending.Add(b);
                        state = State.Code;
                    }
                    else
                    {
                        Flush(pending, output);
                        state = State.Ground;
                        i--; // b may start another escape.
                    }

                    break;

                case State.Code:
                    if (b is >= (byte)'0' and <= (byte)'9' && pending.Count < 2 + MaxCodeDigits)
                    {
                        pending.Add(b);
                        break;
                    }

                    if (IsKept(pending))
                    {
                        Flush(pending, output);
                        state = State.Keep;
                    }
                    else
                    {
                        pending.Clear();
                        state = State.Drop;
                    }

                    i--; // b belongs to the OSC body or ends it.
                    break;

                case State.Keep:
                    if (b == 0x1B)
                    {
                        pending.Add(b);
                        state = State.KeepEscape;
                    }
                    else
                    {
                        Write(output, b);
                        if (b is 0x07 or 0x18 or 0x1A)
                            state = State.Ground;
                    }

                    break;

                case State.KeepEscape:
                    if (b == (byte)'\\')
                    {
                        Flush(pending, output);
                        Write(output, b);
                        state = State.Ground;
                    }
                    else
                    {
                        // ESC ends the OSC and starts another sequence; the held ESC is decided as such.
                        state = State.Escape;
                        i--;
                    }

                    break;

                case State.Drop:
                    if (b == 0x1B)
                        state = State.DropEscape;
                    else if (b is 0x07 or 0x18 or 0x1A)
                        state = State.Ground;
                    break;

                case State.DropEscape:
                    if (b == (byte)'\\')
                    {
                        state = State.Ground;
                    }
                    else
                    {
                        pending.Add(0x1B);
                        state = State.Escape;
                        i--;
                    }

                    break;
            }
        }
    }

    /// <summary>Whether the held ESC ] and digits name a color OSC, which is kept.</summary>
    private static bool IsKept(List<byte> pending) => KeepsOsc(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pending)[2..]);

    /// <summary>
    /// Whether the filter keeps an OSC whose bytes after ESC ] are <paramref name="body"/>: its code, the first digits
    /// up to <see cref="MaxCodeDigits"/>, names a color change.
    /// </summary>
    internal static bool KeepsOsc(ReadOnlySpan<byte> body)
    {
        var code = 0;
        var digits = 0;
        while (digits < MaxCodeDigits && digits < body.Length && body[digits] is >= (byte)'0' and <= (byte)'9')
            code = code * 10 + (body[digits++] - '0');
        return digits > 0 && IsColorCode(code);
    }

    /// <summary>Whether an OSC with this number changes a color, which the filter keeps.</summary>
    internal static bool IsColorCode(int code) =>
        code is 4 or 5 or (>= 10 and <= 19) or 104 or 105 or (>= 110 and <= 119);

    private static void Write(ArrayBufferWriter<byte> output, byte b)
    {
        output.GetSpan(1)[0] = b;
        output.Advance(1);
    }

    private static void Flush(List<byte> pending, ArrayBufferWriter<byte> output)
    {
        foreach (var b in pending)
            Write(output, b);
        pending.Clear();
    }
}

/// <summary>
/// Plays a recording's events, as they are added, on a screen of the recording's size and reports where the
/// cursor is. A Windows PTY step starts ConPTY at that position: ConPTY otherwise assumes an empty screen with
/// its cursor on row 1 and redraws a line (`\r` in a progress bar) with a cursor address for that row, which
/// lands on the recording's row 1 over earlier output.
/// </summary>
internal sealed class CastCursorTracker
{
    private readonly ScreenBuffer _buffer;
    private readonly AnsiParser _parser;
    private int _next;

    internal CastCursorTracker(int width, int height)
    {
        var theme = TerminalTheme.ForMeasuring();
        _buffer = new ScreenBuffer(width, height, theme);
        _parser = new AnsiParser(_buffer, theme);
    }

    /// <summary>
    /// Plays the events added since the last call and returns the cursor as a 1-based row and column, the form
    /// of a cursor position report (<c>ESC[row;columnR</c>).
    /// </summary>
    internal (int Row, int Column) Advance(IReadOnlyList<CastEvent> events) => Advance(events, events.Count);

    /// <summary>Plays the events before index <paramref name="end"/> that have not been played yet.</summary>
    internal (int Row, int Column) Advance(IReadOnlyList<CastEvent> events, int end)
    {
        for (; _next < end; _next++)
        {
            TerminalReplay.Apply(_buffer, _parser, events[_next]);
        }

        return (_buffer.CursorRow + 1, _buffer.CursorCol + 1);
    }
}

internal static class CastEventLayout
{
    internal static string NameCommentPrefixForLastEvent(IReadOnlyList<CastEvent> events)
    {
        if (events.Count == 0)
            return "";

        var last = events[^1];
        if (last.Kind != CastEventKind.Output)
            return "\r\n";

        const int suffixLimit = 4096;
        var suffixParts = new List<string>();
        var suffixLength = 0;
        for (var i = events.Count - 1; i >= 0 && events[i].Kind == CastEventKind.Output && suffixLength < suffixLimit; i--)
        {
            var output = events[i].HasUtf8Output
                ? Encoding.UTF8.GetString(events[i].Utf8Output.Span)
                : events[i].Data;
            if (output.Length == 0)
                continue;

            var remaining = suffixLimit - suffixLength;
            if (output.Length > remaining)
            {
                suffixParts.Add(output[^remaining..]);
                suffixLength = suffixLimit;
                break;
            }

            suffixParts.Add(output);
            suffixLength += output.Length;
        }

        if (suffixParts.Count == 0)
            return "";

        suffixParts.Reverse();
        return VisualOutputEndsWithNewline(string.Concat(suffixParts), startsMidway: suffixLength >= suffixLimit) ? "" : "\r\n";
    }

    static bool VisualOutputEndsWithNewline(string output, bool startsMidway)
    {
        var endsWithNewline = false;
        // Leaving the alternate screen (CSI ? 1049 l) shows the main screen again with its cursor where it was, so
        // what a TUI such as less drew last does not count. The main screen is as the text before the switch left
        // it. A switch back whose switch to the alternate screen is before the text read here finds the line
        // ended by the Enter that started the program.
        bool? mainScreenEndsWithNewline = null;
        for (var i = 0; i < output.Length;)
        {
            var ch = output[i];
            if (ch == '\u001b')
            {
                var end = SkipAnsiEscape(output, i);
                switch (AlternateScreenSwitch(output.AsSpan(i, end - i)))
                {
                    case true:
                        mainScreenEndsWithNewline ??= endsWithNewline;
                        break;
                    case false when mainScreenEndsWithNewline is { } main:
                        endsWithNewline = main;
                        mainScreenEndsWithNewline = null;
                        break;
                    case false when startsMidway:
                        endsWithNewline = true;
                        break;
                }

                i = end;
                continue;
            }

            if (ch == '\n')
            {
                endsWithNewline = true;
                i++;
                continue;
            }

            if (char.IsControl(ch))
            {
                i++;
                continue;
            }

            endsWithNewline = false;
            i += char.IsHighSurrogate(ch) && i + 1 < output.Length && char.IsLowSurrogate(output[i + 1]) ? 2 : 1;
        }

        return endsWithNewline;
    }

    /// <summary>
    /// true for a switch to the alternate screen that saves the cursor (CSI ? 1049 h, also among other modes),
    /// false for the switch back (CSI ? 1049 l), null for any other sequence.
    /// </summary>
    static bool? AlternateScreenSwitch(ReadOnlySpan<char> sequence)
    {
        if (sequence.Length < 5 || sequence[1] != '[' || sequence[2] != '?')
            return null;

        var final = sequence[^1];
        if (final is not ('h' or 'l'))
            return null;

        var parameters = sequence[3..^1];
        while (parameters.Length > 0)
        {
            var separator = parameters.IndexOf(';');
            if ((separator < 0 ? parameters : parameters[..separator]) is "1049")
                return final == 'h';
            parameters = separator < 0 ? default : parameters[(separator + 1)..];
        }

        return null;
    }

    static int SkipAnsiEscape(string output, int index)
    {
        if (index + 1 >= output.Length)
            return output.Length;

        var introducer = output[index + 1];
        if (introducer == '[')
            return SkipAnsiFinalByteSequence(output, index + 2);
        if (introducer == ']')
            return SkipAnsiStringSequence(output, index + 2);
        if (introducer is 'P' or '^' or '_')
            return SkipAnsiStringSequence(output, index + 2);
        if (introducer is >= ' ' and <= '/')
        {
            // Intermediates, then the final byte: ESC ( B, and a soft font's ESC ( SP @.
            var i = index + 1;
            while (i < output.Length && output[i] is >= ' ' and <= '/')
                i++;
            return Math.Min(i + 1, output.Length);
        }

        return Math.Min(index + 2, output.Length);
    }

    static int SkipAnsiFinalByteSequence(string output, int index)
    {
        while (index < output.Length)
        {
            var ch = output[index++];
            if (ch >= '@' && ch <= '~')
                break;
        }

        return index;
    }

    static int SkipAnsiStringSequence(string output, int index)
    {
        while (index < output.Length)
        {
            var ch = output[index++];
            if (ch == '\a')
                break;
            if (ch == '\u001b' && index < output.Length && output[index] == '\\')
            {
                index++;
                break;
            }
        }

        return index;
    }
}

/// <summary>
/// One changed screen state on the replay timeline. Holds no screen contents, because keeping every
/// screen grows with events × screen size. <see cref="EventIndex"/> names the event after which it is
/// shown, and <see cref="TerminalReplay.ReplaySelected"/> replays up to it to draw the screen.
/// </summary>
internal sealed class ReplayFrame(double time, int viewportWidth, int viewportHeight, ulong signature, bool isBlank, int eventIndex)
{
    internal double Time { get; } = time;
    internal int ViewportWidth { get; } = viewportWidth;
    internal int ViewportHeight { get; } = viewportHeight;
    internal ulong Signature { get; } = signature;
    internal bool IsBlank { get; } = isBlank;

    /// <summary>The event after which this screen state is shown: -1 before any event, <c>events.Count</c> after all of them.</summary>
    internal int EventIndex { get; } = eventIndex;

    internal ReplayFrame WithTime(double time) =>
        new(time, ViewportWidth, ViewportHeight, Signature, IsBlank, EventIndex);
}

/// <summary>
/// The part of the terminal that a render draws: <see cref="Width"/> × <see cref="Height"/> cells from column
/// <see cref="Left"/> and row <see cref="Top"/>. Without crop and fit it is the whole canvas: the terminal, or the
/// largest size its resize events reach (<see cref="TerminalReplay.ResolveCanvasSize"/>).
/// </summary>
internal readonly struct CanvasWindow(int left, int top, int width, int height)
{
    internal int Left { get; } = left;
    internal int Top { get; } = top;
    internal int Width { get; } = width;
    internal int Height { get; } = height;

    internal static CanvasWindow Whole(int width, int height) => new(0, 0, width, height);

    /// <summary>How much of a terminal of the given size the window shows: the viewport that the SVG draws for a resize.</summary>
    internal (int Width, int Height) Viewport(int terminalWidth, int terminalHeight) =>
        (Math.Clamp(terminalWidth - Left, 0, Width), Math.Clamp(terminalHeight - Top, 0, Height));

    public override string ToString() => $"{Width}x{Height} at column {Left}, row {Top}";
}

/// <summary>Cells cut from each edge of the canvas before it is drawn (<c>render.crop-*</c>, <c>--crop-*</c>).</summary>
internal readonly record struct CropSpec(int Top, int Bottom, int Left, int Right)
{
    internal bool IsEmpty => Top == 0 && Bottom == 0 && Left == 0 && Right == 0;
}

/// <summary>Which edges <c>render.fit</c> moves in to the content: the bottom (height), the right (width), or both.</summary>
internal enum FitMode
{
    None,
    Height,
    Width,
    Both,
}

/// <summary>
/// A changed screen state during replay. <see cref="View"/> is canvas-sized and is only
/// valid until the enumeration advances: it may be the live emulator buffer.
/// </summary>
internal readonly record struct ReplayCapture(
    double Time, ScreenBuffer View, int ViewportWidth, int ViewportHeight, ulong Signature, int EventIndex);

/// <summary>See <see cref="TerminalReplay.PlanFixedRate"/>.</summary>
internal sealed record FixedRatePlan(int StopIndex, IReadOnlyList<int> ScreenSwitchFrames);

/// <summary>
/// Steps the emulator through cast events by time, for fixed-rate sampling (mp4).
/// Applies events exactly as <see cref="TerminalReplay.EnumerateCaptures"/> does, so a
/// sampled screen matches the SVG frame shown at the same time.
/// </summary>
internal sealed class ReplayStepper
{
    internal const double TimeEpsilon = 1e-9;
    private readonly IReadOnlyList<CastEvent> _events;
    private readonly ScreenBuffer _buffer;
    private readonly AnsiParser _parser;
    private readonly CanvasWindow _canvas;
    private readonly int _stopIndex;
    private int _next;
    private ulong _lastSignature;
    private ScreenBuffer? _viewCopy;

    /// <param name="stopIndex">Events at or after this index are never applied (see <see cref="TerminalReplay.PlanFixedRate"/>).</param>
    internal ReplayStepper(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        int stopIndex)
    {
        _events = events;
        _buffer = new ScreenBuffer(initialWidth, initialHeight, theme);
        _parser = new AnsiParser(_buffer, theme);
        _canvas = canvas;
        _stopIndex = Math.Min(stopIndex, events.Count);
    }

    /// <summary>
    /// False until the first event is applied. Nothing, not even the cursor, is drawn before that,
    /// as in the SVG. A recording with no events differs: its SVG shows the cursor throughout,
    /// while the mp4 shows only the background.
    /// </summary>
    internal bool Started { get; private set; }

    /// <summary>The canvas-sized screen. Valid until the next <see cref="AdvanceTo"/>.</summary>
    internal ScreenBuffer View => TerminalReplay.ViewForCanvas(_buffer, _canvas, ref _viewCopy);

    /// <summary>Applies every event with time ≤ <paramref name="time"/>. Returns true when the screen changed.</summary>
    internal bool AdvanceTo(double time)
    {
        var applied = false;
        while (_next < _stopIndex && _events[_next].Time <= time + TimeEpsilon)
        {
            applied |= TerminalReplay.Apply(_buffer, _parser, _events[_next++]);
        }

        if (!applied)
            return false;

        var signature = _buffer.ComputeCanvasSignature(_canvas);
        if (Started && signature == _lastSignature)
            return false;

        Started = true;
        _lastSignature = signature;
        return true;
    }
}

internal static class TerminalReplay
{
    private const string Space = " ";
    internal const double CastExitIntervalSeconds = 0.05;

    /// <summary>
    /// Matches agg GIF loop period with <c>--last-frame-duration 0</c>: the final
    /// frame is held for one more idle gap (time since the previous output event).
    /// </summary>
    internal static double ComputeLoopDuration(IReadOnlyList<CastEvent> events)
    {
        if (events.Count == 0)
            return 0;

        var lastTime = events[^1].Time;
        for (var i = events.Count - 2; i >= 0; i--)
        {
            if (events[i].Kind != CastEventKind.Output)
                continue;

            return lastTime + Math.Max(0, lastTime - events[i].Time);
        }

        return lastTime + CastExitIntervalSeconds;
    }

    /// <summary>
    /// The events without the closing event that scenetake writes after the closing prompt, an SGR reset that draws
    /// nothing and only sets how long the default hold is (spec_scenario.md → Pauses), when an explicit end hold replaces
    /// that hold. The end hold then starts when the final screen shows, as it says.
    /// </summary>
    internal static IReadOnlyList<CastEvent> WithoutHoldEvent(IReadOnlyList<CastEvent> events, double? endHold)
    {
        if (endHold is null || events.Count < 2 || events[^1] is not { Kind: CastEventKind.Output, HasUtf8Output: false, Data: ScenarioCast.SgrReset })
            return events;

        var trimmed = new CastEvent[events.Count - 1];
        for (var i = 0; i < trimmed.Length; i++)
            trimmed[i] = events[i];
        return trimmed;
    }

    /// <summary>
    /// Builds the replay timeline: one frame per changed screen state, after trimming a
    /// trailing blank alternate-screen restore. Frames hold no screen contents, so memory
    /// stays proportional to the number of changes, not changes × screen size.
    /// </summary>
    /// <param name="lastOfSameTime">
    /// For a caller that keeps only the last of frames that share a time: skips the screen hash
    /// for events followed by another event at the same time. Hashing the whole screen after every
    /// event is most of this pass for full-screen TUIs, which write many events within one
    /// millisecond. The frames the caller keeps are the same.
    /// </param>
    internal static List<ReplayFrame> BuildFrames(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        bool lastOfSameTime = false)
    {
        if (lastOfSameTime)
        {
            // A blank final screen may be trimmed as a restore, and that trim looks at frames inside
            // same-time runs, so only that case needs every frame.
            var lastOnly = CollectFrames(EnumerateCaptures(events, initialWidth, initialHeight, canvas, theme, lastOfSameTime: true));
            if (!lastOnly[^1].IsBlank)
                return lastOnly;
        }

        var frames = CollectFrames(EnumerateCaptures(events, initialWidth, initialHeight, canvas, theme));
        return TrimTrailingBlankRestore(frames, events);
    }

    private static List<ReplayFrame> CollectFrames(IEnumerable<ReplayCapture> captures)
    {
        var frames = new List<ReplayFrame>();
        foreach (var capture in captures)
        {
            frames.Add(new ReplayFrame(
                capture.Time, capture.ViewportWidth, capture.ViewportHeight, capture.Signature, IsBlankBuffer(capture.View), capture.EventIndex));
        }

        return frames;
    }

    /// <summary>
    /// What a fixed-rate renderer needs before it draws, from one parse of the recording in the common case:
    /// <list type="bullet">
    /// <item><see cref="FixedRatePlan.StopIndex"/>: the first event whose screen change the SVG drops as a trailing
    /// blank alternate-screen restore, or <c>events.Count</c>. The renderer stops applying events there so it
    /// ends on the same screen.</item>
    /// <item><see cref="FixedRatePlan.ScreenSwitchFrames"/>: for each switch into or out of the alternate screen,
    /// the first frame at or after it that shows a non-blank screen. A full-screen program usually enters the
    /// alternate screen a little before it draws, so the frame of the switch itself is often blank. Frame 0 is
    /// left out.</item>
    /// </list>
    /// Frame <c>k</c> shows the events with time ≤ <c>k / fps</c>, as in <see cref="ReplayStepper"/>.
    /// </summary>
    internal static FixedRatePlan PlanFixedRate(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        int fps,
        int frameCount)
    {
        var switchFrames = FindScreenSwitchFrames(events, initialWidth, initialHeight, canvas, theme, fps, frameCount, events.Count, out var finalIsBlank);

        // Only a blank final screen can be trimmed, and checking which events to drop needs the screen hash
        // after every event, which is much more expensive than the parse above.
        if (!finalIsBlank)
            return new FixedRatePlan(events.Count, switchFrames);

        var frames = CollectFrames(EnumerateCaptures(events, initialWidth, initialHeight, canvas, theme));
        var kept = TrimTrailingBlankRestore(frames, events).Count;
        var stopIndex = kept < frames.Count && frames[kept].EventIndex >= 0 ? frames[kept].EventIndex : events.Count;
        if (stopIndex == events.Count)
            return new FixedRatePlan(stopIndex, switchFrames);

        // The dropped events may include a switch, and they change what later frames show.
        return new FixedRatePlan(stopIndex, FindScreenSwitchFrames(events, initialWidth, initialHeight, canvas, theme, fps, frameCount, stopIndex, out _));
    }

    private static List<int> FindScreenSwitchFrames(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        int fps,
        int frameCount,
        int stopIndex,
        out bool finalIsBlank)
    {
        var buffer = new ScreenBuffer(initialWidth, initialHeight, theme);
        ScreenBuffer? viewCopy = null;
        var parser = new AnsiParser(buffer, theme);
        var switchFrames = new List<int>();
        var seenSwitches = 0;
        var waitingForScreen = false;
        var next = 0;
        for (var frame = 0; frame < frameCount && next < stopIndex; frame++)
        {
            var applied = false;
            while (next < stopIndex && events[next].Time <= frame / (double)fps + ReplayStepper.TimeEpsilon)
            {
                applied |= Apply(buffer, parser, events[next++]);
            }

            if (!applied)
                continue;

            if (buffer.AlternateScreenSwitches != seenSwitches)
            {
                seenSwitches = buffer.AlternateScreenSwitches;
                waitingForScreen = true;
            }

            if (waitingForScreen && !IsBlankBuffer(ViewForCanvas(buffer, canvas, ref viewCopy)))
            {
                if (frame > 0)
                    switchFrames.Add(frame);
                waitingForScreen = false;
            }
        }

        // Events after the last frame never show, but they decide the final screen.
        while (next < stopIndex)
            Apply(buffer, parser, events[next++]);

        finalIsBlank = IsBlankBuffer(ViewForCanvas(buffer, canvas, ref viewCopy));
        return switchFrames;
    }

    /// <summary>Applies one event as every replay does. Returns false for a marker, which changes nothing.</summary>
    internal static bool Apply(ScreenBuffer buffer, AnsiParser parser, CastEvent ev)
    {
        if (ev.Kind == CastEventKind.Marker)
            return false;

        if (ev.Kind == CastEventKind.Resize)
            buffer.Resize(ev.ResizeWidth, ev.ResizeHeight);
        else if (ev.HasUtf8Output)
            parser.ProcessUtf8(ev.Utf8Output.Span);
        else
            parser.Process(ev.Data);
        return true;
    }

    /// <summary>
    /// Replays <paramref name="events"/> and yields each changed screen state in order.
    /// The first applied event always yields, because the screen starts with no signature.
    /// A recording with no output or resize events yields its final state once, at time 0.
    /// Markers are not applied, and the cast reader drops input events.
    /// </summary>
    /// <param name="lastOfSameTime">
    /// Checks the screen only after the last of the events that share a time, so it yields at most
    /// one state per time: the state the screen shows when that time has passed.
    /// </param>
    internal static IEnumerable<ReplayCapture> EnumerateCaptures(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        bool lastOfSameTime = false)
    {
        var buffer = new ScreenBuffer(initialWidth, initialHeight, theme);
        ScreenBuffer? viewCopy = null;
        var parser = new AnsiParser(buffer, theme);
        ulong? lastSignature = null;
        var yielded = false;

        if (!IsBlankBuffer(buffer))
        {
            var signature = buffer.ComputeCanvasSignature(canvas);
            lastSignature = signature;
            yielded = true;
            var (viewportWidth, viewportHeight) = canvas.Viewport(buffer.Width, buffer.Height);
            yield return new ReplayCapture(0, ViewForCanvas(buffer, canvas, ref viewCopy), viewportWidth, viewportHeight, signature, -1);
        }

        for (var eventIndex = 0; eventIndex < events.Count; eventIndex++)
        {
            var ev = events[eventIndex];
            if (!Apply(buffer, parser, ev))
                continue;

            if (lastOfSameTime && NextAppliedEventHasSameTime(events, eventIndex))
                continue;

            var signature = buffer.ComputeCanvasSignature(canvas);
            if (lastSignature is ulong previous && previous == signature)
                continue;

            lastSignature = signature;
            yielded = true;
            var (viewportWidth, viewportHeight) = canvas.Viewport(buffer.Width, buffer.Height);
            yield return new ReplayCapture(ev.Time, ViewForCanvas(buffer, canvas, ref viewCopy), viewportWidth, viewportHeight, signature, eventIndex);
        }

        if (!yielded)
        {
            var view = ViewForCanvas(buffer, canvas, ref viewCopy);
            var (viewportWidth, viewportHeight) = canvas.Viewport(buffer.Width, buffer.Height);
            yield return new ReplayCapture(0, view, viewportWidth, viewportHeight, view.ComputeCanvasSignature(view.Width, view.Height), events.Count);
        }
    }

    // Exact equality, stricter than the 1e-9 that the same-time drop uses: a frame the drop keeps has
    // its next frame more than 1e-9 later, so its event always ends a run here and is never skipped.
    private static bool NextAppliedEventHasSameTime(IReadOnlyList<CastEvent> events, int index)
    {
        for (var next = index + 1; next < events.Count; next++)
        {
            if (events[next].Kind != CastEventKind.Marker)
                return events[next].Time == events[index].Time;
        }

        return false;
    }

    /// <summary>
    /// Replays <paramref name="events"/> again to draw <paramref name="frames"/>, which came from
    /// <see cref="BuildFrames"/> with the same arguments (possibly a subset, at changed times). It
    /// stops at each frame's event and does not hash the screen, which only the first pass needs.
    /// </summary>
    internal static IEnumerable<(ReplayFrame Frame, ScreenBuffer View)> ReplaySelected(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        IReadOnlyList<ReplayFrame> frames)
    {
        var buffer = new ScreenBuffer(initialWidth, initialHeight, theme);
        ScreenBuffer? viewCopy = null;
        var parser = new AnsiParser(buffer, theme);
        var next = 0;
        while (next < frames.Count && frames[next].EventIndex < 0)
            yield return (frames[next++], ViewForCanvas(buffer, canvas, ref viewCopy));

        for (var eventIndex = 0; eventIndex < events.Count && next < frames.Count; eventIndex++)
        {
            var ev = events[eventIndex];
            if (!Apply(buffer, parser, ev))
                continue;

            if (frames[next].EventIndex == eventIndex)
                yield return (frames[next++], ViewForCanvas(buffer, canvas, ref viewCopy));
        }

        while (next < frames.Count && frames[next].EventIndex >= events.Count)
            yield return (frames[next++], ViewForCanvas(buffer, canvas, ref viewCopy));

        if (next != frames.Count)
            throw new InvalidOperationException($"replay reached {next} of {frames.Count} frames");
    }

    /// <summary>
    /// The frame a still image shows at <paramref name="at"/> seconds: the last of <paramref name="frames"/> (from
    /// <see cref="BuildFrames"/>) shown by then, as the animation shows it, or null before the first.
    /// <see cref="double.PositiveInfinity"/> gives the final screen, which the animation holds at its end.
    /// </summary>
    internal static ReplayFrame? SelectStill(IReadOnlyList<ReplayFrame> frames, double at)
    {
        for (var i = frames.Count - 1; i >= 0; i--)
        {
            if (frames[i].Time <= at + ReplayStepper.TimeEpsilon)
                return frames[i];
        }

        return null;
    }

    /// <summary>
    /// The canvas-sized screen of <paramref name="frame"/>, replayed as <see cref="ReplaySelected"/> replays it for the
    /// SVG, so a still PNG shows the same cells as a still SVG.
    /// </summary>
    internal static ScreenBuffer ReplayStill(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        ReplayFrame frame)
    {
        foreach (var (_, view) in ReplaySelected(events, initialWidth, initialHeight, canvas, theme, [frame]))
            return view;

        throw new InvalidOperationException("the replay drew no screen");
    }

    /// <summary>
    /// The live buffer when it is the canvas, a resized copy when the canvas is larger (a recording that resizes),
    /// otherwise a copy of the part the canvas covers (crop and fit).
    /// </summary>
    internal static ScreenBuffer ViewForCanvas(ScreenBuffer source, CanvasWindow canvas)
    {
        ScreenBuffer? copy = null;
        return ViewForCanvas(source, canvas, ref copy);
    }

    /// <summary>
    /// <see cref="ViewForCanvas(ScreenBuffer, CanvasWindow)"/> for a replay, which reads each view only until it asks
    /// for the next: a copy of part of the screen goes into <paramref name="copy"/>, the copy the previous call made.
    /// With fit, most renders draw part of the terminal, and for a full-screen program a new copy per frame was most of
    /// what the render allocated.
    /// </summary>
    internal static ScreenBuffer ViewForCanvas(ScreenBuffer source, CanvasWindow canvas, ref ScreenBuffer? copy)
    {
        if (canvas.Left == 0 && canvas.Top == 0)
        {
            if (source.Width == canvas.Width && source.Height == canvas.Height)
                return source;

            if (source.Width <= canvas.Width && source.Height <= canvas.Height)
            {
                var resized = source.Clone();
                resized.Resize(canvas.Width, canvas.Height);
                return resized;
            }
        }

        return copy = source.CopyWindow(canvas, copy);
    }

    /// <summary>
    /// The part of the terminal a render draws: the canvas (<see cref="ResolveCanvasSize"/>) less <paramref name="crop"/>,
    /// then with <paramref name="fit"/> its bottom or right edge moved in to the last row or column that any screen of
    /// the recording shows, the visible cursor included. The top and left edges stay. A recording that shows nothing
    /// keeps one row and one column.
    /// </summary>
    /// <param name="stillAt">For a still image, the time of the screen it shows: fit looks at that screen only.</param>
    /// <param name="hideCursor">For a still image, whether it leaves the cursor out, so fit does not keep its row.</param>
    /// <exception cref="ArgumentException">The crop leaves no row or no column.</exception>
    internal static CanvasWindow ResolveCanvas(
        IReadOnlyList<CastEvent> events,
        int width,
        int height,
        CropSpec crop,
        FitMode fit,
        TerminalTheme theme,
        double? stillAt = null,
        bool hideCursor = false)
    {
        var (canvasWidth, canvasHeight) = ResolveCanvasSize(width, height, events);
        if (CheckCrop(crop, canvasWidth, canvasHeight) is { } error)
            throw new ArgumentException(error);

        var cropped = new CanvasWindow(crop.Left, crop.Top, canvasWidth - crop.Left - crop.Right, canvasHeight - crop.Top - crop.Bottom);
        if (fit == FitMode.None)
            return cropped;

        if (stillAt is double at)
            return FitStill(events, width, height, cropped, CanvasWindow.Whole(canvasWidth, canvasHeight), fit, theme, at, hideCursor, out _);

        // Every screen the recording shows, on the whole canvas so that the live buffer needs no copy. A screen that
        // changes only outside the window shows the same cells inside it, so looking at it changes nothing. The
        // screen is looked at after the last of the events that share a time, as the renders see it. It is not hashed
        // to skip a screen seen before: the same screen gives the same extent again, and hashing cost more than the
        // look.
        var whole = CanvasWindow.Whole(canvasWidth, canvasHeight);
        var fitRows = fit is FitMode.Height or FitMode.Both;
        var fitCols = fit is FitMode.Width or FitMode.Both;
        var rows = 0;
        var cols = 0;
        var buffer = new ScreenBuffer(width, height, theme);
        var parser = new AnsiParser(buffer, theme);
        ScreenBuffer? viewCopy = null;
        var looked = false;

        // Once the content reaches the edges that fit moves, nothing can move them further: a full-screen program's
        // first screen ends the pass.
        bool Look()
        {
            var (screenRows, screenCols) = ViewForCanvas(buffer, whole, ref viewCopy).ContentExtent(cropped);
            rows = Math.Max(rows, screenRows);
            cols = Math.Max(cols, screenCols);
            looked = true;
            return (!fitRows || rows == cropped.Height) && (!fitCols || cols == cropped.Width);
        }

        // A screen with something on it before any event is shown first, as EnumerateCaptures yields it.
        if (IsBlankBuffer(buffer) || !Look())
        {
            for (var eventIndex = 0; eventIndex < events.Count; eventIndex++)
            {
                if (!Apply(buffer, parser, events[eventIndex]) || NextAppliedEventHasSameTime(events, eventIndex))
                    continue;
                if (Look())
                    break;
            }

            // A recording with no output or resize events shows its screen as it is.
            if (!looked)
                Look();
        }

        return new CanvasWindow(
            cropped.Left,
            cropped.Top,
            fit is FitMode.Width or FitMode.Both ? Math.Max(1, cols) : cropped.Width,
            fit is FitMode.Height or FitMode.Both ? Math.Max(1, rows) : cropped.Height);
    }

    /// <summary>
    /// <see cref="ResolveCanvas"/> for a still image at <paramref name="at"/>, with the screen it shows on that canvas
    /// (<see cref="StillScreen"/>), or null before the first screen. Fit looks at the still's screen on the whole
    /// canvas. When the canvas is the whole terminal, that screen is the still, and no second replay is needed.
    /// With <paramref name="hideCursor"/> the screen has no cursor, and fit does not keep the cursor's row.
    /// </summary>
    internal static CanvasWindow ResolveStill(
        IReadOnlyList<CastEvent> events,
        int width,
        int height,
        CropSpec crop,
        FitMode fit,
        TerminalTheme theme,
        double at,
        out ScreenBuffer? screen,
        bool hideCursor = false)
    {
        var (canvasWidth, canvasHeight) = ResolveCanvasSize(width, height, events);
        if (CheckCrop(crop, canvasWidth, canvasHeight) is { } error)
            throw new ArgumentException(error);

        var cropped = new CanvasWindow(crop.Left, crop.Top, canvasWidth - crop.Left - crop.Right, canvasHeight - crop.Top - crop.Bottom);
        if (fit == FitMode.None)
        {
            screen = HideCursor(StillScreen(events, width, height, cropped, theme, at), hideCursor);
            return cropped;
        }

        var whole = CanvasWindow.Whole(canvasWidth, canvasHeight);
        var canvas = FitStill(events, width, height, cropped, whole, fit, theme, at, hideCursor, out var wholeScreen);
        screen = canvas.Left == 0 && canvas.Top == 0 && canvas.Width == whole.Width && canvas.Height == whole.Height
            ? wholeScreen
            : HideCursor(StillScreen(events, width, height, canvas, theme, at), hideCursor);
        return canvas;
    }

    private static ScreenBuffer? HideCursor(ScreenBuffer? screen, bool hide)
    {
        if (hide && screen is not null)
            screen.CursorVisible = false;
        return screen;
    }

    // Fit for a still: the edges move in to what the still's screen on the whole canvas shows, which wholeScreen gives.
    private static CanvasWindow FitStill(
        IReadOnlyList<CastEvent> events,
        int width,
        int height,
        CanvasWindow cropped,
        CanvasWindow whole,
        FitMode fit,
        TerminalTheme theme,
        double at,
        bool hideCursor,
        out ScreenBuffer? wholeScreen)
    {
        wholeScreen = HideCursor(StillScreen(events, width, height, whole, theme, at), hideCursor);
        var rows = 0;
        var cols = 0;
        if (wholeScreen is not null)
            (rows, cols) = wholeScreen.ContentExtent(cropped);
        return new CanvasWindow(
            cropped.Left,
            cropped.Top,
            fit is FitMode.Width or FitMode.Both ? Math.Max(1, cols) : cropped.Width,
            fit is FitMode.Height or FitMode.Both ? Math.Max(1, rows) : cropped.Height);
    }

    /// <summary>
    /// The canvas-sized screen that a still shows at <paramref name="at"/>, or null before the first screen: the frame
    /// <see cref="SelectStill"/> picks from <see cref="BuildFrames"/>, drawn as <see cref="ReplayStill"/> draws it.
    /// </summary>
    /// <remarks>
    /// The frames come from one replay, which can keep a copy of the screen of each frame that may be the one shown, so
    /// that no second replay up to it is needed. A copy of a cell costs about what parsing a character does, so each
    /// frame is copied only when the copies of all frames there can be would cost no more than the recording's output:
    /// a full-screen program, not typing, where a frame follows every key. Otherwise the screen comes from a replay up
    /// to the frame, as before. When the times never fall, the frame shown is known once the next event comes after
    /// <paramref name="at"/>, and that one frame is copied anyway. When the final screen is blank, the frames come from
    /// the pass that may trim a restore, as in BuildFrames.
    /// </remarks>
    internal static ScreenBuffer? StillScreen(
        IReadOnlyList<CastEvent> events,
        int initialWidth,
        int initialHeight,
        CanvasWindow canvas,
        TerminalTheme theme,
        double at)
    {
        var until = at + ReplayStepper.TimeEpsilon;
        var timesRise = true;
        long output = 0;
        // The frames there can be by then: one per run of events that share a time, which ends a frame or none.
        long groups = 0;
        var previous = -1;
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            output += ev.HasUtf8Output ? ev.Utf8Output.Length : ev.Data.Length;
            timesRise &= i == 0 || ev.Time >= events[i - 1].Time;
            if (ev.Kind == CastEventKind.Marker)
                continue;
            if (previous >= 0 && events[previous].Time != ev.Time && events[previous].Time <= until)
                groups++;
            previous = i;
        }

        if (previous >= 0 && events[previous].Time <= until)
            groups++;

        // Decided before the pass, so no copy is made that a replay then repeats.
        var copyEach = groups * canvas.Width * canvas.Height <= output;
        ScreenBuffer? kept = null;
        var count = 0;
        var shown = -1;
        var shownEventIndex = 0;
        var copied = -1;
        var lastIsBlank = false;
        foreach (var capture in EnumerateCaptures(events, initialWidth, initialHeight, canvas, theme, lastOfSameTime: true))
        {
            var number = count++;
            lastIsBlank = IsBlankBuffer(capture.View);

            // SelectStill takes the last frame shown by then, whatever the order of the times.
            if (capture.Time > until)
                continue;

            shown = number;
            shownEventIndex = capture.EventIndex;
            if (copyEach || (timesRise && NextAppliedEventTime(events, capture.EventIndex) > until))
            {
                kept = capture.View.CopyScreen(kept);
                copied = number;
            }
        }

        // BuildFrames gives these frames as they are unless the last one is blank.
        if (!lastIsBlank)
        {
            if (shown < 0)
                return null;
            if (copied == shown)
                return kept;
            // ReplaySelected stops at the frame's event, and reads nothing else of it.
            return ReplayStill(events, initialWidth, initialHeight, canvas, theme, new ReplayFrame(0, 0, 0, 0, false, shownEventIndex));
        }

        var frames = TrimTrailingBlankRestore(CollectFrames(EnumerateCaptures(events, initialWidth, initialHeight, canvas, theme)), events);
        return SelectStill(frames, at) is { } selected ? ReplayStill(events, initialWidth, initialHeight, canvas, theme, selected) : null;
    }

    // The time of the first event after `index` that changes the screen, or infinity when none does.
    private static double NextAppliedEventTime(IReadOnlyList<CastEvent> events, int index)
    {
        for (var next = Math.Max(index + 1, 0); next < events.Count; next++)
        {
            if (events[next].Kind != CastEventKind.Marker)
                return events[next].Time;
        }

        return double.PositiveInfinity;
    }

    /// <summary>An error when <paramref name="crop"/> leaves no row or no column of a canvas this size, else null.</summary>
    internal static string? CheckCrop(CropSpec crop, int canvasWidth, int canvasHeight)
    {
        if (crop.Left + crop.Right >= canvasWidth)
            return $"crop-left {crop.Left} and crop-right {crop.Right} leave no column of the {canvasWidth}-column terminal";
        if (crop.Top + crop.Bottom >= canvasHeight)
            return $"crop-top {crop.Top} and crop-bottom {crop.Bottom} leave no row of the {canvasHeight}-row terminal";
        return null;
    }

    internal static (int width, int height) ResolveCanvasSize(
        int initialWidth,
        int initialHeight,
        IReadOnlyList<CastEvent> events)
    {
        var maxWidth = initialWidth;
        var maxHeight = initialHeight;
        foreach (var ev in events)
        {
            if (ev.Kind != CastEventKind.Resize)
                continue;

            maxWidth = Math.Max(maxWidth, ev.ResizeWidth);
            maxHeight = Math.Max(maxHeight, ev.ResizeHeight);
        }

        return (maxWidth, maxHeight);
    }

    private static List<ReplayFrame> TrimTrailingBlankRestore(
        List<ReplayFrame> frames,
        IReadOnlyList<CastEvent> events)
    {
        if (frames.Count <= 1)
            return frames;

        var lastNonBlank = -1;
        for (var i = frames.Count - 1; i >= 0; i--)
        {
            if (!frames[i].IsBlank)
            {
                lastNonBlank = i;
                break;
            }
        }

        if (lastNonBlank < 0 || lastNonBlank == frames.Count - 1)
            return frames;

        if (!HasTrailingBlankIndicators(events, FindEventIndexAtOrAfter(events, frames[lastNonBlank + 1].Time)))
            return frames;

        return frames.Take(lastNonBlank + 1).ToList();
    }

    private static bool IsBlankBuffer(ScreenBuffer buffer)
    {
        for (var row = 0; row < buffer.Height; row++)
        {
            for (var col = 0; col < buffer.Width; col++)
            {
                var cell = buffer.GetCell(row, col);
                if (cell.Text != Space || cell.IsWide || cell.IsWideContinuation)
                    return false;

                if (cell.Style != buffer.DefaultStyle)
                    return false;
            }
        }

        return true;
    }

    private static int FindEventIndexAtOrAfter(IReadOnlyList<CastEvent> events, double time)
    {
        var index = 0;
        while (index < events.Count && events[index].Time < time)
            index++;

        return index;
    }

    private static bool OutputContainsAnsiBlankIndicator(CastEvent ev)
    {
        if (ev.HasUtf8Output)
        {
            var span = ev.Utf8Output.Span;
            return Utf8Contains(span, "\u001b[?1049l"u8)
                || Utf8Contains(span, "\u001b[?47l"u8)
                || Utf8Contains(span, "\u001b[?1047l"u8)
                || Utf8Contains(span, "\u001b[2J"u8)
                || Utf8Contains(span, "\u001b[J"u8)
                || Utf8Contains(span, "\u001b[H"u8)
                || Utf8Contains(span, "\u001b[;H"u8);
        }

        var data = ev.Data;
        return data.Contains("\u001b[?1049l", StringComparison.Ordinal)
            || data.Contains("\u001b[?47l", StringComparison.Ordinal)
            || data.Contains("\u001b[?1047l", StringComparison.Ordinal)
            || data.Contains("\u001b[2J", StringComparison.Ordinal)
            || data.Contains("\u001b[J", StringComparison.Ordinal)
            || data.Contains("\u001b[H", StringComparison.Ordinal)
            || data.Contains("\u001b[;H", StringComparison.Ordinal);
    }

    private static bool Utf8Contains(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle) =>
        haystack.IndexOf(needle) >= 0;

    private static bool HasTrailingBlankIndicators(IReadOnlyList<CastEvent> events, int startIndex)
    {
        for (var i = startIndex; i < events.Count; i++)
        {
            if (events[i].Kind != CastEventKind.Output)
                continue;

            if (OutputContainsAnsiBlankIndicator(events[i]))
            {
                return true;
            }
        }

        return false;
    }
}

internal static class InteractivePtyCastEmit
{
    private const double InputEchoGraceSeconds = 0.45;
    private const double InputEchoMergeGapSeconds = 0.12;

    internal static List<(double Start, double End)> BuildInputEchoWindows(IReadOnlyList<double> inputTimes)
    {
        if (inputTimes.Count == 0)
            return [];

        var sorted = inputTimes.ToArray();
        Array.Sort(sorted);

        var windows = new List<(double Start, double End)>();
        foreach (var t in sorted)
        {
            var end = t + InputEchoGraceSeconds;
            if (windows.Count > 0 && t <= windows[^1].End + InputEchoMergeGapSeconds)
                windows[^1] = (windows[^1].Start, Math.Max(windows[^1].End, end));
            else
                windows.Add((t, end));
        }

        return windows;
    }

    internal static bool IsInInputWindow(double seconds, IReadOnlyList<(double Start, double End)> windows)
    {
        for (var i = 0; i < windows.Count; i++)
        {
            var (start, end) = windows[i];
            if (seconds >= start && seconds <= end)
                return true;
        }

        return false;
    }

    internal static List<(double Time, double OriginalTime, ReadOnlyMemory<byte> Data)> NormalizeOutputChunks(
        IReadOnlyList<(double Time, ReadOnlyMemory<byte> Data)> outputChunks,
        IReadOnlyList<(double Start, double End)> inputWindows,
        double typingSpeed,
        int width,
        int height,
        IReadOnlyList<(double Time, ReadOnlyMemory<byte> Data)>? inputChunks = null)
    {
        _ = width;
        _ = height;
        if (outputChunks.Count == 0 || inputWindows.Count == 0)
        {
            return outputChunks
                .Select(c => (c.Time, c.Time, c.Data))
                .ToList();
        }

        // Null when no key was erased: then every echo stays, so no drawing order can make one go missing.
        var committedEcho = inputChunks is { Count: > 0 }
            ? BuildCommittedTypingEcho(inputChunks)
            : null;

        var result = new List<(double Time, double OriginalTime, ReadOnlyMemory<byte> Data)>(outputChunks.Count);
        var emitClock = 0.0;
        var inTypingBurst = false;
        var committedIndex = 0;

        foreach (var (chunkTime, data) in outputChunks)
        {
            if (ShouldPassthroughWallClock(chunkTime, data.Span, inputWindows))
            {
                // A program that draws its prompt with escape sequences, as copilot does, echoes a key with them, and
                // that chunk stays as it is. The keys it shows are echoed, so the next plain echo is the key after them.
                if (committedEcho is not null && IsInInputWindow(chunkTime, inputWindows))
                    committedIndex += MatchCommittedPrefix(VisibleText(data.Span), committedEcho, committedIndex);

                inTypingBurst = false;
                var emitTime = result.Count > 0 ? Math.Max(result[^1].Time, chunkTime) : chunkTime;
                emitClock = Math.Max(emitClock, emitTime);
                result.Add((emitTime, chunkTime, data));
                continue;
            }

            if (committedEcho is not null)
            {
                if (IsBackspaceEcho(data.Span))
                    continue;

                // An echo that is not the next keys typed is a key that was erased later, and it is left out.
                var matched = MatchCommittedEcho(data.Span, committedEcho, committedIndex);
                if (matched == 0)
                    continue;

                committedIndex += matched;
            }

            if (!inTypingBurst)
            {
                emitClock = Math.Max(emitClock, chunkTime);
                inTypingBurst = true;
            }

            result.Add((emitClock, chunkTime, data));
            emitClock += typingSpeed * CountTypingUnits(data.Span);
        }

        return result;
    }

    internal static void CollapseIdleAfterNormalize(
        List<(double Time, double OriginalTime, ReadOnlyMemory<byte> Data)> chunks,
        double silenceThreshold,
        double maxIdle)
    {
        if (chunks.Count <= 1 || silenceThreshold < 0 || maxIdle < 0)
            return;

        var count = chunks.Count;
        var emitTimes = new double[count];
        var originalTimes = new double[count];
        for (var i = 0; i < count; i++)
        {
            emitTimes[i] = chunks[i].Time;
            originalTimes[i] = chunks[i].OriginalTime;
        }

        CastTimingPipeline.CollapseIdleGapsWithOriginal(emitTimes, originalTimes, silenceThreshold, maxIdle);
        for (var i = 0; i < count; i++)
            chunks[i] = (emitTimes[i], chunks[i].OriginalTime, chunks[i].Data);
    }

    /// <summary>
    /// The keys that stay typed, in order, to tell an echo of a key erased later from the rest. Null when no key was
    /// erased: matching echoes to keys can lose its place, as when a program draws an echo in the same write as other
    /// output, and a lost place drops every echo after it, so it is done only when there is something to leave out.
    /// </summary>
    private static List<(double Time, ReadOnlyMemory<byte> Data)>? BuildCommittedTypingEcho(
        IReadOnlyList<(double Time, ReadOnlyMemory<byte> Data)> inputChunks)
    {
        var committed = new List<(double Time, ReadOnlyMemory<byte> Data)>();
        var erased = 0;
        var ordered = inputChunks.ToArray();
        Array.Sort(ordered, (a, b) => a.Time.CompareTo(b.Time));

        // On Windows the keys come as win32-input-mode records, which ConPTY asks the host terminal for. They are
        // read as the characters they type first. A record that a read cuts ends in the next one.
        var carry = Array.Empty<byte>();
        char? highSurrogate = null;
        foreach (var (time, data) in ordered)
        {
            var bytes = carry.Length == 0 ? data.Span : [.. carry, .. data.Span];
            var keys = FromWin32InputMode(bytes, out var consumed, ref highSurrogate);
            carry = bytes[consumed..].ToArray();
            erased += AppendInputKeys(keys, committed, time);
        }

        if (carry.Length > 0)
            erased += AppendInputKeys(carry, committed, ordered[^1].Time);

        return erased > 0 ? committed : null;
    }

    /// <summary>
    /// <paramref name="data"/> with each win32-input-mode record, <c>ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _</c>, replaced
    /// by the character it types: Uc, Rc times, for a key press. A release, or a key that types no character, gives
    /// nothing. Other bytes stay. <paramref name="consumed"/> stops before a record that the data ends inside.
    /// </summary>
    private static byte[] FromWin32InputMode(ReadOnlySpan<byte> data, out int consumed, ref char? highSurrogate)
    {
        var output = new List<byte>(data.Length);
        var i = 0;
        while (i < data.Length)
        {
            if (data[i] != 0x1b || i + 1 >= data.Length || data[i + 1] != (byte)'[')
            {
                // A lone ESC at the end may start a record that the next read finishes.
                if (data[i] == 0x1b && i + 1 >= data.Length)
                    break;
                output.Add(data[i++]);
                continue;
            }

            var end = i + 2;
            while (end < data.Length && (data[end] is >= (byte)'0' and <= (byte)'9' || data[end] == (byte)';'))
                end++;
            if (end >= data.Length)
                break;
            if (data[end] != (byte)'_')
            {
                output.Add(data[i++]);
                continue;
            }

            // Fields left out take their defaults: Vk, Sc, Uc, Kd, and Cs 0, Rc 1.
            Span<int> fields = [0, 0, 0, 0, 0, 1];
            var field = 0;
            var value = -1;
            for (var k = i + 2; k <= end && field < fields.Length; k++)
            {
                if (data[k] is >= (byte)'0' and <= (byte)'9')
                {
                    value = Math.Min((value < 0 ? 0 : value) * 10 + (data[k] - '0'), 0xFFFF);
                    continue;
                }

                if (value >= 0)
                    fields[field] = value;
                field++;
                value = -1;
            }

            var (unicode, keyDown, repeat) = (fields[2], fields[3] == 1, Math.Clamp(fields[5], 1, 64));
            if (keyDown && unicode != 0)
            {
                var c = (char)unicode;
                if (char.IsHighSurrogate(c))
                {
                    highSurrogate = c;
                }
                else
                {
                    Span<char> chars = stackalloc char[2];
                    var length = 0;
                    if (char.IsLowSurrogate(c) && highSurrogate is { } high)
                        chars[length++] = high;
                    chars[length++] = c;
                    highSurrogate = null;
                    Span<byte> utf8 = stackalloc byte[8];
                    var count = Encoding.UTF8.GetBytes(chars[..length], utf8);
                    for (var r = 0; r < repeat; r++)
                    {
                        foreach (var b in utf8[..count])
                            output.Add(b);
                    }
                }
            }

            i = end + 1;
        }

        consumed = i;
        return output.ToArray();
    }

    /// <summary>Adds the keys <paramref name="data"/> types to <paramref name="committed"/>, and returns how many it erased.</summary>
    private static int AppendInputKeys(
        ReadOnlySpan<byte> data,
        List<(double Time, ReadOnlyMemory<byte> Data)> committed,
        double time)
    {
        var erased = 0;
        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            if (b == 0x1b)
            {
                i += SkipEscapeSequence(data, i + 1);
                continue;
            }

            if (b is 0x08 or 0x7f)
            {
                if (committed.Count > 0)
                {
                    committed.RemoveAt(committed.Count - 1);
                    erased++;
                }

                continue;
            }

            if (b is 0x0d or 0x0a or 0x07 or 0x09)
                continue;

            if (b < 0x20)
                continue;

            if (b <= 0x7f)
            {
                committed.Add((time, new[] { b }.AsMemory()));
                continue;
            }

            var remaining = data.Slice(i);
            if (Rune.DecodeFromUtf8(remaining, out _, out var consumed) != OperationStatus.Done || consumed <= 0)
                continue;

            var bytes = new byte[consumed];
            remaining[..consumed].CopyTo(bytes);
            committed.Add((time, bytes.AsMemory()));
            i += consumed - 1;
        }

        return erased;
    }

    /// <summary>
    /// How many keys from <paramref name="index"/> on <paramref name="echo"/> shows, or 0 when it is not those keys.
    /// A program that is busy echoes several keys in one write.
    /// </summary>
    private static int MatchCommittedEcho(
        ReadOnlySpan<byte> echo,
        List<(double Time, ReadOnlyMemory<byte> Data)> committed,
        int index)
    {
        var offset = 0;
        var k = index;
        while (offset < echo.Length && k < committed.Count)
        {
            var key = committed[k].Data.Span;
            if (!echo[offset..].StartsWith(key))
                return 0;
            offset += key.Length;
            k++;
        }

        return offset == echo.Length ? k - index : 0;
    }

    /// <summary>How many keys from <paramref name="index"/> on the start of <paramref name="text"/> shows.</summary>
    private static int MatchCommittedPrefix(
        ReadOnlySpan<byte> text,
        List<(double Time, ReadOnlyMemory<byte> Data)> committed,
        int index)
    {
        var offset = 0;
        var k = index;
        while (k < committed.Count && text[offset..].StartsWith(committed[k].Data.Span))
        {
            offset += committed[k].Data.Length;
            k++;
        }

        return k - index;
    }

    /// <summary><paramref name="data"/> without escape sequences: CSI, OSC up to BEL or ST, and two-byte ones.</summary>
    private static byte[] VisibleText(ReadOnlySpan<byte> data)
    {
        var text = new List<byte>(data.Length);
        for (var i = 0; i < data.Length; i++)
        {
            if (data[i] != 0x1b)
            {
                text.Add(data[i]);
                continue;
            }

            if (i + 1 < data.Length && data[i + 1] == (byte)']')
            {
                var end = i + 2;
                while (end < data.Length && data[end] != 0x07 && !(data[end] == 0x1b && end + 1 < data.Length && data[end + 1] == (byte)'\\'))
                    end++;
                i = end < data.Length && data[end] == 0x1b ? end + 1 : end;
                continue;
            }

            i += SkipEscapeSequence(data, i + 1);
        }

        return text.ToArray();
    }

    private static bool IsBackspaceEcho(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            return false;

        var hasErase = false;
        foreach (var b in data)
        {
            if (b is 0x08 or 0x7f)
                hasErase = true;
            else if (b is not ((byte)' ' or 0x09))
                return false;
        }

        return hasErase;
    }

    private static int SkipEscapeSequence(ReadOnlySpan<byte> data, int index)
    {
        if ((uint)index >= (uint)data.Length)
            return 0;

        if (data[index] == (byte)'O' && index + 1 < data.Length)
            return 2;

        if (data[index] == (byte)'[')
        {
            var i = index + 1;
            while (i < data.Length && data[i] is >= (byte)0x30 and <= (byte)0x3f)
                i++;
            while (i < data.Length && data[i] is >= (byte)0x20 and <= (byte)0x2f)
                i++;
            if (i < data.Length)
                return i - index + 1;
        }

        return 1;
    }

    private static bool ShouldPassthroughWallClock(
        double chunkTime,
        ReadOnlySpan<byte> data,
        IReadOnlyList<(double Start, double End)> inputWindows) =>
        !IsInInputWindow(chunkTime, inputWindows)
        || ContainsEscape(data)
        || !IsLikelyTypingEcho(data);

    private static bool ContainsEscape(ReadOnlySpan<byte> data)
    {
        for (var i = 0; i < data.Length; i++)
        {
            if (data[i] == 0x1b)
                return true;
        }

        return false;
    }

    private static bool IsLikelyTypingEcho(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || data.Length > 16)
            return false;

        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            if (b is 0x08 or 0x7f or 0x09)
                continue;
            if (b is 0x0a or 0x0d or 0x07)
                return false;
            if (b >= 0x20)
                continue;
            return false;
        }

        return true;
    }

    private static double CountTypingUnits(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            return 0;

        var units = 0;
        var remaining = data;
        while (!remaining.IsEmpty)
        {
            if (remaining[0] <= 0x7F)
            {
                units++;
                remaining = remaining[1..];
                continue;
            }

            if (Rune.DecodeFromUtf8(remaining, out _, out var consumed) != OperationStatus.Done || consumed <= 0)
                break;

            units++;
            remaining = remaining[consumed..];
        }

        return units;
    }
}

/// <summary>
/// Resolves the colors a renderer draws for a cell: reverse video, and bold and faint intensity. Shared by the SVG and
/// mp4 renderers so both agree.
/// </summary>
internal static class CellColors
{
    internal static string ResolveForeground(ScreenCell cell) =>
        ApplyIntensity(cell.Reversed ? cell.Background : cell.Foreground, cell.Bold, cell.Faint);

    /// <summary>The cell background, or null when it is the theme background (nothing to draw).</summary>
    internal static string? ResolveBackground(ScreenCell cell, TerminalTheme theme)
    {
        var bg = cell.Reversed ? cell.Foreground : cell.Background;
        return string.Equals(bg, theme.Background, StringComparison.OrdinalIgnoreCase) ? null : bg;
    }

    // Per thread, the result for each color with bold, faint, and both. Renderers resolve every bold or faint cell of
    // every frame, and a program draws them in a few colors, so making the "#rrggbb" text again each time was waste.
    [ThreadStatic] private static Dictionary<string, string>[]? t_intensity;
    private const int MaxIntensityCacheEntries = 4096;

    internal static string ApplyIntensity(string color, bool bold, bool faint)
    {
        if (!bold && !faint)
            return color;

        var caches = t_intensity ??= new Dictionary<string, string>[3];
        var cache = caches[bold ? (faint ? 2 : 0) : 1] ??= [];
        if (cache.TryGetValue(color, out var cached))
            return cached;

        var result = ComputeIntensity(color, bold, faint);
        // A recording with every truecolor shade would otherwise grow it without end.
        if (cache.Count >= MaxIntensityCacheEntries)
            cache.Clear();
        cache[color] = result;
        return result;
    }

    private static string ComputeIntensity(string color, bool bold, bool faint)
    {
        var factor = 1d;
        if (bold) factor *= 1.2d;
        if (faint) factor *= 0.75d;
        if (Math.Abs(factor - 1d) < 0.0001d)
            return color;

        if (!TryParseHexColor(color, out var r, out var g, out var b))
            return color;

        var red = (int)Math.Clamp(Math.Round(r * factor), 0, 255);
        var green = (int)Math.Clamp(Math.Round(g * factor), 0, 255);
        var blue = (int)Math.Clamp(Math.Round(b * factor), 0, 255);
        // A color that bold leaves as it is, such as white, keeps its spelling, which may be #fff: the SVG compares it
        // with the theme's foreground as written.
        if (red == r && green == g && blue == b)
            return color;

        return string.Create(CultureInfo.InvariantCulture, $"#{red:x2}{green:x2}{blue:x2}");
    }

    internal static bool TryParseHexColor(string color, out int r, out int g, out int b)
    {
        r = g = b = 0;
        // A theme or a background may give #rgb, which the cast keeps as written: each digit stands for two.
        if (color.Length == 4 && color[0] == '#')
        {
            if (!TryHexNibble(color[1], out var red) || !TryHexNibble(color[2], out var green) || !TryHexNibble(color[3], out var blue))
                return false;

            r = red * 17;
            g = green * 17;
            b = blue * 17;
            return true;
        }

        if (color.Length != 7 || color[0] != '#'
            || !TryHexNibble(color[1], out var r0) || !TryHexNibble(color[2], out var r1)
            || !TryHexNibble(color[3], out var g0) || !TryHexNibble(color[4], out var g1)
            || !TryHexNibble(color[5], out var b0) || !TryHexNibble(color[6], out var b1))
        {
            return false;
        }

        r = (r0 << 4) | r1;
        g = (g0 << 4) | g1;
        b = (b0 << 4) | b1;
        return true;
    }

    private static bool TryHexNibble(char c, out int value)
    {
        value = c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'A' and <= 'F' => c - 'A' + 10,
            >= 'a' and <= 'f' => c - 'a' + 10,
            _ => -1
        };
        return value >= 0;
    }
}
