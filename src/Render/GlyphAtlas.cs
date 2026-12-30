using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Overseer.Render;

public struct Glyph
{
    public float U0, V0, U1, V1;       // fill
    public float OU0, OV0, OU1, OV1;   // outline, one pixel larger on every side
    public short X, Y, W, H;           // offset from pen / line top, and size, in pixels
    public short Advance;
}

/// <summary>
/// One texture holding every shape and glyph the overlay uses, which is what lets it all go out in a
/// single draw call. Glyphs are rasterised on demand through GDI, so any installed font and any
/// script (bot names are often Cyrillic) works.
/// </summary>
public sealed unsafe class GlyphAtlas : IDisposable
{
    public const int Size = 1024;
    private const float Inv = 1f / Size;

    private readonly uint* _px;
    private int _penX, _penY, _rowH;
    private readonly Dictionary<int, FontFace> _fonts = new();
    private readonly nint _dc;

    public bool Dirty = true;
    /// <summary>Bumped when the atlas is rebuilt from scratch.</summary>
    public int Generation;

    public const int DiscR = 32;
    public float WhiteU, WhiteV;
    public float DiscU, DiscV;          // centre of the anti-aliased disc
    public float SoftU, SoftV;          // centre of the soft falloff disc
    public float LineU, LineV0, LineV1; // strip with transparent edges

    public GlyphAtlas(uint* pixels)
    {
        _px = pixels;
        _dc = CreateCompatibleDC(0);
        Reset();
    }

    private void Reset()
    {
        // White RGB everywhere, zero alpha: bilinear sampling at an edge then never picks up dark fringes.
        new Span<uint>(_px, Size * Size).Fill(0x00FFFFFF);
        _penX = _penY = 1;
        _rowH = 0;
        foreach (var f in _fonts.Values) f.Clear();

        Alloc(6, 6, out var x, out var y);
        for (var j = 0; j < 6; j++) for (var i = 0; i < 6; i++) Put(x + i, y + j, 255);
        WhiteU = (x + 3) * Inv; WhiteV = (y + 3) * Inv;

        const int d = DiscR * 2 + 2;
        Alloc(d, d, out x, out y);
        for (var j = 0; j < d; j++)
        for (var i = 0; i < d; i++)
        {
            var r = MathF.Sqrt(Sq(i + .5f - d * .5f) + Sq(j + .5f - d * .5f));
            Put(x + i, y + j, (byte)(Math.Clamp(DiscR - r + .5f, 0f, 1f) * 255f));
        }
        DiscU = (x + d * .5f) * Inv; DiscV = (y + d * .5f) * Inv;

        Alloc(d, d, out x, out y);
        for (var j = 0; j < d; j++)
        for (var i = 0; i < d; i++)
        {
            var r = MathF.Sqrt(Sq(i + .5f - d * .5f) + Sq(j + .5f - d * .5f)) / DiscR;
            var a = Math.Clamp(1f - r, 0f, 1f);
            Put(x + i, y + j, (byte)(a * a * (3f - 2f * a) * 255f));
        }
        SoftU = (x + d * .5f) * Inv; SoftV = (y + d * .5f) * Inv;

        Alloc(4, 4, out x, out y);
        for (var i = 0; i < 4; i++) { Put(x + i, y + 1, 255); Put(x + i, y + 2, 255); }
        LineU = (x + 2) * Inv; LineV0 = (y + .5f) * Inv; LineV1 = (y + 3.5f) * Inv;
        Dirty = true;
    }

    private static float Sq(float v) => v * v;
    private void Put(int x, int y, byte a) => _px[y * Size + x] = 0x00FFFFFFu | ((uint)a << 24);

    private bool Alloc(int w, int h, out int x, out int y)
    {
        if (_penX + w + 1 > Size) { _penX = 1; _penY += _rowH + 1; _rowH = 0; }
        x = _penX; y = _penY;
        if (y + h + 1 > Size) return false;
        _penX += w + 1;
        _rowH = Math.Max(_rowH, h);
        return true;
    }

    /// <summary>Call between frames only: rebuilding mid-frame would invalidate UVs already written.</summary>
    public void RebuildIfFull()
    {
        if (!_full) return;
        _full = false;
        Generation++;
        Reset();
    }

    private bool _full;

    public FontFace Font(int pixelSize, bool bold)
    {
        var key = pixelSize * 2 + (bold ? 1 : 0);
        if (!_fonts.TryGetValue(key, out var f)) _fonts[key] = f = new FontFace(this, pixelSize, bold);
        return f;
    }

    public void Dispose()
    {
        foreach (var f in _fonts.Values) f.Dispose();
        DeleteDC(_dc);
    }

    public sealed class FontFace : IDisposable
    {
        private static readonly string[] Families = { "Bahnschrift", "Segoe UI", "Microsoft YaHei UI", "Malgun Gothic" };

