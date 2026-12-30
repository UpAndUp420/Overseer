using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Overseer.Config;

namespace Overseer;

[BepInPlugin(Id, "Overseer", "0.1.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.overseer.spt";
    internal static ManualLogSource Logger;

    public override void Load()
    {
        Logger = Log;
        Settings.Load(Config);
        AddComponent<Driver>();
        Log.LogInfo($"Ready. Menu key: {Settings.MenuKey.Value}");
    }
}
