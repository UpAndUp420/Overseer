using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace Overseer.Config;

/// <summary>A config entry with its value cached in a field, so per-frame reads cost nothing.</summary>
public sealed class Setting<T>
{
    private readonly ConfigEntry<T> _entry;
    private T _value;

    public Setting(ConfigEntry<T> entry)
    {
        _entry = entry;
        _value = entry.Value;
        entry.SettingChanged += (_, _) => _value = _entry.Value;
    }

    public T Value
    {
        get => _value;
        set
        {
            if (EqualityComparer<T>.Default.Equals(_value, value)) return;
            _value = value;
            _entry.Value = value;
            Settings.Dirty = true;
        }
    }

    public static implicit operator T(Setting<T> s) => s._value;
}

/// <summary>A colour stored as RRGGBB text and cached as packed RGBA.</summary>
public sealed class ColorSetting
{
    private readonly ConfigEntry<string> _entry;
    public uint Rgba { get; private set; }

    public ColorSetting(ConfigEntry<string> entry)
    {
        _entry = entry;
        Rgba = Parse(entry.Value, (string)entry.DefaultValue);
        entry.SettingChanged += (_, _) => Rgba = Parse(_entry.Value, (string)_entry.DefaultValue);
    }

    public void Set(uint rgba)
    {
        if (rgba == Rgba) return;
        _entry.Value = $"{rgba & 0xFF:X2}{(rgba >> 8) & 0xFF:X2}{(rgba >> 16) & 0xFF:X2}";
        Settings.Dirty = true;
    }

