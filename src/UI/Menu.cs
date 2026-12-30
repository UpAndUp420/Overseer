using System;
using Overseer.Config;
using Overseer.Render;
using UnityEngine;

namespace Overseer.UI;

public sealed class Menu
{
    private static readonly (string Name, Icon Icon)[] Pages =
    {
        ("Players", Icon.Players), ("Loot", Icon.Loot), ("World", Icon.World),
        ("Combat", Icon.Combat), ("Self", Icon.Self), ("Settings", Icon.Settings),
    };

    public readonly Gui Gui = new();
    public bool Open;
    public int Page;
    /// <summary>Shown in the sidebar: what the overlay itself costs per frame.</summary>
    public float CostMs;
    public Action UnlockDoors;

    private float _x = -1, _y, _grabX, _grabY, _scroll, _pageHeight;
    private bool _dragging;
    private string _toast; private float _toastAge;

    public void Notify(string text) { _toast = text; _toastAge = 0; }

    public void SetOpen(bool open)
    {
        if (Open == open) return;
        Open = open;
        _dragging = false;
        Gui.Close();
        if (!open) Settings.Save();
    }

    public void Draw(DrawList d, in UiInput input, float scale)
    {
        Gui.Begin(d, input, scale);
        DrawToast(d, input.Dt);
        if (!Open) return;

        var em = Gui.Em;
        float w = Math.Min(em * 50, d.Width), h = Math.Min(em * 33, d.Height), side = em * 11.5f;
        if (_x < 0) { _x = (d.Width - w) * .5f; _y = (d.Height - h) * .5f; }
        Gui.Visible(0, 0, d.Width, d.Height);

        // Drag by the header or the brand area
        if (input.Pressed && Gui.Over(_x, _y, w - em * 3, em * 2.6f)) { _dragging = true; _grabX = input.X - _x; _grabY = input.Y - _y; }
        if (!input.Down) _dragging = false;
        if (_dragging) { _x = input.X - _grabX; _y = input.Y - _grabY; }
        _x = MathF.Round(Math.Clamp(_x, 0, d.Width - w)); _y = MathF.Round(Math.Clamp(_y, 0, d.Height - h));

        d.Shadow(_x, _y + em * .4f, w, h, em * 2, Theme.Rgb(0, 0, 0, 150));
        d.Round(_x, _y, w, h, em * .25f, Theme.Border);
        d.Round(_x + 1, _y + 1, w - 2, h - 2, em * .25f - 1, Theme.WindowBg);
        d.Round(_x + 1, _y + 1, side, h - 2, em * .25f - 1, Theme.SidebarBg);
        d.Rect(_x + side - em, _y + 1, em, h - 2, Theme.SidebarBg);
        d.Rect(_x + side, _y + 1, 1, h - 2, Theme.Border);

        Sidebar(d, em, side, h);
        Content(d, em, _x + side, _y, w - side, h);
        Gui.Popups();
    }

    private void Sidebar(DrawList d, float em, float side, float h)
    {
        float x = _x + em * .8f, y = _y + em * 1.1f, tile = em * 2.1f;
        d.Text(x, y - em * .1f, "Overseer", Gui.Title, Theme.Text);
        d.Text(x, y + em * 1.5f, "for SPT", Gui.Font, Theme.Muted);

        Gui.Area(x, y + tile + em * 1.6f, side - em * 1.6f);
        for (var i = 0; i < Pages.Length; i++)
            if (Gui.Nav(Pages[i].Name, Pages[i].Icon, Page == i)) { Page = i; _scroll = 0; Gui.Close(); }

        d.Text(x, _y + h - em * 3.6f, $"{CostMs:0.00} ms per frame", Gui.Font, Theme.Muted);
        d.Text(x, _y + h - em * 2.2f, Gui.KeyName(Settings.MenuKey) + "  menu", Gui.Font, Theme.Muted);
    }

