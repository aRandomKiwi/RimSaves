using System;
using HarmonyLib;
using RimWorld;

namespace aRandomKiwi.ARS
{
    internal static class MainMenuDrawer_Patch
    {
        private static readonly AccessTools.FieldRef<bool> AnyMapFilesRef =
            AccessTools.StaticFieldRefAccess<bool>(AccessTools.Field(typeof(MainMenuDrawer), "anyMapFiles"));

        [HarmonyPatch(typeof(MainMenuDrawer), "Init")]
        public class MainMenuDrawer_Init
        {
            [HarmonyPostfix]
            public static void Listener()
            {
                try
                {
                    if (AnyMapFilesRef != null)
                        AnyMapFilesRef() = true;
                }
                catch (Exception e)
                {
                    Utils.logMsg("MainMenuDrawer.Init Error : " + e.Message);
                }
            }
        }
    }
}