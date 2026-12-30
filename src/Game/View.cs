using System;
using Overseer.Render;
using UnityEngine;

namespace Overseer.Game;

/// <summary>
/// The camera for one frame. Projection is done here from position, rotation and FOV, which needs four
/// engine calls per frame instead of one per point, and skips the sub-pixel jitter DLSS/TAA adds.
/// </summary>
public struct View
{
    public Vector3 Pos, Right, Up, Forward;
    private float _sx, _sy, _hw, _hh;

    public static View From(Camera cam)
    {
        var t = cam.transform;
        var r = t.rotation;
        float w = Screen.width, h = Screen.height;
        var tan = MathF.Tan(cam.fieldOfView * .5f * MathF.PI / 180f);
        return new View
        {
            Pos = t.position, Right = Rotate(r, 1, 0, 0), Up = Rotate(r, 0, 1, 0), Forward = Rotate(r, 0, 0, 1),
            _hw = w * .5f, _hh = h * .5f, _sy = h * .5f / tan, _sx = w * .5f / (tan * cam.aspect),
        };
    }

    private static Vector3 Rotate(Quaternion q, float x, float y, float z)
    {
        float tx = 2 * (q.y * z - q.z * y), ty = 2 * (q.z * x - q.x * z), tz = 2 * (q.x * y - q.y * x);
        return new Vector3 { x = x + q.w * tx + q.y * tz - q.z * ty, y = y + q.w * ty + q.z * tx - q.x * tz, z = z + q.w * tz + q.x * ty - q.y * tx };
    }

    /// <summary>x = metres right, y = metres up, z = metres ahead, all relative to the view.</summary>
    public readonly Vector3 Local(Vector3 p)
    {
        float x = p.x - Pos.x, y = p.y - Pos.y, z = p.z - Pos.z;
        return new Vector3
        {
            x = x * Right.x + y * Right.y + z * Right.z,
            y = x * Up.x + y * Up.y + z * Up.z,
            z = x * Forward.x + y * Forward.y + z * Forward.z,
        };
    }

    public readonly bool Project(Vector3 p, out P2 s)
    {
        var l = Local(p);
        if (l.z < .1f) { s = default; return false; }
        s = new P2(_hw + l.x / l.z * _sx, _hh - l.y / l.z * _sy);
        return true;
    }

    public readonly bool OnScreen(P2 p, float margin = 0) => p.X > -margin && p.Y > -margin && p.X < 2 * _hw + margin && p.Y < 2 * _hh + margin;
}

internal static class Vec
{
    public static float Distance(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
        return MathF.Sqrt(x * x + y * y + z * z);
    }
}
