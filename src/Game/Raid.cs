using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Overseer.Config;
using Overseer.UI;
using UnityEngine;

namespace Overseer.Game;

public enum Kind { Pmc, Scav, Boss, Guard, Raider, Other }

public sealed class Contact
{
    public Player Player;
    public Transform Root;
    public Transform[] Bones;          // Skel order; null until the body has loaded
    public IHealthController Health;
    public string Name, Weapon;
    public Kind Kind;
    public float HealthLeft = 1f, Distance, NextSlow, NextSight;
    public bool Visible;
    public int Seen;
    public Vector3 Position;

    public uint Color => Settings.VisibleCheck && Visible ? Settings.ColVisible.Rgba : Kind switch
    {
        Kind.Pmc => Settings.ColPmc.Rgba, Kind.Scav => Settings.ColScav.Rgba, Kind.Boss => Settings.ColBoss.Rgba,
        Kind.Guard => Settings.ColGuard.Rgba, Kind.Raider => Settings.ColRaider.Rgba, _ => Settings.ColOther.Rgba,
    };
}

/// <summary>Tracks the current raid. The bot list refreshes five times a second; bone positions are read per frame.</summary>
public sealed class Raid
{
    public GameWorld World;
    public Player Me;
    public Camera Camera;
    public nint MyHealth;              // native pointer of our health controller, for cheap checks inside patches
    public readonly List<Contact> Contacts = new();
    public bool Active => Me != null;

    private readonly Dictionary<nint, Contact> _byPointer = new();
    private nint _worldPointer;
    private float _nextList;
    private int _stamp, _sightMask;

    /// <summary>Raised when a raid starts or ends.</summary>
    public event Action Changed;

    public void Update(float now)
    {
        var world = Singleton<GameWorld>.Instance;
        var pointer = world == null ? 0 : world.Pointer;
        if (pointer != _worldPointer)
        {
            _worldPointer = pointer;
            Reset();
            Changed?.Invoke();
        }
        if (pointer == 0) return;
        World = world;

        if (now < _nextList) return;
        _nextList = now + .2f;

        // The hideout also has a GameWorld and a player; nothing here applies to it
        var me = world.TryCast<HideoutGameWorld>() != null ? null : world.MainPlayer;
        if (me == null) { Me = null; MyHealth = 0; return; }
        Me = me;
        MyHealth = me.ActiveHealthController?.Pointer ?? 0;
        Camera = CameraManager.Exist ? CameraManager.Instance.Camera : null;
        if (Camera == null) Camera = Camera.main;
        RefreshTargets(now);
    }

    private void Reset()
    {
        World = null; Me = null; Camera = null; MyHealth = 0; _nextList = 0;
        Contacts.Clear(); _byPointer.Clear();
    }

    private void RefreshTargets(float now)
    {
        _stamp++;
        var players = World.AllAlivePlayersList;
        var n = players == null ? 0 : players.Count;
        for (var i = 0; i < n; i++)
        {
            var p = players[i];
            if (p == null || p.Pointer == Me.Pointer) continue;
            if (!_byPointer.TryGetValue(p.Pointer, out var t))
            {
                t = Create(p);
                if (t == null) continue;
                _byPointer[p.Pointer] = t;
                Contacts.Add(t);
            }
            t.Seen = _stamp;
            if (now >= t.NextSlow) Slow(t, now);
        }
        for (var i = Contacts.Count - 1; i >= 0; i--)
        {
            if (Contacts[i].Seen == _stamp) continue;
            _byPointer.Remove(Contacts[i].Player.Pointer);
            Contacts.RemoveAt(i);
        }
    }

    private static Contact Create(Player p)
    {
        var info = p.Profile?.Info;
        var root = p.PlayerBones == null ? null : p.PlayerBones.BodyTransform?.Original;
        if (info == null || root == null) return null;
        var role = info.Settings?.Role ?? WildSpawnType.assault;
        var kind = Classify(info.Side, role);
        return new Contact { Player = p, Root = root, Kind = kind, Health = p.HealthController, Name = Name(info, kind, role) };
    }

    private static Kind Classify(EPlayerSide side, WildSpawnType role)
    {
        if (side is EPlayerSide.Usec or EPlayerSide.Bear) return Kind.Pmc;
        var s = role.ToString();
        if (s.StartsWith("boss", StringComparison.Ordinal) || role is WildSpawnType.sectantPriest) return Kind.Boss;
        if (s.StartsWith("follower", StringComparison.Ordinal)) return Kind.Guard;
        if (role is WildSpawnType.pmcBot or WildSpawnType.exUsec or WildSpawnType.blackDivision) return Kind.Raider;
        return role is WildSpawnType.assault or WildSpawnType.marksman or WildSpawnType.cursedAssault or WildSpawnType.assaultGroup ? Kind.Scav : Kind.Other;
    }

    private static string Name(ProfileInfo info, Kind kind, WildSpawnType role) => kind switch
    {
        Kind.Pmc => $"{info.Side.ToString().ToUpperInvariant()} {info.Nickname}",
        Kind.Scav => role == WildSpawnType.marksman ? "Sniper scav" : "Scav",
        Kind.Guard => "Guard",
        Kind.Raider => role switch { WildSpawnType.exUsec => "Rogue", WildSpawnType.blackDivision => "Black Division", _ => "Raider" },
        Kind.Boss => string.IsNullOrEmpty(info.Nickname) ? "Boss" : info.Nickname,
        _ => role.ToString() switch
        {
            var r when r.StartsWith("sectant", StringComparison.Ordinal) => "Cultist",
            var r when r.StartsWith("infected", StringComparison.Ordinal) => "Infected",
            _ => info.Nickname,
        },
    };

    private static void Slow(Contact t, float now)
    {
        // Spread refreshes out so thirty bots never land on the same frame
        t.NextSlow = now + .4f + (t.Player.Pointer >> 4 & 7) * .03f;
        var hp = t.Health.Cast<IBaseHealthController>().GetBodyPartHealth(EBodyPart.Common, false);
        t.HealthLeft = hp.Maximum > 0 ? hp.Current / hp.Maximum : 0;

        if (Settings.WeaponName)
        {
            var weapon = t.Player.HandsController?.TryCast<Player.FirearmController>()?.Weapon;
            t.Weapon = weapon == null ? null : LocalizationExtensions.LocalizedShortName(weapon);
        }

        if (t.Bones != null) return;
        var map = t.Player.PlayerBody?.SkeletonRootJoint?.Bones;
        if (map == null) return;
        var bones = new Transform[Skel.Count];
        for (var i = 0; i < bones.Length; i++)
            if (!map.TryGetValue(Skel.Names[i], out bones[i]) || bones[i] == null) return;
        t.Bones = bones;
    }

    /// <summary>Line of sight from the camera to the head, about seven times a second per target.</summary>
    public void Sight(Contact t, Vector3 eye, Vector3 head, float now)
    {
        if (now < t.NextSight) return;
        t.NextSight = now + .12f + (t.Player.Pointer >> 4 & 7) * .01f;
        if (_sightMask == 0) _sightMask = LayersMaskController.HighPolyWithTerrainNoGrassMask.value;
        t.Visible = !Physics.Linecast(eye, head, _sightMask);
    }

    public Player.FirearmController Gun => Me == null ? null : Me.HandsController?.TryCast<Player.FirearmController>();
}
