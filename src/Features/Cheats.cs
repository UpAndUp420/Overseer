using System;
using System.Collections.Generic;
using BSG.CameraEffects;
using EFT;
using EFT.Interactive;
using EFT.Weather;
using Overseer.Config;
using Overseer.Game;
using UnityEngine;

namespace Overseer.Features;

/// <summary>Features that work by setting values. Everything changed is put back when switched off.</summary>
internal sealed class Cheats
{
    public static nint GunPointer;
    private static float _flewAt = -10;
    public static bool JustFlew => Settings.Fly || Time.unscaledTime - _flewAt < 3f;

    private readonly Raid _raid;
    private readonly Dictionary<string, float> _original = new();
    private float _nextSlow;
    private bool _flying, _night, _thermal, _visor, _weather;
    private Vector3 _flyPos;
    private nint _ammoGun, _ammoMag; private int _ammoKeep;

    public Cheats(Raid raid) => _raid = raid;

    public void Reset()
    {
        _original.Clear();
        _flying = _night = _thermal = _visor = _weather = false;
        _ammoGun = _ammoMag = 0;
        GunPointer = 0;
        Settings.Fly.Value = false;
    }

    /// <summary>Zeroes (or restores) one tunable, remembering what the game had.</summary>
    private void Hold(bool on, string key, Func<float> get, Action<float> set)
    {
        if (on)
        {
            var v = get();
            if (v != 0f) { _original[key] = v; set(0f); }
        }
        else if (_original.Remove(key, out var v)) set(v);
    }

    public void Update(float now, Player.FirearmController gun)
    {
        var me = _raid.Me;
        GunPointer = gun?.Pointer ?? 0;

        if (Settings.Stamina)
        {
            var p = me.Physical;
            if (p != null)
            {
                if (p.Stamina != null) p.Stamina.Current = p.Stamina.TotalCapacity.Value;
                if (p.HandsStamina != null) p.HandsStamina.Current = p.HandsStamina.TotalCapacity.Value;
                if (p.Oxygen != null) p.Oxygen.Current = p.Oxygen.TotalCapacity.Value;
            }
        }
        if (Settings.UnlimitedAmmo && gun != null) Ammo(gun);
        else _ammoGun = 0;

        Recoil(me);

        if (now < _nextSlow) return;
        _nextSlow = now + .25f;

        if (Settings.NoHunger)
        {
            var h = me.ActiveHealthController;
            if (h != null)
            {
                float e = h.Energy.Maximum - h.Energy.Current, w = h.Hydration.Maximum - h.Hydration.Current;
                if (e > 1f) h.ChangeEnergy(e, null);
                if (w > 1f) h.ChangeHydration(w, null);
            }
        }
        Vision();
        Weather();
    }

    private void Recoil(Player me)
    {
        bool recoil = Settings.NoRecoil || Aim.Locked, sway = Settings.NoSway || Aim.Locked;
        if (!recoil && !sway && _original.Count == 0) return;
        var a = me.ProceduralWeaponAnimation;
        if (a == null) return;

        var shot = a.Shootingg?.NewShotRecoil;
        if (shot != null)
        {
            var hr = shot.HandRotationRecoil; var hp = shot.HandPositionRecoil; var cr = shot.CameraRotationRecoil;
            if (hr != null) Hold(recoil, "rot", () => hr.Intensity, v => hr.Intensity = v);
            if (hp != null) Hold(recoil, "pos", () => hp.Intensity, v => hp.Intensity = v);
            if (cr != null) Hold(recoil, "cam", () => cr.Intensity, v => cr.Intensity = v);
        }
        var b = a.Breath; var w = a.Walk; var m = a.MotionReact; var f = a.ForceReact;
        if (b != null) Hold(sway, "breath", () => b.Intensity, v => b.Intensity = v);
        if (w != null) Hold(sway, "walk", () => w.Intensity, v => w.Intensity = v);
        if (m != null) Hold(sway, "motion", () => m.Intensity, v => m.Intensity = v);
        if (f != null) Hold(sway, "force", () => f.Intensity, v => f.Intensity = v);
    }

