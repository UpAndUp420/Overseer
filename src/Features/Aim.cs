using System;
using EFT;
using Overseer.Config;
using Overseer.Game;
using Overseer.UI;
using UnityEngine;

namespace Overseer.Features;

/// <summary>
/// While the key is held: pick the enemy closest to the crosshair, turn onto them and stay there. The hooks in
/// Patches ignore the mouse meanwhile and send bullets at the same point.
/// </summary>
internal static class Aim
{
    private static Contact _locked;
    private static nint _gun;
    private static bool _held;
    private static int _logged;
    private static Vector2 _wrote;
    private static bool _checkWrite;

    public static bool Locked => _locked != null;

    /// <summary>What the lock is doing, shown under the crosshair while the key is held; null otherwise.</summary>
    public static string Status { get; private set; }

    public static void Clear() { _locked = null; Status = null; _held = false; _checkWrite = false; }

    public static void Update(Raid raid, Player.FirearmController gun, float scale, float now, float dt)
    {
        if (!Settings.AimAssist || raid.Camera == null || !Input.GetKey(Settings.AimKey)) { Clear(); return; }
        var first = !_held;
        _held = true;
        if (gun == null) { _locked = null; Say(first, raid, "No gun in hands"); return; }
        _gun = gun.Pointer;
        var view = View.From(raid.Camera);

        // Stay on one target while the key is held rather than flicking between two
        var before = _locked;
        if (_locked != null && (!raid.Contacts.Contains(_locked) || Check(raid, _locked, view, now) != null)) _locked = null;
        if (_locked == null)
        {
            _locked = Pick(raid, view, scale, now, out var why);
            if (_locked == null) { Say(first, raid, why); return; }
        }
        if (_locked != before) Status = "Locked: " + _locked.Name;

        var point = Lead(_locked, Point(_locked), view.Pos, gun.Weapon?.CurrentAmmoTemplate?.InitialSpeed ?? 0f, false);
        float x = point.x - view.Pos.x, y = point.y - view.Pos.y, z = point.z - view.Pos.z;
        var yaw = MathF.Atan2(x, z) * 180f / MathF.PI;
        var pitch = -MathF.Atan2(y, MathF.Sqrt(x * x + z * z)) * 180f / MathF.PI;
        var body = raid.Me.MovementContext;
        var from = body.Rotation;
        if (_checkWrite)
        {
            _checkWrite = false;
            Plugin.Logger.LogInfo($"Aim: view asked {_wrote.x:0.0}/{_wrote.y:0.0}, a frame later {from.x:0.0}/{from.y:0.0}");
        }
        var k = Settings.AimSmooth <= 0f ? 1f : 1f - MathF.Exp(-dt * 60f / Settings.AimSmooth);
        var to = new Vector2 { x = from.x + MathF.IEEERemainder(yaw - from.x, 360f) * k, y = from.y + (pitch - from.y) * k };
        body.Rotation = to;
        if (_locked == before || _logged >= 20) return;
        _logged++; _wrote = to; _checkWrite = true;
        Plugin.Logger.LogInfo($"Aim: locked {_locked.Name} at {Vec.Distance(view.Pos, point):0} m, view was {from.x:0.0}/{from.y:0.0}");
    }

    /// <summary>Points a shot from our own gun at the locked target. Called as the gun fires.</summary>
    public static void Redirect(Player.FirearmController gun, float speed, Vector3 origin, ref Vector3 direction)
    {
        if (_locked == null || !Settings.AimBullets || gun.Pointer != _gun || _locked.Head == null) return;
        var p = Lead(_locked, Point(_locked), origin, speed, true);
        float x = p.x - origin.x, y = p.y - origin.y, z = p.z - origin.z, len = MathF.Sqrt(x * x + y * y + z * z);
        if (len < .05f) return;
        direction = new Vector3 { x = x / len, y = y / len, z = z / len };
    }

    /// <summary>Where the target will be when a bullet gets there; optionally raised to cancel bullet drop.</summary>
    private static Vector3 Lead(Contact t, Vector3 p, Vector3 from, float speed, bool drop)
    {
        if (speed <= 1f) return p;
        var time = Vec.Distance(from, p) / speed;
        if (Settings.AimLead)
        {
            var v = t.Player.Velocity;
            p = new Vector3 { x = p.x + v.x * time, y = p.y + v.y * time, z = p.z + v.z * time };
        }
        if (drop) p.y += 4.905f * time * time;
        return p;
    }

    private static Vector3 Point(Contact t) => (Settings.AimTarget == AimBone.Head ? t.Head : t.Chest).position;

    private static Contact Pick(Raid raid, in View view, float scale, float now, out string why)
    {
        Contact best = null; var bestOff = float.MaxValue;
        bool any = false, covered = false;
        foreach (var t in raid.Contacts)
        {
            if (t.Head == null || t.Chest == null) continue;
            var l = view.Local(Point(t));
            var dist = MathF.Sqrt(l.x * l.x + l.y * l.y + l.z * l.z);
            if (dist > Settings.AimRange) continue;
            any = true;
            if (!InReach(view, Point(t), scale)) continue;
            var off = MathF.Acos(Math.Clamp(l.z / MathF.Max(dist, .01f), -1f, 1f));
            if (off >= bestOff) continue;
            if (Check(raid, t, view, now) != null) { covered = true; continue; }
            best = t; bestOff = off;
        }
        why = best != null ? null : covered ? "Enemy behind cover" : !any ? "No enemy in range"
            : Settings.AimReach == AimReach.Circle ? "No enemy in the circle" : "No enemy on screen";
        return best;
    }

    private static bool InReach(in View view, Vector3 point, float scale)
    {
        if (Settings.AimReach == AimReach.Around) return true;
        if (!view.Project(point, out var s) || !view.OnScreen(s)) return false;
        if (Settings.AimReach == AimReach.Screen) return true;
        float dx = s.X - Screen.width * .5f, dy = s.Y - Screen.height * .5f, r = Settings.AimFov * scale;
        return dx * dx + dy * dy <= r * r;
    }

    /// <summary>Null while the target can be aimed at, otherwise the reason it cannot.</summary>
    private static string Check(Raid raid, Contact t, in View view, float now)
    {
        if (t.Head == null || t.Chest == null) return "gone";
        if (Vec.Distance(view.Pos, Point(t)) > Settings.AimRange) return "range";
        if (!Settings.AimVisibleOnly) return null;
        raid.Sight(t, view.Pos, t.Head.position, now);
        return t.Visible ? null : "cover";
    }

    private static void Say(bool first, Raid raid, string why)
    {
        Status = why;
        if (!first || _logged >= 20) return;
        _logged++;
        Plugin.Logger.LogInfo($"Aim: key pressed, {why} ({raid.Contacts.Count} tracked)");
    }
}