    private static uint Parse(string text, string fallback)
    {
        if (!uint.TryParse(text?.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            v = uint.Parse(fallback, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((v >> 16) & 0xFF) | (v & 0xFF00) | ((v & 0xFF) << 16) | 0xFF000000;
    }
}

public enum BoxStyle { Off, Corners, Full }
public enum AimBone { Head, Chest }
public enum AimReach { Circle, Screen, Around }

public static class Settings
{
    public static bool Dirty;
    private static ConfigFile _file;

    // Players
    public static Setting<bool> Esp, Skeleton, HealthBar, Names, Distance, WeaponName, Snaplines, Arrows, VisibleCheck;
    public static Setting<BoxStyle> Box;
    public static Setting<float> EspRange, SkeletonRange;
    public static ColorSetting ColPmc, ColScav, ColBoss, ColGuard, ColRaider, ColOther, ColVisible;

    // Loot
    public static Setting<bool> Loot, Containers, Corpses;
    public static Setting<float> LootRange;
    public static Setting<int> LootMinPrice;
    public static Setting<string> LootSearch;
    public static ColorSetting ColLoot, ColLootHigh, ColLootMatch, ColCorpse;

    // World
    public static Setting<bool> Exfils, Grenades, Radar, RadarExfils, ClearWeather;
    public static Setting<float> RadarRange, RadarSize;
    public static ColorSetting ColExfil, ColExfilClosed, ColGrenade;
    public static Setting<KeyCode> UnlockKey;

    // Combat
    public static Setting<bool> AimAssist, AimVisibleOnly, AimCircle, AimLead, AimBullets, NoRecoil, NoSway, UnlimitedAmmo, NoMalfunctions, Crosshair;
    public static Setting<KeyCode> AimKey;
    public static Setting<AimBone> AimTarget;
    public static Setting<AimReach> AimReach;
    public static Setting<float> AimFov, AimSmooth, AimRange;
    public static ColorSetting ColCrosshair;

    // Self
    public static Setting<bool> GodMode, NoFallDamage, Stamina, NoHunger, Ghost, Fly, NightVision, Thermal, NoVisor, NoFlash, Hud;
    public static Setting<KeyCode> FlyKey;
    public static Setting<float> FlySpeed;

    // Interface
    public static Setting<KeyCode> MenuKey, PanicKey;
    public static Setting<float> UiScale, EspTextSize;
    public static ColorSetting Accent;

    public static void Load(ConfigFile file)
    {
        _file = file;
        // Slider drags would otherwise rewrite the file every frame; Save() runs when the menu closes.
        file.SaveOnConfigSet = false;

        Esp = B("Players", "Enabled", true, "Draw players and bots");
        Box = B("Players", "Box", BoxStyle.Corners, "Box style");
        Skeleton = B("Players", "Skeleton", true, "Draw bones");
        HealthBar = B("Players", "HealthBar", true, "Draw a health bar beside the box");
        Names = B("Players", "Names", true, "Show name or role");
        Distance = B("Players", "Distance", true, "Show distance");
        WeaponName = B("Players", "Weapon", true, "Show the weapon in hand");
        Snaplines = B("Players", "Snaplines", false, "Line from the bottom of the screen");
        Arrows = B("Players", "OffscreenArrows", true, "Arrows toward targets outside the view");
        VisibleCheck = B("Players", "VisibilityCheck", true, "Recolour targets with a clear line of sight");
        EspRange = R("Players", "Range", 400f, 25f, 1500f, "Maximum distance in metres");
        SkeletonRange = R("Players", "SkeletonRange", 150f, 10f, 400f, "Bones are drawn inside this distance");
        ColPmc = C("Players", "ColorPmc", "E5533D");
        ColScav = C("Players", "ColorScav", "E3C04B");
        ColBoss = C("Players", "ColorBoss", "C86BFF");
        ColGuard = C("Players", "ColorGuard", "9C7BE0");
        ColRaider = C("Players", "ColorRaider", "F08A3C");
        ColOther = C("Players", "ColorOther", "5FB7D4");
        ColVisible = C("Players", "ColorVisible", "7FE07A");

        Loot = B("Loot", "Enabled", true, "Draw loose loot");
        Containers = B("Loot", "Containers", true, "Draw containers that hold matching items");
        Corpses = B("Loot", "Corpses", true, "Draw corpses");
        LootRange = R("Loot", "Range", 120f, 10f, 1000f, "Maximum distance in metres");
        LootMinPrice = R("Loot", "MinPrice", 20000, 0, 300000, "Hide items worth less than this (roubles)");
        LootSearch = B("Loot", "Search", "", "Always show items whose name contains this; separate several with commas");
        ColLoot = C("Loot", "Color", "D9D6C8");
        ColLootHigh = C("Loot", "ColorHighValue", "F0B43C");
        ColLootMatch = C("Loot", "ColorSearchMatch", "59D8C0");
        ColCorpse = C("Loot", "ColorCorpse", "9A8F86");

        Exfils = B("World", "Exfils", true, "Draw extraction points");
        Grenades = B("World", "Grenades", true, "Warn about live grenades");
        Radar = B("World", "Radar", true, "Show the radar");
        RadarExfils = B("World", "RadarExfils", true, "Show extraction points on the radar");
        RadarRange = R("World", "RadarRange", 150f, 25f, 600f, "Radar radius in metres");
        RadarSize = R("World", "RadarSize", 110f, 60f, 220f, "Radar radius in pixels");
        ClearWeather = B("World", "ClearWeather", false, "Remove fog, rain and clouds");
        UnlockKey = B("World", "UnlockKey", KeyCode.None, "Unlock doors within 5 m");
        ColExfil = C("World", "ColorExfil", "7FE07A");
        ColExfilClosed = C("World", "ColorExfilClosed", "8C8A7E");
        ColGrenade = C("World", "ColorGrenade", "FF4B3A");

        AimAssist = B("Combat", "AimAssist", false, "Snap to the target nearest the crosshair while the key is held");
        AimKey = B("Combat", "AimKey", KeyCode.Mouse4, "Hold to aim");
        AimTarget = B("Combat", "AimBone", AimBone.Head, "Where to aim");
        AimVisibleOnly = B("Combat", "AimVisibleOnly", true, "Ignore targets behind cover");
        AimLead = B("Combat", "AimLead", true, "Lead moving targets using bullet speed");
        AimCircle = B("Combat", "AimCircle", true, "Show the aim radius");
        AimReach = B("Combat", "AimReach", Config.AimReach.Screen, "Which enemies can be picked: inside the circle, anywhere on screen, or all around");
        AimBullets = B("Combat", "BulletsToTarget", true, "Send your bullets to the locked target");
        AimFov = R("Combat", "SnapRadius", 400f, 20f, 1200f, "Only targets this close to the crosshair are picked, in pixels");
        AimSmooth = R("Combat", "SnapSmoothing", 0f, 0f, 30f, "0 snaps instantly, higher glides");
        AimRange = R("Combat", "AimRange", 200f, 10f, 800f, "Maximum distance in metres");
        NoRecoil = B("Combat", "NoRecoil", false, "Remove recoil");
        NoSway = B("Combat", "NoSway", false, "Remove breathing and movement sway");
        UnlimitedAmmo = B("Combat", "UnlimitedAmmo", false, "Keep the magazine topped up");
        NoMalfunctions = B("Combat", "NoMalfunctions", false, "Weapons never jam or misfire");
        Crosshair = B("Combat", "Crosshair", false, "Show a crosshair");
        ColCrosshair = C("Combat", "ColorCrosshair", "7FE07A");

        GodMode = B("Self", "GodMode", false, "Ignore all damage");
        NoFallDamage = B("Self", "NoFallDamage", false, "Ignore fall damage");
        Stamina = B("Self", "UnlimitedStamina", false, "Stamina, arms and breath never run out");
        NoHunger = B("Self", "NoHunger", false, "Keep energy and hydration full");
        Ghost = B("Self", "Ghost", false, "Bots do not see you");
        Fly = B("Self", "Fly", false, "Fly through anything: WASD, Space, Ctrl, Shift");
        Fly.Value = false; // never start a raid already flying
        FlyKey = B("Self", "FlyKey", KeyCode.None, "Toggle flying");
        FlySpeed = R("Self", "FlySpeed", 10f, 2f, 60f, "Metres per second");
        NightVision = B("Self", "NightVision", false, "Night vision without the goggles");
        Thermal = B("Self", "Thermal", false, "Thermal vision without the goggles");
        NoVisor = B("Self", "NoVisor", false, "Hide the face shield overlay");
        NoFlash = B("Self", "NoFlash", false, "Ignore flashbangs");
        Hud = B("Self", "Hud", true, "Ammo and threat readout");

        MenuKey = B("Interface", "MenuKey", KeyCode.Insert, "Open or close the menu");
        PanicKey = B("Interface", "HideKey", KeyCode.None, "Hide or show the whole overlay");
        UiScale = R("Interface", "Scale", 1f, 0.75f, 2f, "Menu and overlay scale");
        EspTextSize = R("Interface", "OverlayTextSize", 12f, 9f, 20f, "Overlay text size");
        Accent = C("Interface", "Accent", "C9A24B");
        Dirty = false;
    }

    public static void Save()
    {
        if (!Dirty) return;
        Dirty = false;
        _file.Save();
    }

    private static Setting<T> B<T>(string s, string k, T d, string desc) => new(_file.Bind(s, k, d, desc));

    private static Setting<T> R<T>(string s, string k, T d, T min, T max, string desc) where T : IComparable =>
        new(_file.Bind(s, k, d, new ConfigDescription(desc, new AcceptableValueRange<T>(min, max))));

    private static ColorSetting C(string s, string k, string d) => new(_file.Bind(s, k, d, "Colour as RRGGBB"));
}
