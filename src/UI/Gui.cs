using System;
using System.Collections.Generic;
using Overseer.Config;
using Overseer.Render;
using UnityEngine;

namespace Overseer.UI;

public struct UiInput
{
    public float X, Y, Wheel, Dt;
    public bool Down, Pressed, Released;
    public string Typed;
    public KeyCode Key; // key pressed this frame, only filled while Gui.WantsKey
}

public static class Theme
{
    public static uint Rgb(int r, int g, int b, int a = 255) => (uint)(r | (g << 8) | (b << 16) | (a << 24));

    // Warm charcoal and bone, after the game's own inventory screens
    public static readonly uint WindowBg = Rgb(17, 17, 15, 250), SidebarBg = Rgb(12, 12, 11), CardBg = Rgb(25, 25, 22),
        Border = Rgb(48, 47, 41), Text = Rgb(226, 222, 207), Muted = Rgb(142, 138, 122), TrackOff = Rgb(56, 55, 48),
        Chip = Rgb(35, 34, 30), White = Rgb(255, 255, 255), Ink = Rgb(18, 17, 14);

    public static uint Accent(float a = 1f) => DrawList.Alpha(Settings.Accent.Rgba, a);
}

public enum Icon { Players, Loot, World, Combat, Self, Settings }

/// <summary>Immediate-mode controls: full-width rows with the label on the left and the control on the right.</summary>
public sealed class Gui
{
    public DrawList D;
    public UiInput In;
    public GlyphAtlas.FontFace Font, Title;
    public float Em;

    private float _x, _y, _w;
    private int _active, _listening, _focus, _popup;
    private float _px, _py, _pw, _ph; // popup rectangle
    private float _hue;
    private ColorSetting _popupColor;
    private float _vx, _vy, _vw, _vh; // visible area; rows outside it ignore the mouse
    private readonly Dictionary<int, float> _anim = new();
    private readonly Dictionary<int, float> _cardHeight = new();
    private float _cardTop; private int _cardId;

    public bool WantsKey => _listening != 0;
    public bool WantsText => _focus != 0;
    public bool Capturing => _active != 0;

    public void Begin(DrawList d, in UiInput input, float scale)
    {
        D = d; In = input;
        Em = MathF.Round(16f * scale);
        Font = d.Atlas.Font((int)Em, false);
        Title = d.Atlas.Font((int)MathF.Round(22f * scale), true);
        if (!In.Down && !In.Released) _active = 0;
    }

    public void Close() { _active = _listening = _focus = _popup = 0; }

    public void Area(float x, float y, float w) { _x = MathF.Round(x); _y = MathF.Round(y); _w = MathF.Round(w); }
    public void Visible(float x, float y, float w, float h) { _vx = x; _vy = y; _vw = w; _vh = h; }
    public float Y => _y;
    public void Space(float em) => _y += Em * em;

    public bool Over(float x, float y, float w, float h, bool popup = false)
    {
        if (!popup && _popup != 0 && In.X >= _px && In.X < _px + _pw && In.Y >= _py && In.Y < _py + _ph) return false;
        if (!popup && (In.X < _vx || In.Y < _vy || In.X >= _vx + _vw || In.Y >= _vy + _vh)) return false;
        return In.X >= x && In.Y >= y && In.X < x + w && In.Y < y + h;
    }

    private bool Click(int id, float x, float y, float w, float h, out bool hovered, bool popup = false)
    {
        hovered = Over(x, y, w, h, popup) && (_active == 0 || _active == id);
        if (hovered && In.Pressed) _active = id;
        if (_active != id || !In.Released) return false;
        _active = 0;
        return hovered;
    }

    private int Id(string label) => HashCode.Combine(_cardId, label.GetHashCode()) | 1;

    private float Ease(int id, float target)
    {
        if (!_anim.TryGetValue(id, out var v)) v = target;
        v += (target - v) * Math.Min(1f, In.Dt * 14f);
        return _anim[id] = v;
    }

    private float TextY(float y, float h) => y + (h - Font.LineHeight) * .5f;

    private void RowLabel(float y, float h, string label, bool hovered) =>
        D.Text(_x, TextY(y, h), label, Font, hovered ? Theme.Text : DrawList.Mix(Theme.Text, Theme.Muted, .25f));

