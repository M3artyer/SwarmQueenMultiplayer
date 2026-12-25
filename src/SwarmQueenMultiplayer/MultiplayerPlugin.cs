using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SwarmQueenMultiplayer
{
    internal static class PluginInfo
    {
        internal const string Guid = "io.github.swarmqueen.multiplayer";
        internal const string Name = "SwarmQueen Multiplayer";
        internal const string Version = "0.3.1";
    }

    [BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
    public sealed class MultiplayerPlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log { get; private set; }
        internal static MultiplayerPlugin Instance { get; private set; }
        internal MultiplayerRuntime Runtime { get; private set; }
        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            var runtimeObject = new GameObject("SwarmQueenMultiplayer.Runtime");
            DontDestroyOnLoad(runtimeObject);
            Runtime = runtimeObject.AddComponent<MultiplayerRuntime>();
            runtimeObject.AddComponent<UI.MultiplayerLobby>();
            runtimeObject.AddComponent<UI.BattleOverlay>();
            runtimeObject.AddComponent<UI.DebugOverlay>();
            _harmony = new Harmony(PluginInfo.Guid);
            _harmony.PatchAll();
            ApplyStartupArguments();
        }

        // Dev/test entry points so two instances can be driven without the debug overlay:
        //   -sqmp-host 27015          -sqmp-client 127.0.0.1:27015
        private void ApplyStartupArguments()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-sqmp-host", System.StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (int.TryParse(args[i + 1], out var port))
                    {
                        Runtime.StartHost(port);
                    }
                    return;
                }
                if (string.Equals(args[i], "-sqmp-client", System.StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    var target = args[i + 1];
                    var split = target.LastIndexOf(':');
                    if (split > 0 && int.TryParse(target.Substring(split + 1), out var port))
                    {
                        Runtime.StartClient(target.Substring(0, split), port);
                    }
                    return;
                }
            }
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
            Runtime?.ReturnOffline();
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
