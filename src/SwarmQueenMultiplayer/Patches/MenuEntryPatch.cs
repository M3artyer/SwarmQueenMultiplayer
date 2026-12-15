using HarmonyLib;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(Button_Start), "Start")]
    internal static class MenuEntryPatch
    {
        private static void Postfix(Button_Start __instance)
        {
            MultiplayerPlugin.Instance?.Runtime.GetComponent<UI.MultiplayerLobby>()?.CreateMenuEntry(__instance);
        }
    }
}
