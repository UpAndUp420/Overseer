using System;
using System.Diagnostics;
using EFT.InputSystem;
using Overseer.Config;
using Overseer.Features;
using Overseer.Game;
using Overseer.Render;
using Overseer.UI;
using UnityEngine;

namespace Overseer;

/// <summary>Ties everything together: input and game changes in Update, drawing right before the UI renders.</summary>
public sealed class Driver : MonoBehaviour
{
    public Driver(IntPtr pointer) : base(pointer) { }

    internal static readonly Raid Raid = new();
    // Still true on the frame the menu closes, so the Esc that closed it does not also reach the game
    internal static bool MenuOpen => Menu.Open || _openFrame >= Time.frameCount - 1;

    private static readonly Menu Menu = new();
    private static readonly Finds Finds = new();
    private static readonly Overlay Overlay = new();
    private static readonly Cheats Cheats = new(Raid);
    private static CanvasHost _host;
    private static UiInput _input;
    private static readonly P2[] Bones = new P2[Skel.Count];
    private static KeyCode[] _keys;
    private static bool _hidden, _cursorHeld;
    private static float _nextPatches, _cost, _updateMs, _errorAt = -60;
    private static int _drawnFrame = -1, _openFrame = -10;
    private static CursorLockMode _lockBefore;
    private static bool _visibleBefore;

    public void Awake()
    {
        Raid.Changed += () => { Finds.Reset(); Cheats.Reset(); };
        Menu.UnlockDoors = UnlockDoors;
        Patches.Input();
        // Fires after every LateUpdate, camera included, and right before the canvas is rendered
        Canvas.add_willRenderCanvases((Action)Draw);
    }

    private static float Scale => Settings.UiScale * Math.Max(.75f, Screen.height / 1080f);