    public void BeginCard(string title)
    {
        _cardId = title.GetHashCode();
        _cardTop = _y;
        _cardHeight.TryGetValue(_cardId, out var h);
        if (h > 0)
        {
            D.Round(_x, _y, _w, h, Em * .2f, Theme.Border);
            D.Round(_x + 1, _y + 1, _w - 2, h - 2, Em * .2f - 1, Theme.CardBg);
        }
        _x += MathF.Round(Em * .9f); _w -= 2 * MathF.Round(Em * .9f); _y = MathF.Round(_y + Em * .7f);
        D.Text(_x, _y, title, Font, Theme.Muted);
        _y = MathF.Round(_y + Em * 1.6f);
    }

    public void EndCard()
    {
        _y = MathF.Round(_y + Em * .5f);
        _x -= MathF.Round(Em * .9f); _w += 2 * MathF.Round(Em * .9f);
        _cardHeight[_cardId] = _y - _cardTop;
        _y = MathF.Round(_y + Em * .75f);
    }

    public void Toggle(string label, Setting<bool> s)
    {
        float h = Em * 1.55f, y = _y;
        var id = Id(label);
        if (Click(id, _x, y, _w, h, out var hover)) s.Value = !s.Value;
        var t = Ease(id, s.Value ? 1f : 0f);
        RowLabel(y, h, label, hover);
        float sw = MathF.Round(Em * 2.1f), sh = MathF.Round(Em * 1.15f), x = MathF.Round(_x + _w - sw), top = MathF.Round(y + (h - sh) * .5f);
        D.Round(x, top, sw, sh, Em * .15f, DrawList.Mix(Theme.TrackOff, Theme.Accent(), t));
        var knob = sh - 6;
        D.Round(x + 3 + (sw - sh) * t, top + 3, knob, knob, 1.5f, DrawList.Mix(Theme.Muted, Theme.Ink, t));
        _y = MathF.Round(_y + h + Em * .3f);
    }

    public void Slider(string label, Setting<float> s, float min, float max, string format, float step = 1f)
    {
        var v = s.Value;
        if (SliderCore(label, ref v, min, max, v.ToString(format))) s.Value = MathF.Round(v / step) * step;
    }

    public void Price(string label, Setting<int> s, int max)
    {
        var v = MathF.Sqrt(s.Value / (float)max); // square scale: fine control where prices are low
        if (SliderCore(label, ref v, 0f, 1f, s.Value == 0 ? "Everything" : $"{s.Value:N0} ₽"))
            s.Value = (int)MathF.Round(v * v * max / 1000f) * 1000;
    }

    private bool SliderCore(string label, ref float v, float min, float max, string text)
    {
        var id = Id(label);
        D.Text(_x, _y, label, Font, Theme.Text);
        D.Text(_x + _w, _y, text, Font, Theme.Muted, Align.Right);
        float r = Em * .38f, top = _y + Em * 1.25f, x0 = _x + r, x1 = _x + _w - r, y = top + Em * .5f;
        Click(id, _x, top, _w, Em, out var hover);
        var active = _active == id;
        var changed = false;
        if (active)
        {
            v = min + Math.Clamp((In.X - x0) / (x1 - x0), 0f, 1f) * (max - min);
            changed = true;
        }
        var knob = x0 + (x1 - x0) * Math.Clamp((v - min) / (max - min), 0f, 1f);
        D.Round(x0, y - 2, x1 - x0, 4, 2, Theme.TrackOff);
        D.Round(x0, y - 2, knob - x0, 4, 2, Theme.Accent());
        if (active || hover) r *= 1.15f;
        D.Round(knob - 3, y - r * 1.25f, 6, r * 2.5f, 1.5f, active || hover ? Theme.White : Theme.Text);
        _y = MathF.Round(top + Em * 1.35f);
        return changed;
    }

