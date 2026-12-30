// Renders the menu and a mock raid scene to PNG files, without the game.
// Usage: dotnet run -- <output folder>
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using Overseer.Config;
using Overseer.Render;
using Overseer.UI;
using UnityEngine;

unsafe
{
    const int W = 1600, H = 900, V = DrawList.MaxQuads * 4;
    var dir = args.Length > 0 ? args[0] : ".";
    Directory.CreateDirectory(dir);
    Settings.Load(new ConfigFile(Path.Combine(Path.GetTempPath(), $"overseer-preview-{Environment.ProcessId}.cfg"), false));

    var tex = (uint*)NativeMemory.Alloc(GlyphAtlas.Size * GlyphAtlas.Size, 4);
    var atlas = new GlyphAtlas(tex);
    var pos = (P3*)NativeMemory.Alloc(V, 12); var col = (uint*)NativeMemory.Alloc(V, 4); var uv = (P2*)NativeMemory.Alloc(V, 8);
    var d = new DrawList(pos, col, uv, atlas);
    var fb = new uint[W * H];
    var menu = new Menu(); var overlay = new Overlay();

    void Shot(string name)
    {
        for (var y = 0; y < H; y++) for (var x = 0; x < W; x++)
        {
            var k = y / (float)H; // plain landscape-ish backdrop
            fb[y * W + x] = k < .52f ? Theme.Rgb((int)(120 + 50 * k), (int)(132 + 50 * k), (int)(140 + 40 * k)) : Theme.Rgb((int)(110 - 50 * k), (int)(108 - 45 * k), (int)(82 - 40 * k));
        }
        Raster(); Png(Path.Combine(dir, name + ".png"), fb, W, H);
        Console.WriteLine($"{name}: {d.Quads} quads");
    }

    var idle = new UiInput { X = -10, Y = -10, Dt = .1f };
    menu.CostMs = .21f;
    Scene(); Shot("overlay");
    menu.Open = true;
    for (var p = 0; p < 6; p++)
    {
        menu.Page = p;
        for (var i = 0; i < 3; i++) { d.Begin(W, H); menu.Draw(d, idle, 1f); }
        Shot("menu-" + p);
    }
    // Drive the real input path: click a colour swatch, then drag inside the picker
    menu.Page = 0;
    void Step(float x, float y, bool down, bool press, bool release)
    {
        d.Begin(W, H);
        menu.Draw(d, new UiInput { X = x, Y = y, Down = down, Pressed = press, Released = release, Dt = .1f }, 1f);
    }
    var before = Settings.ColScav.Rgba;
    Step(1157, 508, true, true, false); Step(1157, 508, false, false, true);
    Step(1060, 560, true, true, false); Step(1100, 580, true, false, false);
    Shot("menu-picker"); Step(1100, 580, false, false, true);
    var esp = Settings.Snaplines.Value;
    Step(100, 100, true, true, false); Step(100, 100, false, false, true);
    Step(700, 562, true, true, false); Step(700, 562, false, false, true);
    Console.WriteLine($"picker changed colour: {before != Settings.ColScav.Rgba}, toggle flips: {esp != Settings.Snaplines.Value}");
    menu.Open = false; Settings.Snaplines.Value = false;
    for (var i = 0; i < 300; i++) Scene();
    var sw = Stopwatch.StartNew(); var a0 = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < 1000; i++) Scene();
    Console.WriteLine($"overlay build: {sw.Elapsed.TotalMilliseconds / 1000:0.000} ms/frame, {(GC.GetAllocatedBytesForCurrentThread() - a0) / 1000} bytes/frame");

    void Scene()
    {
        d.Begin(W, H); overlay.Begin(d, 1f);
        overlay.Player(Man(420, 250, 400, "Kaban", "PKM", .82f, 24, Settings.ColBoss.Rgba));
        overlay.Player(Man(720, 380, 190, "Стрелок", "AK-74N", .4f, 61, Settings.ColVisible.Rgba));
        overlay.Player(Man(905, 420, 90, "USEC Reshala_fan", "M4A1", 1f, 133, Settings.ColPmc.Rgba));
        overlay.Player(Man(1010, 440, 44, "Scav", "SKS", 1f, 248, Settings.ColScav.Rgba) with { Bones = null });
        overlay.Label(new LabelView { X = 1120, Y = 640, Distance = 12, Title = "LEDX", Detail = "1,150,000 ₽", Color = Settings.ColLootMatch.Rgba });
        overlay.Label(new LabelView { X = 1150, Y = 630, Distance = 14, Title = "Graphics card", Detail = "215,000 ₽", Color = Settings.ColLootHigh.Rgba });
        overlay.Label(new LabelView { X = 1105, Y = 622, Distance = 19, Title = "Salewa", Detail = "24,000 ₽", Color = Settings.ColLoot.Rgba });
        overlay.Label(new LabelView { X = 640, Y = 690, Distance = 8, Title = "Weapon box", Detail = "3 items, 96,000 ₽", Color = Settings.ColLootHigh.Rgba });
        overlay.Label(new LabelView { X = 200, Y = 500, Distance = 312, Title = "ZB-1011", Detail = "Open", Color = Settings.ColExfil.Rgba });
        overlay.Label(new LabelView { X = 860, Y = 720, Distance = 5, Title = "GRENADE", Color = Settings.ColGrenade.Rgba });
        overlay.FlushLabels();
        overlay.Arrow(-.9f, .35f, 40, Settings.ColPmc.Rgba); overlay.Arrow(.4f, .9f, 180, Settings.ColScav.Rgba);
        overlay.BeginRadar();
        overlay.Blip(-9, 22, 0, Settings.ColBoss.Rgba); overlay.Blip(-3, 60, 4, Settings.ColVisible.Rgba); overlay.Blip(14, 130, 0, Settings.ColPmc.Rgba);
        overlay.Blip(-60, -30, -5, Settings.ColPmc.Rgba); overlay.Blip(-200, 260, 0, Settings.ColExfil.Rgba, true);
        overlay.EndRadar();
        overlay.Hud(7, 30, 14, 24); overlay.Crosshair(Settings.ColCrosshair.Rgba); overlay.AimCircle(Settings.ColCrosshair.Rgba);
    }

    void Raster()
    {
        for (var q = 0; q < d.Quads; q++) { Tri(q * 4, q * 4 + 1, q * 4 + 2); Tri(q * 4, q * 4 + 2, q * 4 + 3); }
    }

    void Tri(int a, int b, int c)
    {
        float ax = pos[a].X, ay = H - pos[a].Y, bx = pos[b].X, by = H - pos[b].Y, cx = pos[c].X, cy = H - pos[c].Y;
        var area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        if (MathF.Abs(area) < 1e-6f) return;
        int x0 = Math.Max(0, (int)MathF.Min(ax, MathF.Min(bx, cx))), x1 = Math.Min(W - 1, (int)MathF.Max(ax, MathF.Max(bx, cx)) + 1);
        int y0 = Math.Max(0, (int)MathF.Min(ay, MathF.Min(by, cy))), y1 = Math.Min(H - 1, (int)MathF.Max(ay, MathF.Max(by, cy)) + 1);
        for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++)
        {
            float px = x + .5f, py = y + .5f;
            var w1 = ((px - ax) * (cy - ay) - (py - ay) * (cx - ax)) / area;
            var w2 = ((bx - ax) * (py - ay) - (by - ay) * (px - ax)) / area;
            var w0 = 1 - w1 - w2;
            // half-open on the shared diagonal so translucent quads are not blended twice
            if (w0 < 0 || w1 < 0 || w2 < 0 || (c - a == 3 && w1 >= 0 && w2 == 0)) continue;
            float u = (uv[a].X * w0 + uv[b].X * w1 + uv[c].X * w2) * GlyphAtlas.Size - .5f, v = (uv[a].Y * w0 + uv[b].Y * w1 + uv[c].Y * w2) * GlyphAtlas.Size - .5f;
            int iu = (int)u, iv = (int)v; float fu = u - iu, fv = v - iv;
            float T(int i, int j) => tex[Math.Clamp(j, 0, 1023) * 1024 + Math.Clamp(i, 0, 1023)] >> 24;
            var ta = ((T(iu, iv) * (1 - fu) + T(iu + 1, iv) * fu) * (1 - fv) + (T(iu, iv + 1) * (1 - fu) + T(iu + 1, iv + 1) * fu) * fv) / 255f;
            float Ch(int s) => ((col[a] >> s) & 255) * w0 + ((col[b] >> s) & 255) * w1 + ((col[c] >> s) & 255) * w2;
            var al = ta * Ch(24) / 255f; if (al <= 0) continue;
            var o = fb[y * W + x]; uint r = 0xFF000000;
            for (var s = 0; s < 24; s += 8) r |= (uint)Math.Clamp(((o >> s) & 255) * (1 - al) + Ch(s) * al + .5f, 0, 255) << s;
            fb[y * W + x] = r;
        }
    }
}

