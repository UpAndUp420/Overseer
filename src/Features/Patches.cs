using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using EFT.InputSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Overseer.Config;
using UnityEngine;

namespace Overseer.Features;

/// <summary>
/// Game method hooks. Each is installed the first time its feature is switched on, so a feature that is
/// never used adds nothing to the game's hot paths.
/// </summary>
internal static class Patches
{
    private static readonly Harmony Harmony = new(Plugin.Id);
    private static readonly HashSet<string> Done = new();

    public static void Sync()
    {
        if (Settings.GodMode) { Hook(typeof(ActiveHealthController), "ApplyDamage", nameof(Damage)); Hook(typeof(ActiveHealthController), "Kill", nameof(Kill)); }
        if (Settings.GodMode || Settings.NoFallDamage || Settings.Fly) Hook(typeof(ActiveHealthController), "HandleFall", nameof(Fall));
        if (Settings.Ghost) Hook(typeof(EnemyInfo), "CheckLookEnemy", nameof(Look));
        if (Settings.AimAssist)
        {
            Hook(typeof(Player), "Rotate", nameof(Turn));
            Hook(typeof(Player.FirearmController), "InitiateShot", nameof(Shot));
        }
        if (Settings.NoMalfunctions) Hook(typeof(Player.FirearmController), "GetMalfunctionState", null, nameof(Malfunction));
    }

    public static void Input() => Hook(typeof(InputManager), "DispatchInput", nameof(Dispatch));

    private static void Hook(Type type, string method, string prefix, string postfix = null)
    {
        if (!Done.Add(type.Name + "." + method)) return;
        try
        {
            var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method);
            Harmony.Patch(target, Own(prefix), Own(postfix));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not hook {type.Name}.{method}: {e.Message}");
        }
    }

    private static HarmonyMethod Own(string name) =>
        name == null ? null : new HarmonyMethod(typeof(Patches).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));

    private static bool Mine(ActiveHealthController c) => c.Pointer == Driver.Raid.MyHealth;

    private static bool Damage(ActiveHealthController __instance, ref float __result)
    {
        if (!Settings.GodMode || !Mine(__instance)) return true;
        __result = 0f;
        return false;
    }

    private static bool Kill(ActiveHealthController __instance) => !Settings.GodMode || !Mine(__instance);

    private static bool Fall(ActiveHealthController __instance, ref float __result)
    {
        if (!(Settings.GodMode || Settings.NoFallDamage || Cheats.JustFlew) || !Mine(__instance)) return true;
        __result = 0f;
        return false;
    }

    private static bool Look(EnemyInfo __instance)
    {
        if (!Settings.Ghost) return true;
        var person = __instance.Person;
        if (person == null || !person.IsYourPlayer) return true;
        __instance.SetVisible(false);
        __instance.SetCanShoot(false);
        var memory = __instance.Owner?.Memory;
        if (memory?.GoalEnemy != null && memory.GoalEnemy.Pointer == __instance.Pointer) memory.GoalEnemy = null;
        return false;
    }

    /// <summary>The mouse would drag the view off a locked target.</summary>
    private static bool Turn(Player __instance) => !Aim.Locked || Driver.Raid.Me == null || __instance.Pointer != Driver.Raid.Me.Pointer;

    private static void Shot(Player.FirearmController __instance, Ammo __1, Vector3 __2, ref Vector3 __3)
    {
        if (!Aim.Locked) return;
        try { Aim.Redirect(__instance, __1?.InitialSpeed ?? 0f, __2, ref __3); }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void Malfunction(Player.FirearmController __instance, ref Weapon.EMalfunctionState __result)
    {
        if (Settings.NoMalfunctions && __instance.Pointer == Cheats.GunPointer) __result = Weapon.EMalfunctionState.None;
    }

    /// <summary>While the menu is open the game still runs its input pass, but with nothing in it.</summary>
    private static void Dispatch(Il2CppSystem.Collections.Generic.List<ECommand> __0, Il2CppStructArray<float> __1)
    {
        if (!Driver.MenuOpen) return;
        __0?.Clear();
        for (var i = 0; __1 != null && i < __1.Length; i++) __1[i] = 0f;
    }
}