    public void Segmented<T>(string label, Setting<T> s, params (string Name, T Value)[] options)
    {
        D.Text(_x, _y, label, Font, Theme.Text);
        float top = _y + Em * 1.4f, h = Em * 1.6f, w = _w / options.Length;
        D.Round(_x, top, _w, h, Em * .15f, Theme.Chip);
        for (var i = 0; i < options.Length; i++)
        {
            var x = _x + w * i;
            var on = EqualityComparer<T>.Default.Equals(s.Value, options[i].Value);
            if (Click(Id(label) + 2 * (i + 1), x, top, w, h, out var hover)) s.Value = options[i].Value;
            if (on) D.Round(x + 2, top + 2, w - 4, h - 4, Em * .1f, Theme.Accent());
            D.Text(x + w * .5f, TextY(top, h), options[i].Name, Font, on ? Theme.Ink : hover ? Theme.Text : Theme.Muted, Align.Center);
        }
        _y = MathF.Round(top + h + Em * .5f);
    }

    public void Keybind(string label, Setting<KeyCode> s, bool required = false)
    {
        float h = Em * 1.55f, y = _y;
        var id = Id(label);
        var clicked = Click(id, _x, y, _w, h, out var hover);
        var listening = _listening == id;
        if (listening && In.Key != KeyCode.None)
        {
            if (In.Key is KeyCode.Backspace or KeyCode.Delete) { if (!required) s.Value = KeyCode.None; }
            else if (In.Key is not (KeyCode.Escape or KeyCode.Mouse0)) s.Value = In.Key;
            _listening = 0;
        }
        else if (clicked) _listening = id;
        RowLabel(y, h, label, hover);
        var name = listening ? "Press a key..." : KeyName(s.Value);
        float cw = Math.Max(Font.Measure(name) + Em * 1.2f, Em * 4f), ch = Em * 1.25f, x = _x + _w - cw, top = y + (h - ch) * .5f;
        D.Round(x, top, cw, ch, Em * .15f, listening ? Theme.Accent() : Theme.Border);
        D.Round(x + 1, top + 1, cw - 2, ch - 2, Em * .15f - 1, Theme.Chip);
        D.Text(x + cw * .5f, TextY(top, ch), name, Font, s.Value != KeyCode.None || listening ? Theme.Text : Theme.Muted, Align.Center);
        _y = MathF.Round(_y + h + Em * .3f);
    }

    public static string KeyName(KeyCode k) => k switch
    {
        KeyCode.None => "None",
        >= KeyCode.Mouse0 and <= KeyCode.Mouse6 => "Mouse " + (k - KeyCode.Mouse0 + 1),
        >= KeyCode.Alpha0 and <= KeyCode.Alpha9 => ((int)(k - KeyCode.Alpha0)).ToString(),
        _ => k.ToString(),
    };

    public void TextBox(string label, Setting<string> s, string hint)
    {
        var id = Id(label);
        D.Text(_x, _y, label, Font, Theme.Text);
        float top = _y + Em * 1.4f, h = Em * 1.8f;
        if (Click(id, _x, top, _w, h, out _)) _focus = id;
        else if (In.Pressed && _focus == id && !Over(_x, top, _w, h)) _focus = 0;
        var focused = _focus == id;
        if (focused && !string.IsNullOrEmpty(In.Typed))
        {
            var v = s.Value;
            foreach (var c in In.Typed)
            {
                if (c == '\b') { if (v.Length > 0) v = v[..^1]; }
                else if (c is '\n' or '\r') _focus = 0;
                else if (!char.IsControl(c) && v.Length < 80) v += c;
            }
            s.Value = v;
        }
        D.Round(_x, top, _w, h, Em * .15f, focused ? Theme.Accent() : Theme.Border);
        D.Round(_x + 1, top + 1, _w - 2, h - 2, Em * .15f - 1, Theme.Chip);
        var empty = s.Value.Length == 0;
        ReadOnlySpan<char> shown = empty && !focused ? hint : s.Value;
        while (shown.Length > 0 && Font.Measure(shown) > _w - Em * 1.5f) shown = shown[1..];
        var w = D.Text(_x + Em * .6f, TextY(top, h), shown, Font, empty ? Theme.Muted : Theme.Text);
        if (focused) D.Rect(_x + Em * .6f + w + 2, top + h * .25f, 1.5f, h * .5f, Theme.Accent());
        _y = MathF.Round(top + h + Em * .5f);
    }