    public void Update()
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            ReadInput();
            var now = Time.unscaledTime;
            if (now >= _nextPatches) { _nextPatches = now + .25f; Patches.Sync(); }
            Raid.Update(now);
            if (Raid.Active)
            {
                Finds.Update(Raid, now);
                var gun = Raid.Gun;
                Cheats.Update(now, gun);
                if (!Menu.Open) Aim.Update(Raid, gun, Scale, Time.deltaTime);
            }
        }
        catch (Exception e) { Report(e); }
        _updateMs = Ms(start);
    }

    public void LateUpdate()
    {
        try
        {
            if (Raid.Active) Cheats.LateFly(Time.deltaTime, !Menu.Open);
            if (Menu.Open)
            {
                _openFrame = Time.frameCount;
                if (!_cursorHeld) { _cursorHeld = true; _lockBefore = Cursor.lockState; _visibleBefore = Cursor.visible; }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_cursorHeld)
            {
                _cursorHeld = false;
                Cursor.lockState = _lockBefore;
                Cursor.visible = _visibleBefore;
            }
        }
        catch (Exception e) { Report(e); }
    }

    public void OnApplicationQuit() => Settings.Save();

    private static void ReadInput()
    {
        if (!Menu.Gui.WantsKey && !Menu.Gui.WantsText)
        {
            if (Input.GetKeyDown(Settings.MenuKey)) Menu.SetOpen(!Menu.Open);
            else if (Menu.Open && Input.GetKeyDown(KeyCode.Escape)) Menu.SetOpen(false);
            if (Pressed(Settings.PanicKey)) _hidden = !_hidden;
            if (Raid.Active && Pressed(Settings.FlyKey))
            {
                Settings.Fly.Value = !Settings.Fly.Value;
                Menu.Notify(Settings.Fly ? "Fly on" : "Fly off");
            }
            if (Raid.Active && Pressed(Settings.UnlockKey)) UnlockDoors();
        }
        if (!Menu.Open) return;

        var m = Input.mousePosition;
        _input.X = m.x; _input.Y = Screen.height - m.y;
        _input.Down = Input.GetMouseButton(0);
        _input.Pressed |= Input.GetMouseButtonDown(0);
        _input.Released |= Input.GetMouseButtonUp(0);
        _input.Wheel += Input.mouseScrollDelta.y;
        if (Menu.Gui.WantsText) _input.Typed += Input.inputString;
        if (Menu.Gui.WantsKey && Input.anyKeyDown)
        {
            _keys ??= Enum.GetValues<KeyCode>();
            foreach (var k in _keys) if (k != KeyCode.None && k < KeyCode.JoystickButton0 && Input.GetKeyDown(k)) { _input.Key = k; break; }
        }
    }

    private static bool Pressed(KeyCode k) => k != KeyCode.None && Input.GetKeyDown(k);

    private static void UnlockDoors()
    {
        if (!Raid.Active) { Menu.Notify("Only works in a raid"); return; }
        var n = Cheats.UnlockDoors(5f);
        Menu.Notify(n == 0 ? "No locked doors within 5 m" : n == 1 ? "Unlocked 1 door" : $"Unlocked {n} doors");
    }

    private static void Draw()
    {
        if (_drawnFrame == Time.frameCount) return;
        _drawnFrame = Time.frameCount;
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (_host is not { Alive: true }) _host = new CanvasHost();
            _host.BlockClicks(Menu.Open);
            var d = _host.Begin();
            if (!_hidden && Raid.Active && Raid.Camera != null) DrawRaid(d);
            _input.Dt = Time.unscaledDeltaTime;
            Menu.CostMs = _cost;
            Menu.Draw(d, _input, Scale);
            _input = new UiInput { X = _input.X, Y = _input.Y, Down = _input.Down };
            _host.Submit();
        }
        catch (Exception e) { Report(e); }
        _cost += (_updateMs + Ms(start) - _cost) * .05f;
    }

    private static void DrawRaid(DrawList d)
    {
        var view = View.From(Raid.Camera);
        var now = Time.unscaledTime;
        Overlay.Begin(d, Scale);

        // Flattened heading for the radar and off-screen arrows
        float fx = view.Forward.x, fz = view.Forward.z, fl = MathF.Max(1e-4f, MathF.Sqrt(fx * fx + fz * fz));
        fx /= fl; fz /= fl;

        var alive = 0; var nearest = float.MaxValue;
        var needPlayers = Settings.Esp || Settings.Radar || Settings.Hud || Settings.AimAssist;
        if (needPlayers)
            foreach (var t in Raid.Contacts)
            {
                if (t.Root == null) continue;
                t.Position = t.Root.position;
                t.Distance = Vec.Distance(view.Pos, t.Position);
                alive++;
                nearest = MathF.Min(nearest, t.Distance);
                if (Settings.Esp && t.Distance <= Settings.EspRange) DrawTarget(t, view, now, fx, fz);
                else if (Settings.AimAssist && t.Bones != null) Raid.Sight(t, view.Pos, t.Bones[Skel.Head].position, now);
            }

        if (Settings.Loot || Settings.Containers || Settings.Corpses)
            foreach (var f in Finds.Items)
            {
                var dist = Vec.Distance(view.Pos, f.Position);
                if (dist > Settings.LootRange || !view.Project(f.Position, out var s) || !view.OnScreen(s)) continue;
                Overlay.Label(new LabelView { X = s.X, Y = s.Y, Distance = dist, Title = f.Title ?? "?", Detail = f.Detail, Color = f.Color });
            }

        if (Settings.Exfils)
            foreach (var e in Finds.Exits)
                if (view.Project(e.Position, out var s) && view.OnScreen(s))
                    Overlay.Label(new LabelView { X = s.X, Y = s.Y, Distance = Vec.Distance(view.Pos, e.Position), Title = e.Name, Detail = e.State, Color = e.Open ? Settings.ColExfil.Rgba : Settings.ColExfilClosed.Rgba });

        if (Settings.Grenades) DrawGrenades(view);
        Overlay.FlushLabels();

        if (Settings.Radar)
        {
            Overlay.BeginRadar();
            if (Settings.RadarExfils)
                foreach (var e in Finds.Exits) Blip(e.Position, e.Open ? Settings.ColExfil.Rgba : Settings.ColExfilClosed.Rgba, true);
            foreach (var t in Raid.Contacts) Blip(t.Position, t.Color, false);
            Overlay.EndRadar();
        }

        if (Settings.Hud)
        {
            var mag = Raid.Gun?.Weapon?.GetCurrentMagazine();
            Overlay.Hud(mag?.Count ?? 0, mag?.MaxCount ?? 0, alive, nearest);
        }
        if (Settings.Crosshair) Overlay.Crosshair(Settings.ColCrosshair.Rgba);
        if (Settings.AimAssist && Settings.AimCircle) Overlay.AimCircle(Settings.ColCrosshair.Rgba);

        void Blip(Vector3 p, uint c, bool exfil)
        {
            float x = p.x - view.Pos.x, z = p.z - view.Pos.z;
            // Player positions are at the feet, the camera is at eye height
            Overlay.Blip(x * fz - z * fx, x * fx + z * fz, p.y - (view.Pos.y - 1.6f), c, exfil);
        }
    }

    private static void DrawTarget(Contact t, in View view, float now, float fx, float fz)
    {
        var headPos = t.Bones != null ? t.Bones[Skel.Head].position : new Vector3 { x = t.Position.x, y = t.Position.y + 1.65f, z = t.Position.z };
        if (Settings.VisibleCheck || Settings.AimAssist) Raid.Sight(t, view.Pos, headPos, now);

        var top = new Vector3 { x = headPos.x, y = headPos.y + .22f, z = headPos.z };
        if (!view.Project(t.Position, out var feet) || !view.Project(top, out var head) || !(view.OnScreen(feet, 60) || view.OnScreen(head, 60)))
        {
            if (!Settings.Arrows) return;
            float x = t.Position.x - view.Pos.x, z = t.Position.z - view.Pos.z;
            Overlay.Arrow(x * fz - z * fx, -(x * fx + z * fz), t.Distance, t.Color);
            return;
        }

        float h = MathF.Abs(feet.Y - head.Y), cx = (feet.X + head.X) * .5f, half = h * .24f;
        var v = new PlayerView
        {
            X0 = cx - half, X1 = cx + half, Y0 = MathF.Min(head.Y, feet.Y), Y1 = MathF.Max(head.Y, feet.Y),
            Name = t.Name, Weapon = t.Weapon, Health = t.HealthLeft, Distance = t.Distance, Color = t.Color,
        };
        if (Settings.Skeleton && t.Bones != null && t.Distance <= Settings.SkeletonRange && h > 12f)
        {
            var ok = true;
            for (var i = 0; i < Skel.Count && ok; i++) ok = view.Project(i == Skel.Head ? headPos : t.Bones[i].position, out Bones[i]);
            if (ok)
            {
                v.Bones = Bones;
                // Prone and leaning bodies are wider than they are tall: grow the box to fit
                foreach (var b in Bones)
                {
                    v.X0 = MathF.Min(v.X0, b.X - 3); v.X1 = MathF.Max(v.X1, b.X + 3);
                    v.Y0 = MathF.Min(v.Y0, b.Y - 3); v.Y1 = MathF.Max(v.Y1, b.Y + 3);
                }
            }
        }
        Overlay.Player(v);
    }

    private static void DrawGrenades(in View view)
    {
        var list = Raid.World.Grenades;
        var n = list == null ? 0 : list.Count;
        for (var i = 0; i < n; i++)
        {
            var g = list.GetByIndex(i);
            if (g == null) continue;
            var p = g.transform.position;
            var dist = Vec.Distance(view.Pos, p);
            if (dist > 60f) continue;
            if (view.Project(p, out var s) && view.OnScreen(s))
                Overlay.Label(new LabelView { X = s.X, Y = s.Y, Distance = dist, Title = "Grenade", Color = Settings.ColGrenade.Rgba });
            else
            {
                var l = view.Local(p);
                Overlay.Arrow(l.x, -l.z, dist, Settings.ColGrenade.Rgba);
            }
        }
    }

    private static float Ms(long since) => (float)Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    /// <summary>A broken feature logs once a minute instead of flooding the log every frame.</summary>
    private static void Report(Exception e)
    {
        if (Time.unscaledTime - _errorAt < 60f) return;
        _errorAt = Time.unscaledTime;
        Plugin.Logger.LogError(e);
    }
}
