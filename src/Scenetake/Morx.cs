using System.Buffers.Binary;

namespace Scenetake;

/// <summary>
/// The default glyph substitutions of an extended metamorphosis table (morx), which Apple fonts have in place of GSUB:
/// Apple Color Emoji joins its keycaps there. Each chain runs its noncontextual, contextual, and ligature subtables
/// whose feature flags are in the chain's default flags, in order, as HarfBuzz runs them. Rearrangement and insertion
/// subtables are skipped: Apple Color Emoji turns them on only through features that are off by default.
/// </summary>
internal static class Morx
{
    // A ligature puts this glyph where each of its other components was, and it is removed at the end.
    private const int Deleted = 0xFFFF;

    // Classes that every state table has before its own: a glyph that its class table does not list is out of bounds.
    private const int EndOfText = 0, OutOfBounds = 1, DeletedGlyph = 2;

    // Subtable coverage: a vertical-only subtable is skipped in a terminal, and a descending one runs from the end.
    private const uint Vertical = 0x80000000, Descending = 0x40000000, Both = 0x20000000;

    // Entry flags of the contextual and ligature subtables.
    private const int SetMark = 0x8000, SetComponent = 0x8000, DontAdvance = 0x4000, PerformAction = 0x2000;

    // Ligature actions: the last of a ligature, and one that stores a ligature before the last.
    private const uint Last = 0x80000000, Store = 0x40000000;

    // How many components a ligature subtable remembers: a deeper stack wraps around, as in HarfBuzz.
    private const int MaxComponents = 64;

    // How many times a glyph may stay under the cursor in one subtable before it moves on anyway.
    private const int MaxStays = 64;

    /// <summary>
    /// Substitutes <paramref name="glyphs"/> in place and gives how many remain: the glyphs a ligature took in are
    /// removed. A malformed table throws, as the GSUB reader does.
    /// </summary>
    internal static int Apply(ReadOnlySpan<byte> morx, Span<int> glyphs, int glyphCount)
    {
        if (U16(morx, 0) is not (2 or 3))
            return glyphs.Length;

        var chains = U32(morx, 4);
        var chain = 8;
        for (var c = 0u; c < chains; c++)
        {
            var flags = U32(morx, chain);
            var chainLength = (int)U32(morx, chain + 4);
            var subtables = U32(morx, chain + 12);
            var subtable = checked(chain + 16 + (int)U32(morx, chain + 8) * 12);
            for (var s = 0u; s < subtables; s++)
            {
                var length = (int)U32(morx, subtable);
                var coverage = U32(morx, subtable + 4);
                var body = morx.Slice(subtable + 12, length - 12);
                if ((U32(morx, subtable + 8) & flags) != 0 && ((coverage & Vertical) == 0 || (coverage & Both) != 0))
                {
                    var reverse = (coverage & Descending) != 0;
                    if (reverse)
                        glyphs.Reverse();
                    switch (coverage & 0xFF)
                    {
                        case 1:
                            Contextual(body, glyphs, glyphCount);
                            break;
                        case 2:
                            Ligature(body, glyphs, glyphCount);
                            break;
                        case 4:
                            Noncontextual(body, glyphs, glyphCount);
                            break;
                    }

                    if (reverse)
                        glyphs.Reverse();
                }

                subtable = checked(subtable + length);
            }

            chain = checked(chain + chainLength);
        }

        var kept = 0;
        foreach (var glyph in glyphs)
        {
            if (glyph != Deleted)
                glyphs[kept++] = glyph;
        }

        return kept;
    }

    private static void Noncontextual(ReadOnlySpan<byte> table, Span<int> glyphs, int glyphCount)
    {
        for (var i = 0; i < glyphs.Length; i++)
        {
            if (Lookup(table, glyphs[i], glyphCount) is var replacement and >= 0)
                glyphs[i] = replacement;
        }
    }