    public bool Button(string label)
    {
        float h = Em * 1.9f, w = _w;
        var clicked = Click(Id(label), _x, _y, w, h, out var hover);
        D.Round(_x, _y, w, h, Em * .15f, Theme.Accent(hover ? In.Down ? .75f : 1f : .88f));
        D.Text(_x + w * .5f, TextY(_y, h), label, Font, Theme.Ink, Align.Center);
        _y = MathF.Round(_y + h + Em * .4f);
        return clicked;
    }

    public void Color(string label, ColorSetting c)
    {
        float h = Em * 1.55f, sw = MathF.Round(Em * 1.15f), x = MathF.Round(_x + _w - sw), y = MathF.Round(_y + (h - sw) * .5f);
        var id = Id(label);
        RowLabel(_y, h, label, false);
        D.Round(x, y, sw, sw, Em * .1f, Theme.Border);
        D.Round(x + 1, y + 1, sw - 2, sw - 2, Em * .1f - 1, c.Rgba);
        if (Click(id, _x, _y, _w, h, out _))
        {
            _popup = _popup == id ? 0 : id;
            _popupColor = c;
            ToHsv(c.Rgba, out _hue, out _, out _);
            _pw = Em * 14f; _ph = Em * 10f;
            _px = Math.Min(x + sw - _pw, D.Width - _pw - 8);
            _py = Math.Min(y + sw + 6, D.Height - _ph - 8);
        }
        _y = MathF.Round(_y + h + Em * .3f);
    }

    /// <summary>Draw after everything else so the colour picker lands on top.</summary>
    public void Popups()
    {
        if (_popup == 0) return;
        if (In.Pressed && !Over(_px, _py, _pw, _ph, true)) { _popup = 0; return; }
        D.Shadow(_px, _py + 4, _pw, _ph, Em, Theme.Rgb(0, 0, 0, 160));
        D.Round(_px, _py, _pw, _ph, Em * .2f, Theme.Border);
        D.Round(_px + 1, _py + 1, _pw - 2, _ph - 2, Em * .2f - 1, Theme.SidebarBg);

        float pad = Em * .7f, x = _px + pad, y = _py + pad, s = _ph - 2 * pad, w = _pw - 3 * pad - Em;
        ToHsv(_popupColor.Rgba, out _, out var sat, out var val);
        var pure = FromHsv(_hue, 1, 1);
        D.Gradient(x, y, w, s, Theme.White, pure, pure, Theme.White);
        D.Gradient(x, y, w, s, 0, 0, 0xFF000000, 0xFF000000);
        float hx = x + w + pad;
        for (var i = 0; i < 6; i++)
        {
            uint a = FromHsv(i / 6f, 1, 1), b = FromHsv((i + 1) / 6f, 1, 1);
            D.Gradient(hx, y + s * i / 6f, Em, s / 6f, a, a, b, b);
        }
        Click(-2, x, y, w, s, out _, true);
        Click(-4, hx, y, Em, s, out _, true);
        if (_active == -2)
        {
            sat = Math.Clamp((In.X - x) / w, 0f, 1f); val = 1f - Math.Clamp((In.Y - y) / s, 0f, 1f);
            _popupColor.Set(FromHsv(_hue, sat, val));
        }
        if (_active == -4)
        {
            _hue = Math.Clamp((In.Y - y) / s, 0f, .999f);
            _popupColor.Set(FromHsv(_hue, sat, val));
        }
        D.Circle(x + sat * w, y + (1 - val) * s, Em * .32f, 2f, Theme.White);
        D.Rect(hx - 2, y + _hue * s - 1, Em + 4, 3, Theme.White);
    }

    private static void ToHsv(uint c, out float h, out float s, out float v)
    {
        float r = (c & 0xFF) / 255f, g = ((c >> 8) & 0xFF) / 255f, b = ((c >> 16) & 0xFF) / 255f;
        v = MathF.Max(r, MathF.Max(g, b));
        var d = v - MathF.Min(r, MathF.Min(g, b));
        s = v <= 0 ? 0 : d / v;
        h = d <= 0 ? 0 : v == r ? (g - b) / d / 6f : v == g ? ((b - r) / d + 2f) / 6f : ((r - g) / d + 4f) / 6f;
        if (h < 0) h += 1f;
    }

