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

    public static void Update(Raid raid, Player.FirearmController gun, float scale, float dt)
    {
        if (!Settings.AimAssist || gun == null || raid.Camera == null || !Input.GetKey(Settings.AimKey)) { _locked = null; return; }
        var view = View.From(raid.Camera);

        // Stay on one target while the key is held rather than flicking between two
        if (_locked == null || !raid.Contacts.Contains(_locked) || !Usable(_locked, view, scale, out _)) _locked = Pick(raid, view, scale);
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
        var now = raid.Me.MovementContext.Rotation;
        var dy = MathF.IEEERemainder(yaw - now.x, 360f);
        var dp = pitch - now.y;
        var k = Settings.AimSmooth <= 0f ? 1f : 1f - MathF.Exp(-dt * 60f / Settings.AimSmooth);
        raid.Me.MovementContext.Rotation = new Vector2 { x = now.x + dy * k, y = now.y + dp * k };
    }

    private static Vector3 Point(Contact t) => t.Bones[Settings.AimTarget == AimBone.Head ? Skel.Head : Skel.Spine].position;

    private static bool Usable(Contact t, in View view, float scale, out float off)
    {
        off = float.MaxValue;
        if (t.Bones == null || t.Distance > Settings.AimRange || (Settings.AimVisibleOnly && !t.Visible)) return false;
        if (!view.Project(Point(t), out var s)) return false;
        float dx = s.X - Screen.width * .5f, dy = s.Y - Screen.height * .5f;
        off = MathF.Sqrt(dx * dx + dy * dy);
        return off <= Settings.AimFov * scale;
    }

    private static Contact Pick(Raid raid, in View view, float scale)
    {
        Contact best = null; var bestOff = float.MaxValue;
        foreach (var t in raid.Contacts)
            if (Usable(t, view, scale, out var off) && off < bestOff) { best = t; bestOff = off; }
        return best;
    }
}