    // Replaces the marked glyph and the current glyph through the substitution lookups that each entry names.
    private static void Contextual(ReadOnlySpan<byte> table, Span<int> glyphs, int glyphCount)
    {
        var machine = new StateMachine(table, glyphCount, 8);
        var substitutions = (int)U32(table, 16);
        int mark = 0, state = 0, stays = 0;
        var marked = false;
        for (var i = 0; ; )
        {
            var entry = machine.Entry(state, i < glyphs.Length ? glyphs[i] : -1);
            var flags = U16(table, entry + 2);
            // CoreText substitutes nothing at the end of the text when no glyph was marked, and HarfBuzz follows it.
            if (i < glyphs.Length || marked)
            {
                var markIndex = U16(table, entry + 4);
                if (markIndex != 0xFFFF && Substitute(table, substitutions, markIndex, glyphs[mark], glyphCount) is var markGlyph and >= 0)
                    glyphs[mark] = markGlyph;

                var current = Math.Min(i, glyphs.Length - 1);
                var currentIndex = U16(table, entry + 6);
                if (currentIndex != 0xFFFF && Substitute(table, substitutions, currentIndex, glyphs[current], glyphCount) is var currentGlyph and >= 0)
                    glyphs[current] = currentGlyph;

                if ((flags & SetMark) != 0)
                {
                    marked = true;
                    mark = i;
                }
            }

            state = U16(table, entry);
            if (i == glyphs.Length)
                break;
            if ((flags & DontAdvance) == 0 || ++stays > MaxStays)
            {
                i++;
                stays = 0;
            }
        }
    }

    private static int Substitute(ReadOnlySpan<byte> table, int substitutions, int index, int glyph, int glyphCount) =>
        Lookup(table[checked(substitutions + (int)U32(table, checked(substitutions + index * 4)))..], glyph, glyphCount);

    // Pushes components onto a stack, and an action pops them, replaces the first with the ligature, and deletes the rest.
    private static void Ligature(ReadOnlySpan<byte> table, Span<int> glyphs, int glyphCount)
    {
        var machine = new StateMachine(table, glyphCount, 6);
        var actions = (int)U32(table, 16);
        var components = (int)U32(table, 20);
        var ligatures = (int)U32(table, 24);
        Span<int> stack = stackalloc int[MaxComponents];
        int depth = 0, state = 0, stays = 0;
        for (var i = 0; ; )
        {
            var entry = machine.Entry(state, i < glyphs.Length ? glyphs[i] : -1);
            var flags = U16(table, entry + 2);
            if ((flags & SetComponent) != 0)
            {
                // A glyph that stayed under the cursor is one component, however often it is set.
                if (depth > 0 && stack[(depth - 1) % MaxComponents] == i)
                    depth--;
                stack[depth++ % MaxComponents] = i;
            }

            // An action at the end of the text is not performed, as in HarfBuzz.
            if ((flags & PerformAction) != 0 && depth > 0 && i < glyphs.Length)
            {
                var action = U16(table, entry + 4);
                var cursor = depth;
                var ligature = 0;
                uint step;
                do
                {
                    if (cursor == 0)
                    {
                        depth = 0;
                        break;
                    }

                    var position = stack[--cursor % MaxComponents];
                    step = U32(table, checked(actions + action++ * 4));
                    var offset = (int)(step << 2) >> 2; // a signed 30-bit offset to the glyph's entry in the component table
                    ligature = checked(ligature + U16(table, checked(components + (glyphs[position] + offset) * 2)));
                    if ((step & (Store | Last)) != 0)
                    {
                        glyphs[position] = U16(table, checked(ligatures + ligature * 2));
                        while (depth - 1 > cursor)
                            glyphs[stack[--depth % MaxComponents]] = Deleted;
                    }
                }
                while ((step & Last) == 0);
            }

            state = U16(table, entry);
            if (i == glyphs.Length)
                break;
            if ((flags & DontAdvance) == 0 || ++stays > MaxStays)
            {
                i++;
                stays = 0;
            }
        }
    }