    private static uint FromHsv(float h, float s, float v)
    {
        float F(float n) { var k = (n + h * 6f) % 6f; return v - v * s * Math.Clamp(Math.Min(k, 4f - k), 0f, 1f); }
        return Theme.Rgb((int)(F(5) * 255 + .5f), (int)(F(3) * 255 + .5f), (int)(F(1) * 255 + .5f));
    }

    public void Note(string text)
    {
        ReadOnlySpan<char> rest = text;
        while (rest.Length > 0)
        {
            int end = rest.Length, cut = 0;
            var w = 0f;
            for (var i = 0; i < rest.Length; i++)
            {
                if (rest[i] == ' ') cut = i;
                w += Font.Get(rest[i]).Advance;
                if (w <= _w) continue;
                end = cut > 0 ? cut : Math.Max(1, i);
                break;
            }
            D.Text(_x, _y, rest[..end], Font, Theme.Muted);
            _y += Em * 1.25f;
            rest = rest[end..].TrimStart(' ');
        }
        _y += Em * .2f;
    }

    public bool Nav(string label, Icon icon, bool selected)
    {
        var h = Em * 2.2f;
        _cardId = 0;
        var clicked = Click(Id(label), _x, _y, _w, h, out var hover);
        if (selected)
        {
            D.Rect(_x, _y, _w, h, Theme.CardBg);
            D.Rect(_x, _y, 3, h, Theme.Accent());
        }
        else if (hover) D.Rect(_x, _y, _w, h, Theme.Rgb(255, 255, 255, 8));
        var c = selected || hover ? Theme.Text : Theme.Muted;
        DrawIcon(icon, _x + Em * 1.35f, _y + h * .5f, Em, c);
        D.Text(_x + Em * 2.6f, TextY(_y, h), label, Font, selected ? Theme.Text : c);
        _y = MathF.Round(_y + h + Em * .25f);
        return clicked;
    }

    public void DrawIcon(Icon icon, float x, float y, float s, uint c)
    {
        var t = Math.Max(1.5f, s * .11f);
        switch (icon)
        {
            case Icon.Players: // head and shoulders inside corner brackets
                D.Disc(x, y - s * .14f, s * .17f, c);
                D.Round(x - s * .27f, y + s * .08f, s * .54f, s * .28f, s * .13f, c);
                for (var i = -1; i <= 1; i += 2)
                for (var j = -1; j <= 1; j += 2)
                {
                    float cx = x + i * s * .52f, cy = y + j * s * .52f;
                    D.Line(cx, cy, cx - i * s * .22f, cy, t, c); D.Line(cx, cy, cx, cy - j * s * .22f, t, c);
                }
                break;
            case Icon.Loot: // crate
                D.Frame(x - s * .46f, y - s * .36f, s * .92f, s * .74f, t, c);
                D.Rect(x - s * .46f, y - s * .1f, s * .92f, t, c);
                D.Rect(x - s * .1f, y - s * .16f, s * .2f, s * .22f, c);
                break;
            case Icon.World: // radar
                D.Circle(x, y, s * .48f, t, c); D.Circle(x, y, s * .2f, t, c);
                D.Line(x, y, x + s * .34f, y - s * .34f, t, c);
                break;
            case Icon.Combat: // crosshair
                D.Circle(x, y, s * .36f, t, c);
                D.Line(x - s * .55f, y, x - s * .18f, y, t, c); D.Line(x + s * .18f, y, x + s * .55f, y, t, c);
                D.Line(x, y - s * .55f, x, y - s * .18f, t, c); D.Line(x, y + s * .18f, x, y + s * .55f, t, c);
                break;
            case Icon.Self: // medical cross
                D.Round(x - s * .14f, y - s * .46f, s * .28f, s * .92f, 2, c);
                D.Round(x - s * .46f, y - s * .14f, s * .92f, s * .28f, 2, c);
                break;
            case Icon.Settings: // gear
                D.Circle(x, y, s * .26f, t, c);
                for (var i = 0; i < 8; i++)
                {
                    var (sn, cs) = MathF.SinCos(i * MathF.PI / 4f);
                    D.Disc(x + cs * s * .44f, y + sn * s * .44f, s * .09f, c);
                }
                break;
        }
    }
}
