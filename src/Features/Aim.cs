using System;
using EFT;
using Overseer.Config;
using Overseer.Game;
using Overseer.UI;
using UnityEngine;

namespace Overseer.Features;

internal static class Aim
{
    private static Contact _locked;

    public static void Update(Raid raid, Player.FirearmController gun, float scale, float now, float dt)
    {
        if (!Settings.AimAssist || gun == null || raid.Camera == null || !Input.GetKey(Settings.AimKey)) { _locked = null; return; }
        var view = View.From(raid.Camera);

        // Stay on one target while the key is held rather than flicking between two; the radius only matters for the first pick
        if (_locked == null || !raid.Contacts.Contains(_locked) || !Usable(raid, _locked, view, float.MaxValue, now, out _))
            _locked = Pick(raid, view, Settings.AimFov * scale, now);
        if (_locked == null) return;

        var point = Point(_locked);
        if (Settings.AimLead)
        {
            var speed = gun.Weapon?.CurrentAmmoTemplate?.InitialSpeed ?? 0f;
            if (speed > 1f)
            {
                var v = _locked.Player.Velocity;
                var time = Vec.Distance(view.Pos, point) / speed;
                point = new Vector3 { x = point.x + v.x * time, y = point.y + v.y * time, z = point.z + v.z * time };
            }
        }

        float x = point.x - view.Pos.x, y = point.y - view.Pos.y, z = point.z - view.Pos.z;
        var yaw = MathF.Atan2(x, z) * 180f / MathF.PI;
        var pitch = -MathF.Atan2(y, MathF.Sqrt(x * x + z * z)) * 180f / MathF.PI;
        var from = raid.Me.MovementContext.Rotation;
        var dy = MathF.IEEERemainder(yaw - from.x, 360f);
        var dp = pitch - from.y;
        var k = Settings.AimSmooth <= 0f ? 1f : 1f - MathF.Exp(-dt * 60f / Settings.AimSmooth);
        raid.Me.MovementContext.Rotation = new Vector2 { x = from.x + dy * k, y = from.y + dp * k };
    }

    private static Vector3 Point(Contact t) => (Settings.AimTarget == AimBone.Head ? t.Head : t.Chest).position;

    private static bool Usable(Raid raid, Contact t, in View view, float radius, float now, out float off)
    {
        off = float.MaxValue;
        if (t.Head == null || t.Chest == null) return false;
        var point = Point(t);
        if (Vec.Distance(view.Pos, point) > Settings.AimRange || !view.Project(point, out var s) || !view.OnScreen(s)) return false;
        float dx = s.X - Screen.width * .5f, dy = s.Y - Screen.height * .5f;
        off = MathF.Sqrt(dx * dx + dy * dy);
        if (off > radius) return false;
        if (!Settings.AimVisibleOnly) return true;
        raid.Sight(t, view.Pos, t.Head.position, now);
        return t.Visible;
    }

    private static Contact Pick(Raid raid, in View view, float radius, float now)
    {
        Contact best = null; var bestOff = float.MaxValue;
        foreach (var t in raid.Contacts)
            if (Usable(raid, t, view, radius, now, out var off) && off < bestOff) { best = t; bestOff = off; }
        return best;
    }
}