    // The value of `glyph` in an AAT lookup table of format 0, 2, 4, 6, 8, or 10, or -1 when it has none.
    private static int Lookup(ReadOnlySpan<byte> table, int glyph, int glyphCount)
    {
        if ((uint)glyph >= Deleted)
            return -1;

        switch (U16(table, 0))
        {
            case 0:
                return glyph < glyphCount ? U16(table, 2 + glyph * 2) : -1;
            case 2 or 4:
                {
                    // Segments of the last glyph, the first, and a value or the offset of an array of values.
                    var segment = Search(table, glyph, 4);
                    if (segment < 0)
                        return -1;
                    var value = U16(table, segment + 4);
                    return U16(table, 0) == 2 ? value : U16(table, checked(value + (glyph - U16(table, segment + 2)) * 2));
                }

            case 6:
                {
                    var single = Search(table, glyph, 2);
                    return single < 0 ? -1 : U16(table, single + 2);
                }

            case 8:
                {
                    int first = U16(table, 2), count = U16(table, 4);
                    return glyph >= first && glyph - first < count ? U16(table, 6 + (glyph - first) * 2) : -1;
                }

            case 10:
                {
                    int size = U16(table, 2), first = U16(table, 4), count = U16(table, 6);
                    if (glyph < first || glyph - first >= count)
                        return -1;
                    var at = 8 + (glyph - first) * size;
                    return size switch
                    {
                        1 => table[at],
                        2 => U16(table, at),
                        4 => (int)(U32(table, at) & 0xFFFF),
                        _ => -1,
                    };
                }

            default:
                return -1;
        }
    }

    // The unit of a binary search table whose range holds `glyph`: units in format 2 and 4 begin with the last glyph and
    // the first, and in format 6 with the glyph alone (`width` bytes of keys). Gives -1 when no unit holds it.
    private static int Search(ReadOnlySpan<byte> table, int glyph, int width)
    {
        int unit = U16(table, 2), units = U16(table, 4);
        int low = 0, high = units - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            var at = 12 + mid * unit;
            var last = U16(table, at);
            var first = width == 4 ? U16(table, at + 2) : last;
            if (glyph < first)
                high = mid - 1;
            else if (glyph > last)
                low = mid + 1;
            else
                return at;
        }

        return -1;
    }

    private static int U16(ReadOnlySpan<byte> table, int at) => BinaryPrimitives.ReadUInt16BigEndian(table[at..]);

    private static uint U32(ReadOnlySpan<byte> table, int at) => BinaryPrimitives.ReadUInt32BigEndian(table[at..]);

    /// <summary>The extended state table at the start of a contextual or ligature subtable.</summary>
    private readonly ref struct StateMachine
    {
        private readonly ReadOnlySpan<byte> _table;
        private readonly int _glyphCount, _classes, _classTable, _states, _entries, _entrySize;

        internal StateMachine(ReadOnlySpan<byte> table, int glyphCount, int entrySize)
        {
            _table = table;
            _glyphCount = glyphCount;
            _classes = (int)U32(table, 0);
            _classTable = (int)U32(table, 4);
            _states = (int)U32(table, 8);
            _entries = (int)U32(table, 12);
            _entrySize = entrySize;
        }

        /// <summary>The offset of the entry for <paramref name="glyph"/> in <paramref name="state"/>; -1 is the end of the text.</summary>
        internal int Entry(int state, int glyph)
        {
            var glyphClass = glyph < 0 ? EndOfText
                : glyph == Deleted ? DeletedGlyph
                : Lookup(_table[_classTable..], glyph, _glyphCount) is var value and >= 0 ? value : OutOfBounds;
            if (glyphClass >= _classes)
                glyphClass = OutOfBounds;
            var index = U16(_table, checked(_states + (state * _classes + glyphClass) * 2));
            return checked(_entries + index * _entrySize);
        }
    }
}