static PlayerView Man(float cx, float top, float h, string name, string weapon, float hp, float dist, uint c)
{
    P2 B(float x, float y) => new(cx + x * h, top + y * h);
    return new PlayerView
    {
        X0 = cx - h * .24f, X1 = cx + h * .24f, Y0 = top, Y1 = top + h, Name = name, Weapon = weapon, Health = hp, Distance = dist, Color = c,
        Bones = new[] { B(0, .5f), B(0, .26f), B(0, .17f), B(.01f, .11f), B(-.1f, .2f), B(-.16f, .34f), B(-.03f, .36f), B(.1f, .2f), B(.17f, .33f), B(.08f, .34f), B(-.06f, .52f), B(-.09f, .74f), B(-.1f, .97f), B(.06f, .52f), B(.1f, .74f), B(.12f, .97f) },
    };
}

static void Png(string path, uint[] px, int w, int h)
{
    using var raw = new MemoryStream();
    using (var z = new ZLibStream(raw, System.IO.Compression.CompressionLevel.Fastest, true))
        for (var y = 0; y < h; y++) { z.WriteByte(0); z.Write(MemoryMarshal.AsBytes(px.AsSpan(y * w, w))); }
    using var f = File.Create(path);
    f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    void Chunk(string t, byte[] data)
    {
        var b = new byte[4 + data.Length]; System.Text.Encoding.ASCII.GetBytes(t, b); data.CopyTo(b, 4);
        uint crc = ~0u; foreach (var x in b) { crc ^= x; for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; } crc = ~crc;
        Span<byte> n = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(n, data.Length); f.Write(n); f.Write(b);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(n, crc); f.Write(n);
    }
    var ihdr = new byte[13];
    System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, w); System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
    ihdr[8] = 8; ihdr[9] = 6;
    Chunk("IHDR", ihdr); Chunk("IDAT", raw.ToArray()); Chunk("IEND", Array.Empty<byte>());
}
