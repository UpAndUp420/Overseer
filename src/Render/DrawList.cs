using System;
using System.Runtime.InteropServices;

namespace Overseer.Render;

[StructLayout(LayoutKind.Sequential)] public struct P3 { public float X, Y, Z; }
[StructLayout(LayoutKind.Sequential)] public struct P2 { public float X, Y; public P2(float x, float y) { X = x; Y = y; } }

public enum Align { Left, Center, Right }

/// <summary>
/// Appends quads straight into the mesh's own vertex memory. Coordinates are pixels with the origin at
/// the top left. Colours are packed RGBA (red in the low byte). Nothing here allocates.
/// </summary>
public sealed unsafe class DrawList
{
    public const int MaxQuads = 16000;

    private readonly P3* _pos;
    private readonly uint* _col;
    private readonly P2* _uv;
    public readonly GlyphAtlas Atlas;

    public int Quads;
    public float Width, Height;

    // Scissor rectangle, applied to axis-aligned quads
    private float _cx0 = float.MinValue, _cy0 = float.MinValue, _cx1 = float.MaxValue, _cy1 = float.MaxValue;

    public DrawList(P3* pos, uint* col, P2* uv, GlyphAtlas atlas) { _pos = pos; _col = col; _uv = uv; Atlas = atlas; }

    public void Begin(float width, float height) { Quads = 0; Width = width; Height = height; ClearClip(); }

    public void Clip(float x, float y, float w, float h) { _cx0 = x; _cy0 = y; _cx1 = x + w; _cy1 = y + h; }
    public void ClearClip() { _cx0 = _cy0 = float.MinValue; _cx1 = _cy1 = float.MaxValue; }

    public static uint Alpha(uint c, float a) => (c & 0x00FFFFFF) | ((uint)((c >> 24) * Math.Clamp(a, 0f, 1f)) << 24);

    public static uint Mix(uint a, uint b, float t)
    {
        uint r = 0;
        for (var s = 0; s < 32; s += 8)
        {
            float x = (a >> s) & 0xFF, y = (b >> s) & 0xFF;
            r |= (uint)(x + (y - x) * t) << s;
        }
        return r;
    }

    private void Tex(float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1, uint c)
    {
        if (x1 <= _cx0 || y1 <= _cy0 || x0 >= _cx1 || y0 >= _cy1 || x1 <= x0 || y1 <= y0) return;
        if (x0 < _cx0) { u0 += (u1 - u0) * (_cx0 - x0) / (x1 - x0); x0 = _cx0; }
        if (y0 < _cy0) { v0 += (v1 - v0) * (_cy0 - y0) / (y1 - y0); y0 = _cy0; }
        if (x1 > _cx1) { u1 = u0 + (u1 - u0) * (_cx1 - x0) / (x1 - x0); x1 = _cx1; }
        if (y1 > _cy1) { v1 = v0 + (v1 - v0) * (_cy1 - y0) / (y1 - y0); y1 = _cy1; }
        Free(new P2(x0, y0), new P2(x1, y0), new P2(x1, y1), new P2(x0, y1),
             new P2(u0, v0), new P2(u1, v0), new P2(u1, v1), new P2(u0, v1), c);
    }

    private void Free(P2 a, P2 b, P2 c, P2 d, P2 ta, P2 tb, P2 tc, P2 td, uint col)
    {
        if (Quads >= MaxQuads) return;
        var i = Quads++ * 4;
        var h = Height;
        var p = _pos + i; var t = _uv + i; var k = _col + i;
        p[0] = new P3 { X = a.X, Y = h - a.Y }; p[1] = new P3 { X = b.X, Y = h - b.Y };
        p[2] = new P3 { X = c.X, Y = h - c.Y }; p[3] = new P3 { X = d.X, Y = h - d.Y };
        t[0] = ta; t[1] = tb; t[2] = tc; t[3] = td;
        k[0] = k[1] = k[2] = k[3] = col;
    }

    public void Rect(float x, float y, float w, float h, uint c) =>
        Tex(x, y, x + w, y + h, Atlas.WhiteU, Atlas.WhiteV, Atlas.WhiteU, Atlas.WhiteV, c);

    public void Frame(float x, float y, float w, float h, float t, uint c)
    {
        Rect(x, y, w, t, c); Rect(x, y + h - t, w, t, c);
        Rect(x, y + t, t, h - 2 * t, c); Rect(x + w - t, y + t, t, h - 2 * t, c);
    }

    public void Round(float x, float y, float w, float h, float r, uint c) =>
        Slice(x, y, w, h, Math.Min(r, Math.Min(w, h) * .5f), Atlas.DiscU, Atlas.DiscV, c);

    /// <summary>Soft drop shadow around a rectangle.</summary>
    public void Shadow(float x, float y, float w, float h, float spread, uint c) =>
        Slice(x - spread, y - spread, w + 2 * spread, h + 2 * spread, spread * 2f, Atlas.SoftU, Atlas.SoftV, c);

