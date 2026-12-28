using HarmonyLib;

namespace Mapify.Patches
{
    /// <summary>
    ///     The original method fails if the object never started, which is the case for the copy taken from the vanilla scene.
    /// </summary>
    [HarmonyPatch(typeof(WorldTimeBasedEvents), "OnDestroy")]
    public static class WorldTimeBasedEvents_OnDestroy_Patch
    {
        private static void Prefix(ref TimeBasedEvent[] ___events)
        {
            ___events ??= new TimeBasedEvent[0];
        }
    }
}
