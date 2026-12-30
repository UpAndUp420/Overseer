using System;
using Overseer.Config;
using Overseer.Render;

namespace Overseer.UI;

/// <summary>Bone order used everywhere a skeleton is drawn.</summary>
public static class Skel
{
    public const int Pelvis = 0, Spine = 1, Neck = 2, Head = 3, LArm = 4, LElbow = 5, LHand = 6, RArm = 7, RElbow = 8, RHand = 9,
        LHip = 10, LKnee = 11, LFoot = 12, RHip = 13, RKnee = 14, RFoot = 15, Count = 16;

    public static readonly string[] Names =
    {
        "Base HumanPelvis", "Base HumanSpine3", "Base HumanNeck", "Base HumanHead",
        "Base HumanLUpperarm", "Base HumanLForearm1", "Base HumanLPalm", "Base HumanRUpperarm", "Base HumanRForearm1", "Base HumanRPalm",
        "Base HumanLThigh1", "Base HumanLCalf", "Base HumanLFoot", "Base HumanRThigh1", "Base HumanRCalf", "Base HumanRFoot",
    };

    /// <summary>The bone each one hangs from; stands in for a bone the model does not have.</summary>
    public static readonly byte[] Parent = { Pelvis, Pelvis, Spine, Neck, Neck, LArm, LElbow, Neck, RArm, RElbow, Pelvis, LHip, LKnee, Pelvis, RHip, RKnee };

    public static readonly byte[] Links =
    {
        Pelvis, Spine, Spine, Neck, Neck, Head, Neck, LArm, LArm, LElbow, LElbow, LHand, Neck, RArm, RArm, RElbow, RElbow, RHand,
        Pelvis, LHip, LHip, LKnee, LKnee, LFoot, Pelvis, RHip, RHip, RKnee, RKnee, RFoot,
    };
}

public struct PlayerView
{
    public float X0, Y0, X1, Y1;   // screen box
    public P2[] Bones;             // null: no skeleton this frame
    public string Name, Weapon;
    public float Health, Distance; // health 0..1
    public uint Color;
}

public struct LabelView
{
    public float X, Y, Distance;
    public string Title, Detail;
    public uint Color;
    internal float LX, LY, W, H;
}

/// <summary>Everything drawn over the raid. No game types in here, so tools/Preview can render it.</summary>
public sealed class Overlay
{
    public DrawList D;
    private GlyphAtlas.FontFace _font, _small;
    private float _s;
    private readonly LabelView[] _labels = new LabelView[192];
    private readonly float[] _order = new float[192];
    private readonly int[] _index = new int[192];
    private int _labelCount;

    public void Begin(DrawList d, float scale)
    {
        D = d; _s = scale; _labelCount = 0;
        _font = d.Atlas.Font((int)MathF.Round(Settings.EspTextSize * scale), true);
        _small = d.Atlas.Font((int)MathF.Round(Math.Max(9f, Settings.EspTextSize - 1f) * scale), false);
    }