    private void Slice(float x, float y, float w, float h, float r, float u, float v, uint c)
    {
        const float e = (GlyphAtlas.DiscR + .5f) / GlyphAtlas.Size;
        float x1 = x + r, x2 = x + w - r, x3 = x + w, y1 = y + r, y2 = y + h - r, y3 = y + h;
        Tex(x, y, x1, y1, u - e, v - e, u, v, c); Tex(x1, y, x2, y1, u, v - e, u, v, c); Tex(x2, y, x3, y1, u, v - e, u + e, v, c);
        Tex(x, y1, x1, y2, u - e, v, u, v, c); Tex(x1, y1, x2, y2, u, v, u, v, c); Tex(x2, y1, x3, y2, u, v, u + e, v, c);
        Tex(x, y2, x1, y3, u - e, v, u, v + e, c); Tex(x1, y2, x2, y3, u, v, u, v + e, c); Tex(x2, y2, x3, y3, u, v, u + e, v + e, c);
    }

    public void Disc(float x, float y, float r, uint c)
    {
        const float e = (GlyphAtlas.DiscR + .5f) / GlyphAtlas.Size;
        Tex(x - r, y - r, x + r, y + r, Atlas.DiscU - e, Atlas.DiscV - e, Atlas.DiscU + e, Atlas.DiscV + e, c);
    }

    /// <summary>Anti-aliased line: one quad whose texture fades out at both long edges.</summary>
    public void Line(float x0, float y0, float x1, float y1, float thickness, uint c)
    {
        float dx = x1 - x0, dy = y1 - y0, len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < .01f) return;
        var half = thickness * .5f + 1f;
        float nx = -dy / len * half, ny = dx / len * half;
        var a = Atlas;
        Free(new P2(x0 + nx, y0 + ny), new P2(x1 + nx, y1 + ny), new P2(x1 - nx, y1 - ny), new P2(x0 - nx, y0 - ny),
             new P2(a.LineU, a.LineV0), new P2(a.LineU, a.LineV0), new P2(a.LineU, a.LineV1), new P2(a.LineU, a.LineV1), c);
    }

    public void Circle(float x, float y, float r, float thickness, uint c)
    {
        var n = Math.Clamp((int)(r * .5f), 24, 96);
        float px = x + r, py = y;
        for (var i = 1; i <= n; i++)
        {
            var (s, k) = MathF.SinCos(MathF.Tau * i / n);
            float qx = x + k * r, qy = y + s * r;
            Line(px, py, qx, qy, thickness, c);
            px = qx; py = qy;
        }
    }

    public void Triangle(P2 a, P2 b, P2 c, uint col)
    {
        var w = new P2(Atlas.WhiteU, Atlas.WhiteV);
        Free(a, b, c, c, w, w, w, w, col);
    }

    /// <summary>Rectangle with one colour per corner: top left, top right, bottom right, bottom left.</summary>
    public void Gradient(float x, float y, float w, float h, uint tl, uint tr, uint br, uint bl)
    {
        if (Quads >= MaxQuads) return;
        var t = new P2(Atlas.WhiteU, Atlas.WhiteV);
        Free(new P2(x, y), new P2(x + w, y), new P2(x + w, y + h), new P2(x, y + h), t, t, t, t, tl);
        var k = _col + (Quads - 1) * 4;
        k[1] = tr; k[2] = br; k[3] = bl;
    }

    public void Diamond(float x, float y, float r, uint c)
    {
        var w = new P2(Atlas.WhiteU, Atlas.WhiteV);
        Free(new P2(x, y - r), new P2(x + r, y), new P2(x, y + r), new P2(x - r, y), w, w, w, w, c);
    }

    /// <summary>Filled circle for sizes the disc texture would look rough at. Pair with Circle for the edge.</summary>
    public void Fan(float x, float y, float r, uint c)
    {
        const int n = 48;
        var w = new P2(Atlas.WhiteU, Atlas.WhiteV);
        P2 At(int i) { var (s, k) = MathF.SinCos(MathF.Tau * i / (n * 2)); return new P2(x + k * r, y + s * r); }
        for (var i = 0; i < n; i++) Free(new P2(x, y), At(i * 2), At(i * 2 + 1), At(i * 2 + 2), w, w, w, w, c);
    }

    public float Text(float x, float y, ReadOnlySpan<char> s, GlyphAtlas.FontFace f, uint c, Align align = Align.Left, bool outline = false)
    {
        var width = f.Measure(s);
        x = MathF.Round(align switch { Align.Center => x - width * .5f, Align.Right => x - width, _ => x });
        y = MathF.Round(y);
        if (outline)
        {
            var shade = ((c >> 24) * 200 / 255) << 24;
            var pen = x;
            foreach (var ch in s)
            {
                ref readonly var g = ref f.Get(ch);
                if (g.W > 0) Tex(pen + g.X - 1, y + g.Y - 1, pen + g.X + g.W + 1, y + g.Y + g.H + 1, g.OU0, g.OV0, g.OU1, g.OV1, shade);
                pen += g.Advance;
            }
        }
        foreach (var ch in s)
        {
            ref readonly var g = ref f.Get(ch);
            if (g.W > 0) Tex(x + g.X, y + g.Y, x + g.X + g.W, y + g.Y + g.H, g.U0, g.V0, g.U1, g.V1, c);
            x += g.Advance;
        }
        return width;
    }
}
