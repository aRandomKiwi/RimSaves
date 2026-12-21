using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Verse;

namespace aRandomKiwi.ARS
{
    internal static class GenFilePaths_Patch
    {
        [HarmonyPatch(typeof(GenFilePaths), "get_AllSavedGameFiles")]
        public class get_AllSavedGameFiles
        {
            [HarmonyPrefix]
            public static bool Listener(ref IEnumerable<FileInfo> __result)
            {
                try
                {
                    string savesDir = Utils.getBasePathSaves();
                    DirectoryInfo dirInfo = new DirectoryInfo(savesDir);

                    if (Settings.curFolder == "Default")
                    {
                        string defaultPrefix = "default" + Utils.VFOLDERSEP;
                        __result = dirInfo.GetFiles("*.rws")
                            .Where(f =>
                            {
                                string name = f.Name;
                                return !name.Contains(Utils.VFOLDERSEP)
                                    || name.StartsWith(defaultPrefix, StringComparison.OrdinalIgnoreCase);
                            })
                            .OrderByDescending(f => f.LastWriteTime);
                    }
                    else
                    {
                        string folderPrefix = Settings.curFolder + Utils.VFOLDERSEP;
                        __result = dirInfo.GetFiles("*.rws")
                            .Where(f => f.Name.StartsWith(folderPrefix, StringComparison.Ordinal))
                            .OrderByDescending(f => f.LastWriteTime);
                    }

                    return false;
                }
                catch (Exception e)
                {
                    Utils.logMsg("get_AllSavedGameFiles Error : " + e.Message);
                    return true;
                }
            }
        }
    }
}