    /// <summary>Puts back whatever left the magazine since the last frame, using the round on top.</summary>
    private void Ammo(Player.FirearmController gun)
    {
        var mag = gun.Weapon?.GetCurrentMagazine();
        if (mag == null) { _ammoGun = 0; return; }
        var count = mag.Count;
        if (_ammoGun != gun.Pointer || _ammoMag != mag.Pointer || count > _ammoKeep)
        {
            _ammoGun = gun.Pointer; _ammoMag = mag.Pointer; _ammoKeep = count;
            return;
        }
        if (count >= _ammoKeep) return;
        var top = mag.FirstRealAmmo();
        if (top != null) top.StackObjectsCount += _ammoKeep - count;
    }

    private void Vision()
    {
        var cam = _raid.Camera;
        if (cam == null) return;

        if (Settings.NightVision != _night)
        {
            var nv = cam.GetComponent<NightVision>();
            if (nv != null)
            {
                _night = Settings.NightVision;
                if (nv._on != _night) nv.StartSwitch(_night);
                Hold(_night, "nvNoise", () => nv.NoiseIntensity, v => nv.NoiseIntensity = v);
                ClearMask(nv.TextureMask, _night);
            }
        }
        if (Settings.Thermal != _thermal)
        {
            var tv = cam.GetComponent<ThermalVision>();
            if (tv != null)
            {
                _thermal = Settings.Thermal;
                if (tv._on != _thermal) tv.StartSwitch(_thermal);
                if (_thermal) tv.IsFpsStuck = tv.IsGlitch = tv.IsMotionBlurred = tv.IsNoisy = tv.IsPixelated = false;
                ClearMask(tv.TextureMask, _thermal);
            }
        }
        if (Settings.NoVisor || _visor)
        {
            var visor = cam.GetComponent<VisorEffect>();
            if (visor != null) Hold(Settings.NoVisor, "visor", () => visor.Intensity, v => visor.Intensity = v);
            _visor = Settings.NoVisor;
        }
        if (Settings.NoFlash)
        {
            var flash = cam.GetComponent<GrenadeFlashScreenEffect>();
            if (flash != null && flash.enabled) { flash.EffectStrength = 0f; flash.enabled = false; }
            var burn = cam.GetComponent<EyeBurn>();
            if (burn != null && burn.enabled) burn.enabled = false;
        }
    }

    private static void ClearMask(TextureMask mask, bool hide) { if (mask != null) mask.enabled = !hide; }

    private void Weather()
    {
        if (Settings.ClearWeather == _weather) return;
        var debug = WeatherController.Instance?.WeatherDebug?.TryCast<WeatherDebug>();
        if (debug == null) return;
        _weather = Settings.ClearWeather;
        debug.isEnabled = _weather;
        if (!_weather) return;
        debug._cloudDensity = -.7f;
        debug._fog = .004f;
        debug._rain = 0f;
        debug._lightningThunderProbability = 0f;
    }

    /// <summary>Runs after the game has moved the player, so our position wins.</summary>
    public void LateFly(float dt, bool acceptKeys)
    {
        var me = _raid.Me;
        if (Settings.Fly != _flying)
        {
            _flying = Settings.Fly;
            _flyPos = me.Transform.position;
            if (me.CharacterController != null) me.CharacterController.isEnabled = !_flying;
            _flewAt = Time.unscaledTime;
        }
        if (!_flying || me.CameraPosition == null) return;
        if (acceptKeys)
        {
            var t = me.CameraPosition;
            float f = Axis(KeyCode.W, KeyCode.S), r = Axis(KeyCode.D, KeyCode.A), u = Axis(KeyCode.Space, KeyCode.LeftControl);
            if (f != 0 || r != 0 || u != 0)
            {
                var move = (t.forward * f + t.right * r + Vector3.up * u).normalized;
                _flyPos += move * (Settings.FlySpeed * (Input.GetKey(KeyCode.LeftShift) ? 3f : 1f) * dt);
            }
        }
        me.Transform.position = _flyPos;
    }

    private static float Axis(KeyCode plus, KeyCode minus) => (Input.GetKey(plus) ? 1f : 0f) - (Input.GetKey(minus) ? 1f : 0f);

    public int UnlockDoors(float radius)
    {
        var n = 0;
        var me = _raid.Me.Transform.position;
        foreach (var d in UnityEngine.Object.FindObjectsOfType<WorldInteractiveObject>())
        {
            if (d == null || d.DoorState != EDoorState.Locked || Vec.Distance(me, d.transform.position) > radius) continue;
            d.DoorState = EDoorState.Shut;
            n++;
        }
        return n;
    }
}