    public void Player(in PlayerView v)
    {
        var d = D;
        float w = v.X1 - v.X0, h = v.Y1 - v.Y0, cx = (v.X0 + v.X1) * .5f;
        var c = v.Color;
        const uint shade = 0x90000000;

        if (Settings.Snaplines) d.Line(d.Width * .5f, d.Height, cx, v.Y1, 1f, DrawList.Alpha(c, .45f));

        if (v.Bones != null)
        {
            var links = Skel.Links;
            var t = h > 200 ? 1.6f : 1.1f;
            for (var i = 0; i < links.Length; i += 2)
            {
                P2 a = v.Bones[links[i]], b = v.Bones[links[i + 1]];
                d.Line(a.X, a.Y, b.X, b.Y, t, DrawList.Alpha(c, .85f));
            }
            P2 head = v.Bones[Skel.Head], neck = v.Bones[Skel.Neck];
            var r = MathF.Max(2f, MathF.Sqrt((head.X - neck.X) * (head.X - neck.X) + (head.Y - neck.Y) * (head.Y - neck.Y)) * .9f);
            if (r > 3f) d.Circle(head.X, head.Y - r * .5f, r, t, DrawList.Alpha(c, .85f));
        }

        float x0 = MathF.Round(v.X0), y0 = MathF.Round(v.Y0), bw = MathF.Round(w), bh = MathF.Round(h);
        switch ((BoxStyle)Settings.Box)
        {
            case BoxStyle.Full:
                d.Frame(x0 - 1, y0 - 1, bw + 2, bh + 2, 3, shade);
                d.Frame(x0, y0, bw, bh, 1, c);
                break;
            case BoxStyle.Corners:
                var len = MathF.Round(Math.Clamp(Math.Min(bw, bh) * .28f, 3f, 26f * _s));
                for (var pass = 0; pass < 2; pass++)
                {
                    float g = pass == 0 ? 1 : 0, t = pass == 0 ? 3 : 1, l = len + 2 * g;
                    var k = pass == 0 ? shade : c;
                    float l0 = x0 - g, t0 = y0 - g, r1 = x0 + bw + g, b1 = y0 + bh + g;
                    d.Rect(l0, t0, l, t, k); d.Rect(l0, t0 + t, t, l - t, k);
                    d.Rect(r1 - l, t0, l, t, k); d.Rect(r1 - t, t0 + t, t, l - t, k);
                    d.Rect(l0, b1 - t, l, t, k); d.Rect(l0, b1 - l, t, l - t, k);
                    d.Rect(r1 - l, b1 - t, l, t, k); d.Rect(r1 - t, b1 - l, t, l - t, k);
                }
                break;
        }

        if (Settings.HealthBar)
        {
            var hp = Math.Clamp(v.Health, 0f, 1f);
            var hc = hp > .5f ? DrawList.Mix(Theme.Rgb(240, 200, 70), Theme.Rgb(110, 214, 110), hp * 2 - 1)
                              : DrawList.Mix(Theme.Rgb(228, 66, 52), Theme.Rgb(240, 200, 70), hp * 2);
            var fill = MathF.Max(1f, MathF.Round((bh - 0) * hp));
            d.Rect(x0 - 7, y0 - 1, 4, bh + 2, 0xB0000000);
            d.Rect(x0 - 6, y0 + bh - fill, 2, fill, hc);
        }

        var line = _font.LineHeight;
        if (Settings.Names && v.Name != null) d.Text(cx, y0 - line - 2, v.Name, _font, c, Align.Center, true);

        var y = y0 + bh + 3;
        if (Settings.Distance)
        {
            Span<char> buf = stackalloc char[16];
            d.Text(cx, y, Metres(v.Distance, buf), _font, Theme.Text, Align.Center, true);
            y += line - 1;
        }
        if (Settings.WeaponName && v.Weapon != null)
            d.Text(cx, y, v.Weapon, _small, Theme.Rgb(190, 192, 204), Align.Center, true);
    }

    private static ReadOnlySpan<char> Metres(float m, Span<char> buf)
    {
        ((int)m).TryFormat(buf, out var n);
        buf[n++] = ' '; buf[n++] = 'm';
        return buf[..n];
    }

    public void Arrow(float dirX, float dirY, float distance, uint c)
    {
        var len = MathF.Sqrt(dirX * dirX + dirY * dirY);
        if (len < 1e-4f) return;
        dirX /= len; dirY /= len;
        float r = MathF.Min(D.Width, D.Height) * .36f, cx = D.Width * .5f + dirX * r, cy = D.Height * .5f + dirY * r, s = 9f * _s;
        c = DrawList.Alpha(c, Math.Clamp(1.15f - distance / Settings.EspRange, .25f, 1f));
        P2 At(float f, float side) => new(cx + dirX * f - dirY * side, cy + dirY * f + dirX * side);
        D.Triangle(At(s + 2, 0), At(-s * .7f - 1, s * .75f + 2), At(-s * .7f - 1, -s * .75f - 2), 0x90000000);
        D.Triangle(At(s, 0), At(-s * .7f, s * .75f), At(-s * .7f, -s * .75f), c);
    }

