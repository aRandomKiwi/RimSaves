using HarmonyLib;
using System.Reflection;
using Verse;
using UnityEngine;
using RimWorld;
using System.IO;
using System;
using System.Linq;
using System.Collections.Generic;

namespace aRandomKiwi.ARS
{
    [StaticConstructorOnStartup]
    public class RimSaves : Mod
    {
        public static Settings Settings;
        public static ScreenRecorder comp;

        public RimSaves(ModContentPack content) : base(content)
        {
            base.GetSettings<Settings>();
            Utils.curModRef = this;

            //lancement du nettoyage automtique de la corbeille 
            if (Settings.enableTrash)
            {
                Utils.purgeExpiredTrashAsync(Settings.trashRetentionDays);
            }

            //Check for missing virtual folders
            try
            {
                string savesDir = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
                if (!Directory.Exists(savesDir))
                {
                    Directory.CreateDirectory(savesDir);
                }

                bool settingsModified = false;

                // Ensure "Default" is always first
                if (!Settings.folders.Contains("Default"))
                {
                    Settings.folders.Insert(0, "Default");
                    settingsModified = true;
                }

                var knownFolders = new HashSet<string>(Settings.folders, StringComparer.OrdinalIgnoreCase);

                foreach (string filePath in Directory.EnumerateFiles(savesDir, "*.rws"))
                {
                    string fileName = Path.GetFileName(filePath);
                    int sepIdx = fileName.IndexOf(Utils.VFOLDERSEP, StringComparison.Ordinal);
                    if (sepIdx <= 0)
                        continue;

                    string vf = fileName.Substring(0, sepIdx);

                    // Ignore le dossier "Trash" et "Default"
                    if (vf.Equals(Utils.TRASH_FOLDER, StringComparison.OrdinalIgnoreCase)
                        || vf.Equals("Default", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (knownFolders.Add(vf))
                    {
                        Settings.folders.Add(vf);
                        settingsModified = true;
                    }
                }

                // Une seule écriture disque à la fin si au moins un dossier a été ajouté
                if (settingsModified)
                {
                    this.WriteSettings();
                }

                Log.Message(Utils.RSRelease);
            }
            catch (Exception e)
            {
                Utils.logMsg("Error in checking for missing folders : " + e.Message);
            }
            if (comp == null)
            {
                GameObject recorderObj = new GameObject("RimSaves_ScreenRecorder");
                UnityEngine.Object.DontDestroyOnLoad(recorderObj);
                comp = recorderObj.AddComponent<ScreenRecorder>();
            }
        }

        public void Save()
        {
            LoadedModManager.GetMod<RimSaves>().GetSettings<Settings>().Write();
        }

        public override string SettingsCategory()
        {
            return "RimSaves";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Settings.DoSettingsWindowContents(inRect);
        }
    }
}