    private void Content(DrawList d, float em, float x, float y, float w, float h)
    {
        float px = x + em * 1.2f, pw = w - em * 2.4f, ty = y + em;
        d.Text(px, ty - em * .15f, Pages[Page].Name, Gui.Title, Theme.Text);

        float cs = em * 1.1f, cx = px + pw - cs, inset = cs * .25f;
        var over = Gui.Over(cx - 4, ty - 4, cs + 8, cs + 8);
        var cc = over ? Theme.Text : Theme.Muted;
        d.Line(cx + inset, ty + inset, cx + cs - inset, ty + cs - inset, 1.6f, cc);
        d.Line(cx + cs - inset, ty + inset, cx + inset, ty + cs - inset, 1.6f, cc);
        if (over && Gui.In.Pressed) { SetOpen(false); return; }

        var top = ty + em * 1.8f;
        d.Rect(px, top, pw, 1, Theme.Border);
        top += em * .8f;
        var vh = y + h - top - em * .8f;

        if (Gui.Over(x, top, w, vh)) _scroll -= Gui.In.Wheel * em * 3f;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _pageHeight - vh));

        d.Clip(x, top, w, vh);
        Gui.Visible(x, top, w, vh);
        float gap = em * .8f, col = (pw - gap) * .5f, start = top - MathF.Round(_scroll);
        Gui.Area(px, start, col); Left(Page); var end = Gui.Y;
        Gui.Area(px + col + gap, start, col); Right(Page); end = Math.Max(end, Gui.Y);
        _pageHeight = end - start;
        d.ClearClip();
        Gui.Visible(0, 0, d.Width, d.Height);

        if (_pageHeight > vh)
        {
            var bar = vh * vh / _pageHeight;
            d.Round(x + w - em * .55f, top + (vh - bar) * _scroll / (_pageHeight - vh), 4, bar, 2, Theme.TrackOff);
        }
    }

    private void Left(int page)
    {
        var g = Gui;
        switch (page)
        {
            case 0:
                g.BeginCard("ESP");
                g.Toggle("Enable", Settings.Esp);
                g.Slider("Range", Settings.EspRange, 25, 1500, "0 'm'", 5);
                g.Segmented("Box", Settings.Box, ("Off", BoxStyle.Off), ("Corners", BoxStyle.Corners), ("Full", BoxStyle.Full));
                g.Toggle("Skeleton", Settings.Skeleton);
                g.Slider("Skeleton range", Settings.SkeletonRange, 10, 400, "0 'm'", 5);
                g.Toggle("Colour by line of sight", Settings.VisibleCheck);
                g.Toggle("Off-screen arrows", Settings.Arrows);
                g.Toggle("Snaplines", Settings.Snaplines);
                g.EndCard();
                break;
            case 1:
                g.BeginCard("Loot");
                g.Toggle("Loose items", Settings.Loot);
                g.Toggle("Containers", Settings.Containers);
                g.Toggle("Corpses", Settings.Corpses);
                g.Slider("Range", Settings.LootRange, 10, 1000, "0 'm'", 5);
                g.EndCard();
                break;
            case 2:
                g.BeginCard("Raid");
                g.Toggle("Extraction points", Settings.Exfils);
                g.Toggle("Grenade warning", Settings.Grenades);
                g.Toggle("Clear weather", Settings.ClearWeather);
                g.EndCard();
                g.BeginCard("Doors");
                g.Keybind("Unlock key", Settings.UnlockKey);
                if (g.Button("Unlock doors within 5 m")) UnlockDoors?.Invoke();
                g.EndCard();
                break;
            case 3:
                g.BeginCard("Aim assist");
                g.Toggle("Enable", Settings.AimAssist);
                g.Keybind("Hold key", Settings.AimKey);
                g.Segmented("Aim at", Settings.AimTarget, ("Head", AimBone.Head), ("Chest", AimBone.Chest));
                g.Segmented("Pick from", Settings.AimReach, ("Circle", AimReach.Circle), ("Screen", AimReach.Screen), ("360°", AimReach.Around));
                if (Settings.AimReach == AimReach.Circle) g.Slider("Circle size", Settings.AimFov, 20, 1200, "0 'px'", 5);
                g.Slider("Smoothing (0 = snap)", Settings.AimSmooth, 0, 30, "0.0", .5f);
                g.Slider("Range", Settings.AimRange, 10, 800, "0 'm'", 5);
                g.Toggle("Visible targets only", Settings.AimVisibleOnly);
                g.Toggle("Bullets go to target", Settings.AimBullets);
                g.Toggle("Lead moving targets", Settings.AimLead);
                if (Settings.AimReach == AimReach.Circle) g.Toggle("Show circle", Settings.AimCircle);
                g.EndCard();
                break;
            case 4:
                g.BeginCard("Survival");
                g.Toggle("God mode", Settings.GodMode);
                g.Toggle("No fall damage", Settings.NoFallDamage);
                g.Toggle("Unlimited stamina", Settings.Stamina);
                g.Toggle("No hunger or thirst", Settings.NoHunger);
                g.Toggle("Invisible to bots", Settings.Ghost);
                g.EndCard();
                g.BeginCard("Movement");
                g.Toggle("Fly", Settings.Fly);
                g.Keybind("Hotkey", Settings.FlyKey);
                g.Slider("Speed", Settings.FlySpeed, 2, 60, "0 'm/s'");
                g.Note("WASD to move, Space up, Ctrl down, Shift for triple speed.");
                g.EndCard();
                break;
            case 5:
                g.BeginCard("Keybinds");
                g.Keybind("Open menu", Settings.MenuKey, true);
                g.Keybind("Hide overlay", Settings.PanicKey);
                g.Keybind("Aim (hold)", Settings.AimKey);
                g.Keybind("Fly", Settings.FlyKey);
                g.Keybind("Unlock doors", Settings.UnlockKey);
                g.Note("Click a key, then press the new one. Esc cancels, Backspace clears.");
                g.EndCard();
                break;
        }
    }

    private void Right(int page)
    {
        var g = Gui;
        switch (page)
        {
            case 0:
                g.BeginCard("Labels");
                g.Toggle("Name", Settings.Names);
                g.Toggle("Health bar", Settings.HealthBar);
                g.Toggle("Weapon", Settings.WeaponName);
                g.Toggle("Distance", Settings.Distance);
                g.EndCard();
                g.BeginCard("Colours");
                g.Color("PMC", Settings.ColPmc);
                g.Color("Scav", Settings.ColScav);
                g.Color("Boss", Settings.ColBoss);
                g.Color("Guard", Settings.ColGuard);
                g.Color("Raider / Rogue", Settings.ColRaider);
                g.Color("Other", Settings.ColOther);
                g.Color("In line of sight", Settings.ColVisible);
                g.EndCard();
                break;
            case 1:
                g.BeginCard("Filter");
                g.Price("Minimum value", Settings.LootMinPrice, 300000);
                g.TextBox("Always show", Settings.LootSearch, "ledx, graphics card, key");
                g.Note("Matches ignore the minimum value. Separate names with commas.");
                g.EndCard();
                g.BeginCard("Colours");
                g.Color("Item", Settings.ColLoot);
                g.Color("High value", Settings.ColLootHigh);
                g.Color("Search match", Settings.ColLootMatch);
                g.Color("Corpse", Settings.ColCorpse);
                g.EndCard();
                break;
            case 2:
                g.BeginCard("Radar");
                g.Toggle("Enable", Settings.Radar);
                g.Toggle("Show extraction points", Settings.RadarExfils);
                g.Slider("Range", Settings.RadarRange, 25, 600, "0 'm'", 5);
                g.Slider("Size", Settings.RadarSize, 60, 220, "0 'px'", 5);
                g.EndCard();
                g.BeginCard("Colours");
                g.Color("Open extraction", Settings.ColExfil);
                g.Color("Closed extraction", Settings.ColExfilClosed);
                g.Color("Grenade", Settings.ColGrenade);
                g.EndCard();
                break;
            case 3:
                g.BeginCard("Weapon");
                g.Toggle("No recoil", Settings.NoRecoil);
                g.Toggle("No sway", Settings.NoSway);
                g.Toggle("Unlimited ammo", Settings.UnlimitedAmmo);
                g.Toggle("No malfunctions", Settings.NoMalfunctions);
                g.EndCard();
                g.BeginCard("Crosshair");
                g.Toggle("Enable", Settings.Crosshair);
                g.Color("Colour", Settings.ColCrosshair);
                g.EndCard();
                break;
            case 4:
                g.BeginCard("Vision");
                g.Toggle("Night vision", Settings.NightVision);
                g.Toggle("Thermal vision", Settings.Thermal);
                g.Toggle("Hide face shield", Settings.NoVisor);
                g.Toggle("No flashbang effect", Settings.NoFlash);
                g.EndCard();
                g.BeginCard("Readout");
                g.Toggle("Ammo and threats", Settings.Hud);
                g.EndCard();
                break;
            case 5:
                g.BeginCard("Appearance");
                g.Color("Accent", Settings.Accent);
                g.Slider("Scale", Settings.UiScale, .75f, 2f, "0.00x", .05f);
                g.Slider("Overlay text", Settings.EspTextSize, 9, 20, "0 'px'");
                g.EndCard();
                break;
        }
    }

    private void DrawToast(DrawList d, float dt)
    {
        if (_toast == null) return;
        _toastAge += dt;
        if (_toastAge > 1.6f) { _toast = null; return; }
        float a = Math.Min(1f, (1.6f - _toastAge) / .3f), em = Gui.Em;
        float w = Gui.Font.Measure(_toast) + em * 2.6f, h = em * 2.1f, x = (d.Width - w) * .5f, y = d.Height * .8f;
        d.Round(x, y, w, h, em * .2f, DrawList.Alpha(Theme.Border, a));
        d.Round(x + 1, y + 1, w - 2, h - 2, em * .2f - 1, DrawList.Alpha(Theme.WindowBg, a));
        d.Disc(x + em * .95f, y + h * .5f, em * .22f, Theme.Accent(a));
        d.Text(x + em * 1.6f, y + (h - Gui.Font.LineHeight) * .5f, _toast, Gui.Font, DrawList.Alpha(Theme.Text, a));
    }
}