    public void Label(in LabelView v)
    {
        if (_labelCount < _labels.Length) { _labels[_labelCount++] = v; return; }
        // Full: replace the farthest one if this is nearer
        var far = 0;
        for (var i = 1; i < _labels.Length; i++) if (_labels[i].Distance > _labels[far].Distance) far = i;
        if (v.Distance < _labels[far].Distance) _labels[far] = v;
    }

    /// <summary>
    /// Places labels nearest first, lifting any that would cover one already placed, then draws the
    /// farthest first. A label that moved gets a line back to its pin.
    /// </summary>
    public void FlushLabels()
    {
        var n = _labelCount;
        for (var i = 0; i < n; i++) { _order[i] = _labels[i].Distance; _index[i] = i; }
        Array.Sort(_order, _index, 0, n);

        float pad = 3 * _s, lift = 8 * _s, lh = _font.LineHeight;
        Span<char> buf = stackalloc char[16];
        for (var a = 0; a < n; a++)
        {
            ref var l = ref _labels[_index[a]];
            l.W = _font.Measure(l.Title) + _small.Measure(Metres(l.Distance, buf)) + 6 * _s + pad * 2;
            l.H = lh + pad * 2 - 2;
            if (l.Detail != null)
            {
                l.W = Math.Max(l.W, _small.Measure(l.Detail) + pad * 2);
                l.H += _small.LineHeight;
            }
            l.W = MathF.Ceiling(l.W); l.H = MathF.Ceiling(l.H);
            l.LX = MathF.Round(l.X - l.W * .5f); l.LY = MathF.Round(l.Y - lift - l.H);
            for (int tries = 0, b = 0; b < a && tries < 24; b++)
            {
                ref var o = ref _labels[_index[b]];
                if (l.LX >= o.LX + o.W || l.LX + l.W <= o.LX || l.LY >= o.LY + o.H || l.LY + l.H <= o.LY) continue;
                l.LY = o.LY - l.H - 2;
                b = -1; tries++;
            }
        }
        for (var a = n - 1; a >= 0; a--)
        {
            ref readonly var l = ref _labels[_index[a]];
            if (l.LY + l.H < l.Y - lift - 1) D.Line(l.X, l.Y, l.X, l.LY + l.H, 1f, 0x60FFFFFF);
            D.Disc(l.X, l.Y, 4.5f * _s, 0xC0000000);
            D.Disc(l.X, l.Y, 3f * _s, l.Color);
            D.Round(l.LX, l.LY, l.W, l.H, 3 * _s, 0xB4100E0E);
            D.Rect(l.LX + 2, l.LY, l.W - 4, MathF.Max(2f, MathF.Round(2f * _s)), l.Color);
            var x = l.LX + pad;
            x += D.Text(x, l.LY + pad, l.Title, _font, l.Color) + 6 * _s;
            D.Text(x, l.LY + pad + (lh - _small.LineHeight), Metres(l.Distance, buf), _small, Theme.Rgb(190, 192, 204));
            if (l.Detail != null) D.Text(l.LX + pad, l.LY + pad + lh - 1, l.Detail, _small, Theme.Text);
        }
        _labelCount = 0;
    }

    private float _rx, _ry, _rr;

    public void BeginRadar()
    {
        _rr = Settings.RadarSize * _s;
        _rx = D.Width - _rr - 28 * _s; _ry = _rr + 28 * _s;
        D.Fan(_rx, _ry, _rr, Theme.Rgb(17, 17, 15, 220));
        D.Circle(_rx, _ry, _rr, 1.5f, Theme.Rgb(142, 138, 122));
        D.Circle(_rx, _ry, _rr * 2 / 3, 1, Theme.Rgb(255, 255, 255, 26));
        D.Circle(_rx, _ry, _rr / 3, 1, Theme.Rgb(255, 255, 255, 26));
        // Field-of-view wedge
        D.Line(_rx, _ry, _rx - _rr * .6f, _ry - _rr * .8f, 1, Theme.Rgb(255, 255, 255, 30));
        D.Line(_rx, _ry, _rx + _rr * .6f, _ry - _rr * .8f, 1, Theme.Rgb(255, 255, 255, 30));
    }