        private readonly GlyphAtlas _atlas;
        private readonly nint[] _handles = new nint[Families.Length];
        private readonly Glyph[] _latin = new Glyph[256];
        private readonly bool[] _latinSet = new bool[256];
        private readonly Dictionary<char, Glyph> _other = new();
        private readonly int _ascent;
        public readonly int LineHeight;

        internal FontFace(GlyphAtlas atlas, int px, bool bold)
        {
            _atlas = atlas;
            for (var i = 0; i < Families.Length; i++)
                _handles[i] = CreateFontW(-px, 0, 0, 0, bold ? 600 : 400, 0, 0, 0, 1, 0, 0, 4, 0, Families[i]);
            SelectObject(atlas._dc, _handles[0]);
            GetTextMetricsW(atlas._dc, out var tm);
            _ascent = tm.Ascent;
            LineHeight = tm.Height;
        }

        internal void Clear() { Array.Clear(_latinSet); _other.Clear(); }

        public ref readonly Glyph Get(char c)
        {
            if (c < 256)
            {
                if (!_latinSet[c]) { _latin[c] = Raster(c); _latinSet[c] = true; }
                return ref _latin[c];
            }
            ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_other, c, out var found);
            if (!found) slot = Raster(c);
            return ref slot;
        }

        public float Measure(ReadOnlySpan<char> text)
        {
            var w = 0;
            foreach (var c in text) w += Get(c).Advance;
            return w;
        }

        private Glyph Raster(char c)
        {
            var dc = _atlas._dc;
            for (var i = 0; i < _handles.Length; i++)
            {
                SelectObject(dc, _handles[i]);
                ushort index = 0;
                GetGlyphIndicesW(dc, &c, 1, &index, 1);
                if (index != 0xFFFF) break;
                if (i == _handles.Length - 1) SelectObject(dc, _handles[0]);
            }

            var identity = new Mat2 { M11 = 1 << 16, M22 = 1 << 16 };
            var size = GetGlyphOutlineW(dc, c, 6, out var gm, 0, null, ref identity);
            var g = new Glyph { Advance = gm.CellIncX };
            if (size == 0 || size == uint.MaxValue || gm.BoxX == 0) return g;

            var buf = new byte[size];
            fixed (byte* p = buf) GetGlyphOutlineW(dc, c, 6, out gm, size, p, ref identity);
            int w = (int)gm.BoxX, h = (int)gm.BoxY, stride = (w + 3) & ~3;
            if (stride * h > size) { w = Math.Min(w, stride); h = (int)size / stride; }

            if (!_atlas.Alloc(w, h, out var x, out var y) || !_atlas.Alloc(w + 2, h + 2, out var ox, out var oy))
            {
                _atlas._full = true;
                return g;
            }

            byte At(int i, int j) => i < 0 || j < 0 || i >= w || j >= h ? (byte)0 : (byte)Math.Min(255, buf[j * stride + i] * 4);

            for (var j = 0; j < h; j++) for (var i = 0; i < w; i++) _atlas.Put(x + i, y + j, At(i, j));
            for (var j = 0; j < h + 2; j++)
            for (var i = 0; i < w + 2; i++)
            {
                byte m = 0;
                for (var b = -1; b <= 1; b++) for (var a = -1; a <= 1; a++) m = Math.Max(m, At(i - 1 + a, j - 1 + b));
                _atlas.Put(ox + i, oy + j, m);
            }

            g.X = (short)gm.OriginX; g.Y = (short)(_ascent - gm.OriginY); g.W = (short)w; g.H = (short)h;
            g.U0 = x * Inv; g.V0 = y * Inv; g.U1 = (x + w) * Inv; g.V1 = (y + h) * Inv;
            g.OU0 = ox * Inv; g.OV0 = oy * Inv; g.OU1 = (ox + w + 2) * Inv; g.OV1 = (oy + h + 2) * Inv;
            _atlas.Dirty = true;
            return g;
        }

        public void Dispose() { foreach (var h in _handles) DeleteObject(h); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Mat2 { public int M11, M12, M21, M22; }
    [StructLayout(LayoutKind.Sequential)] private struct GlyphMetrics { public uint BoxX, BoxY; public int OriginX, OriginY; public short CellIncX, CellIncY; }
    [StructLayout(LayoutKind.Sequential)] private struct TextMetric
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AveCharWidth, MaxCharWidth, Weight, Overhang, AspectX, AspectY;
        public char First, Last, Default, Break; public byte Italic, Underlined, StruckOut, Pitch, CharSet;
    }

    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] private static extern nint CreateFontW(int h, int w, int esc, int ori, int weight, uint it, uint ul, uint so, uint charset, uint outp, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32")] private static extern bool GetTextMetricsW(nint dc, out TextMetric tm);
    [DllImport("gdi32")] private static extern uint GetGlyphIndicesW(nint dc, char* s, int c, ushort* idx, uint flags);
    [DllImport("gdi32")] private static extern uint GetGlyphOutlineW(nint dc, uint ch, uint fmt, out GlyphMetrics gm, uint cb, byte* buf, ref Mat2 m);
}