    /// <param name="right">Metres to the right of the view direction</param>
    /// <param name="ahead">Metres ahead</param>
    public void Blip(float right, float ahead, float up, uint c, bool exfil = false)
    {
        float k = _rr / Settings.RadarRange, x = right * k, y = -ahead * k, len = MathF.Sqrt(x * x + y * y), max = _rr - 7 * _s;
        if (len > max)
        {
            if (!exfil) return;
            x *= max / len; y *= max / len; // extraction points stick to the rim
        }
        x += _rx; y += _ry;
        if (exfil) { D.Diamond(x, y, 5.5f * _s, 0xC0000000); D.Diamond(x, y, 4f * _s, c); return; }
        D.Disc(x, y, 4.8f * _s, 0xC0000000);
        D.Disc(x, y, 3.4f * _s, c);
        if (MathF.Abs(up) < 2.5f) return;
        float s = 3f * _s, ty = up > 0 ? y - 8 * _s : y + 8 * _s, dir = up > 0 ? -1 : 1; // on another floor
        D.Triangle(new P2(x, ty + dir * s), new P2(x + s, ty), new P2(x - s, ty), c);
    }

    public void EndRadar()
    {
        var s = 5f * _s;
        D.Triangle(new P2(_rx, _ry - s * 1.3f), new P2(_rx + s, _ry + s), new P2(_rx - s, _ry + s), Theme.White);
        Span<char> buf = stackalloc char[16];
        D.Text(_rx, _ry + _rr - _small.LineHeight - 5 * _s, Metres(Settings.RadarRange, buf), _small, Theme.Rgb(255, 255, 255, 130), Align.Center);
    }

    public void Hud(int ammo, int ammoMax, int hostiles, float nearest)
    {
        var y = D.Height - 74 * _s;
        Span<char> buf = stackalloc char[48];
        if (ammoMax > 0)
        {
            buf.TryWrite($"{ammo} / {ammoMax}", out var n);
            var c = ammo * 4 <= ammoMax ? Theme.Rgb(240, 110, 80) : Theme.Text;
            D.Text(D.Width * .5f, y, buf[..n], D.Atlas.Font((int)MathF.Round(20 * _s), true), c, Align.Center, true);
        }
        if (hostiles <= 0) return;
        buf.TryWrite($"{hostiles} alive, nearest {(int)nearest} m", out var k);
        D.Text(D.Width * .5f, y + 25 * _s, buf[..k], _small, Theme.Rgb(190, 192, 204), Align.Center, true);
    }

    public void Crosshair(uint c)
    {
        float x = MathF.Round(D.Width * .5f), y = MathF.Round(D.Height * .5f), g = 4, l = 6;
        for (var pass = 0; pass < 2; pass++)
        {
            float o = pass == 0 ? 1 : 0; var k = pass == 0 ? 0xA0000000 : c;
            D.Rect(x - g - l - o, y - 1 - o, l + 2 * o, 2 + 2 * o, k); D.Rect(x + g - o, y - 1 - o, l + 2 * o, 2 + 2 * o, k);
            D.Rect(x - 1 - o, y - g - l - o, 2 + 2 * o, l + 2 * o, k); D.Rect(x - 1 - o, y + g - o, 2 + 2 * o, l + 2 * o, k);
        }
    }

    public void AimStatus(string text, bool locked) =>
        D.Text(D.Width * .5f, D.Height * .5f + 34 * _s, text, _font, locked ? Settings.ColVisible.Rgba : Theme.Rgb(240, 110, 80), Align.Center, true);

    public void AimCircle(uint c) => D.Circle(D.Width * .5f, D.Height * .5f, Settings.AimFov * _s, 1.2f, DrawList.Alpha(c, .5f));
}
