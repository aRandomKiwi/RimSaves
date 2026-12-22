using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace aRandomKiwi.ARS
{
    [StaticConstructorOnStartup]
    static class Utils
    {
        public static string basePathRS = "";
        public static string filter = "";
        public static bool initDialog = false;
        public static string selectedSave = "";
        public static string saveToLoad = "";
        public static string loadedSave = "";
        public static List<string> selectedSaves = new List<string>();
        public static List<string> selectedSavesToDelete = new List<string>();
        public static List<string> selectedSavesToRestore = new List<string>();
        public static List<string> selectedSavesToMove = new List<string>();
        public static string selectedSavesToMoveFolder = "";
        public static bool ctrlLeftPressed = false;

        public static Vector2 metaScrollPosition;

        // Cached previews
        private const int MaxCachedPreviews = 12;
        private static readonly List<string> previewCacheOrder = new List<string>();
        public static Dictionary<string, Texture2D> cachedPreviews = new Dictionary<string, Texture2D>();
        public static Dictionary<string, Dictionary<string, string>> cachedMeta = new Dictionary<string, Dictionary<string, string>>();

        // Cached directories names
        private static string cachedBasePathPreviews = null;
        private static string cachedBasePathSaves = null;
        private static string cachedBasePathMeta = null;

        private static readonly byte[] MetaMagicHeader = { (byte)'R', (byte)'S', (byte)'M', (byte)'1' };

        public static List<string> metaFields = new List<string> { "seed", "scenario", "faction", "storyteller", "time", "storytellerDifficulty", "nbMods", "nbColony", "nbColonist", "playTime" };

        public static string TranslateTicksToTextIRLSeconds(int ticks)
        {
            if (ticks < 2500)
                return ticks.ToStringSecondsFromTicks();
            else
                return ticks.ToStringTicksToPeriodVerbose(true);
        }

        public static string FormatSize(long byteCount)
        {
            string[] suf = { "B", "KB", "MB", "GB", "TB", "PB", "EB" };
            if (byteCount == 0)
                return "0" + suf[0];
            long bytes = Math.Abs(byteCount);
            int place = Convert.ToInt32(Math.Floor(Math.Log(bytes, 1024)));
            double num = Math.Round(bytes / Math.Pow(1024, place), 1);
            return (Math.Sign(byteCount) * num).ToString() + suf[place];
        }

        public static string replaceLastOccurrence(string Source, string Find, string Replace)
        {
            int place = Source.LastIndexOf(Find, StringComparison.Ordinal);
            if (place == -1)
                return Source;

            return Source.Remove(place, Find.Length).Insert(place, Replace);
        }

        public static string getBasePathRSPreviews()
        {
            if (cachedBasePathPreviews != null && Directory.Exists(cachedBasePathPreviews))
                return cachedBasePathPreviews;

            string ret = Path.Combine(GenFilePaths.SaveDataFolderPath, "RimSaves", "Previews");
            if (!Directory.Exists(ret))
                Directory.CreateDirectory(ret);

            cachedBasePathPreviews = folderSepRectify(ret);
            return cachedBasePathPreviews;
        }

        public static string getBasePathSaves()
        {
            if (cachedBasePathSaves != null && Directory.Exists(cachedBasePathSaves))
                return cachedBasePathSaves;

            string ret = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
            if (!Directory.Exists(ret))
                Directory.CreateDirectory(ret);

            cachedBasePathSaves = folderSepRectify(ret);
            return cachedBasePathSaves;
        }

        public static string getBasePathRSMeta()
        {
            if (cachedBasePathMeta != null && Directory.Exists(cachedBasePathMeta))
                return cachedBasePathMeta;

            string ret = Path.Combine(GenFilePaths.SaveDataFolderPath, "RimSaves", "Meta");
            if (!Directory.Exists(ret))
                Directory.CreateDirectory(ret);

            cachedBasePathMeta = folderSepRectify(ret);
            return cachedBasePathMeta;
        }

        public static string folderSepRectify(string path)
        {
            if (Path.DirectorySeparatorChar == '\\')
                return path.Replace('/', '\\');
            else
                return path.Replace('\\', '/');
        }

        public static Texture2D loadPreview(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath))
                return null;

            if (cachedPreviews.TryGetValue(fullPath, out Texture2D existing))
            {
                if (existing != null)
                {
                    previewCacheOrder.Remove(fullPath);
                    previewCacheOrder.Add(fullPath);
                    return existing;
                }
                cachedPreviews.Remove(fullPath);
                previewCacheOrder.Remove(fullPath);
            }

            Texture2D tmp = customTexLoad(fullPath);
            if (tmp != null)
            {
                cachedPreviews[fullPath] = tmp;
                previewCacheOrder.Remove(fullPath);
                previewCacheOrder.Add(fullPath);

                while (previewCacheOrder.Count > MaxCachedPreviews)
                {
                    string oldestKey = previewCacheOrder[0];
                    previewCacheOrder.RemoveAt(0);
                    if (cachedPreviews.TryGetValue(oldestKey, out Texture2D oldTex))
                    {
                        cachedPreviews.Remove(oldestKey);
                        if (oldTex != null && oldTex != Tex.texBGNoPreview)
                        {
                            UnityEngine.Object.Destroy(oldTex);
                        }
                    }
                }
            }

            return tmp;
        }

        public static void removeCachedPreview(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath))
                return;

            previewCacheOrder.Remove(fullPath);
            if (cachedPreviews.TryGetValue(fullPath, out Texture2D oldTex))
            {
                cachedPreviews.Remove(fullPath);
                if (oldTex != null && oldTex != Tex.texBGNoPreview)
                {
                    UnityEngine.Object.Destroy(oldTex);
                }
            }
        }

        public static void updateCachedPreviewPath(string prevFP, string newFP)
        {
            if (cachedPreviews.TryGetValue(prevFP, out Texture2D tex))
            {
                cachedPreviews.Remove(prevFP);
                previewCacheOrder.Remove(prevFP);

                if (cachedPreviews.TryGetValue(newFP, out Texture2D existingNew) && existingNew != null && existingNew != tex && existingNew != Tex.texBGNoPreview)
                {
                    UnityEngine.Object.Destroy(existingNew);
                }

                cachedPreviews[newFP] = tex;
                previewCacheOrder.Remove(newFP);
                previewCacheOrder.Add(newFP);
            }
        }

        public static void updateCachedMetaPath(string prevFP, string newFP)
        {
            if (cachedMeta.TryGetValue(prevFP, out var meta))
            {
                cachedMeta.Remove(prevFP);
                cachedMeta[newFP] = meta;
            }
        }

        public static int getNumberActiveMods()
        {
            int ret = 0;
            foreach (var m in ModLister.AllInstalledMods)
            {
                if (m.Active)
                    ret++;
            }
            return ret;
        }

        public static int getNumberColonists()
        {
            int ret = 0;
            foreach (var m in Find.Maps)
            {
                ret += m.mapPawns.ColonistCount;
            }

            foreach (var c in Find.World.worldObjects.Caravans)
            {
                if (c.pawns != null)
                {
                    foreach (var p in c.pawns)
                    {
                        if (p.IsColonist)
                            ret++;
                    }
                }
            }

            return ret;
        }

        public static void updateMeta(string saveName)
        {
            try
            {
                Dictionary<string, string> meta = new Dictionary<string, string>();

                meta["seed"] = Find.World.info.seedString;
                meta["faction"] = Find.FactionManager.OfPlayer.Name;
                meta["nbMods"] = (ModLister.AllInstalledMods != null) ? getNumberActiveMods().ToString() : "";
                meta["scenario"] = (Find.Scenario != null) ? Find.Scenario.name : "";
                meta["storyteller"] = (Find.Storyteller != null) ? Find.Storyteller.def.LabelCap : "";
                meta["storytellerDifficulty"] = (Find.Storyteller != null && Find.Storyteller.difficulty != null) ? Find.Storyteller.difficultyDef.LabelCap : "";

                int nbColony = 0;
                foreach (var m in Find.Maps)
                {
                    if (m.IsPlayerHome)
                        nbColony++;
                }
                meta["nbColony"] = nbColony.ToString();
                meta["nbColonist"] = getNumberColonists().ToString();

                if (Find.GameInfo != null)
                {
                    TimeSpan timeSpan = new TimeSpan(0, 0, (int)Find.GameInfo.RealPlayTimeInteracting);
                    meta["playTime"] = $"{timeSpan.Days}{"LetterDay".Translate()} {timeSpan.Hours}{"LetterHour".Translate()} {timeSpan.Minutes}{"LetterMinute".Translate()} {timeSpan.Seconds}{"LetterSecond".Translate()}";
                }
                else
                {
                    meta["playTime"] = "";
                }

                Vector2 location = Vector2.zero;
                if (WorldRendererUtility.WorldRendered && Find.WorldSelector != null && Find.WorldSelector.SelectedTile >= 0)
                {
                    location = Find.WorldGrid.LongLatOf(Find.WorldSelector.SelectedTile);
                }
                else if (WorldRendererUtility.WorldRendered && Find.WorldSelector != null && Find.WorldSelector.NumSelectedObjects > 0)
                {
                    location = Find.WorldGrid.LongLatOf(Find.WorldSelector.FirstSelectedObject.Tile);
                }
                else if (Find.CurrentMap != null && Find.WorldGrid != null)
                {
                    location = Find.WorldGrid.LongLatOf(Find.CurrentMap.Tile);
                }
                else if (Find.WorldGrid != null)
                {
                    location = Find.WorldGrid.LongLatOf(0);
                }

                if (Find.TickManager != null)
                {
                    Season season = GenDate.Season((long)Find.TickManager.TicksAbs, location);
                    meta["time"] = GenDate.DateReadoutStringAt((long)Find.TickManager.TicksAbs, location) + " (" + season.Label() + ")";
                }
                else
                {
                    meta["time"] = "";
                }

                if (Find.Archive != null && Find.Archive.ArchivablesListForReading.Count > 0)
                {
                    var archivables = Find.Archive.ArchivablesListForReading;
                    StringBuilder sbIncidents = new StringBuilder();
                    int found = 0;

                    for (int i = archivables.Count - 1; i >= 0 && found < 15; i--)
                    {
                        if (archivables[i] is Letter cl)
                        {
                            if (found > 0)
                                sbIncidents.Append('\n');
                            found++;
                            sbIncidents.Append(cl.def.color.r)
                                .Append(',')
                                .Append(cl.def.color.g)
                                .Append(',')
                                .Append(cl.def.color.b)
                                .Append('-')
                                .Append(cl.Label);
                        }
                    }
                    meta["lastIncident"] = sbIncidents.ToString();
                }

                var previousMeta = getSaveMeta(saveName);
                if (previousMeta != null && previousMeta.TryGetValue("note", out string existingNote) && !string.IsNullOrEmpty(existingNote))
                {
                    meta["note"] = existingNote;
                }

                string fp = Path.Combine(getBasePathRSMeta(), saveName) + ".dat";
                cachedMeta[saveName] = meta;
                serialize(meta, fp);
            }
            catch (Exception e)
            {
                Log.Message("[RimSaves] :  " + e.Message);
            }
        }

        public static Dictionary<string, string> getSaveMeta(string saveName)
        {
            if (string.IsNullOrEmpty(saveName))
                return null;

            if (cachedMeta.TryGetValue(saveName, out var cached))
                return cached;

            string fp = Path.Combine(getBasePathRSMeta(), saveName) + ".dat";
            if (File.Exists(fp))
            {
                Dictionary<string, string> ret = unserialize(fp);
                if (ret != null)
                    cachedMeta[saveName] = ret;
                return ret;
            }
            return null;
        }

        public static void setSaveMeta(string saveName, Dictionary<string, string> data)
        {
            cachedMeta[saveName] = data;
            string fp = Path.Combine(getBasePathRSMeta(), saveName) + ".dat";
            serialize(data, fp);
        }

        public static Texture2D customTexLoad(string fullPath, int w = 64, int h = 64)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
                return null;

            try
            {
                byte[] oFileBytes = File.ReadAllBytes(fullPath);
                if (oFileBytes.Length <= 0)
                    return null;

                var texture = new Texture2D(w, h, TextureFormat.RGB24, false);
                texture.wrapMode = TextureWrapMode.Clamp;

                if (!texture.LoadImage(oFileBytes, markNonReadable: true) || texture.width <= 0 || texture.height <= 0)
                {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }
                return texture;
            }
            catch (Exception e)
            {
                logMsg("customTexLoad failed (" + fullPath + ") : " + e.Message);
                return null;
            }
        }

        public static string addPrefix(string fileName, bool fullPath = true)
        {
            string vfPrefix = "";
            if (Settings.curFolder != "Default" && Settings.curFolder != TRASH_FOLDER)
            {
                if (!fileName.Contains(VFOLDERSEP))
                    vfPrefix = Settings.curFolder + VFOLDERSEP;
            }

            return fullPath
                ? GenFilePaths.FilePathForSavedGame(vfPrefix + fileName)
                : vfPrefix + fileName;
        }

        public static void showFolderList(Action<string> cb, string folderToAvoid, bool showNbSave = true, bool includeTrash = false, Vector2? screenAnchorPos = null, float minWidth = 0f)
        {
            List<FolderMenuItem> items = new List<FolderMenuItem>();
            Settings.folders.Sort();

            if (Settings.folders.Remove("Default"))
            {
                Settings.folders.Insert(0, "Default");
            }

            Dictionary<string, int> countsByFolder = showNbSave ? getAllFolderSaveCounts() : null;

            foreach (string cfolder in Settings.folders)
            {
                if (folderToAvoid == cfolder)
                    continue;

                string nbs = "";
                if (showNbSave)
                {
                    int nb = (countsByFolder != null && countsByFolder.TryGetValue(cfolder, out int c)) ? c : 0;
                    nbs = " " + "ARS_nbSaves".Translate(nb);
                }

                string folderCapture = cfolder;
                bool isDefault = folderCapture.Equals("Default", StringComparison.OrdinalIgnoreCase);

                string label = isDefault
                    ? $"<color=#8CE68C>{folderCapture}{nbs}</color>"
                    : $"{folderCapture}{nbs}";

                Color iconColor = isDefault ? new Color(0.55f, 0.90f, 0.55f) : Color.white;

                items.Add(new FolderMenuItem(
                    label,
                    delegate { cb(folderCapture); },
                    Tex.texFolder,
                    iconColor
                ));
            }

            if (includeTrash && Settings.enableTrash && folderToAvoid != TRASH_FOLDER)
            {
                string trashLabel = "ARS_TrashFolderName".Translate().ToString();
                if (showNbSave)
                {
                    int nbTrash = (countsByFolder != null && countsByFolder.TryGetValue(TRASH_FOLDER, out int ct)) ? ct : 0;
                    trashLabel += " " + "ARS_nbSaves".Translate(nbTrash);
                }

                string coloredTrashLabel = $"<color=#FF8C66>{trashLabel}</color>";
                Color trashIconColor = new Color(1f, 0.55f, 0.40f);

                items.Add(new FolderMenuItem(
                    coloredTrashLabel,
                    delegate { cb(TRASH_FOLDER); },
                    Tex.texTrash,
                    trashIconColor
                ));
            }

            if (items.Count != 0)
            {
                if (screenAnchorPos.HasValue)
                {
                    Find.WindowStack.Add(new AnchoredFolderMenu(items, screenAnchorPos.Value, minWidth));
                }
                else
                {
                    List<FloatMenuOption> floatOptions = new List<FloatMenuOption>(items.Count);
                    foreach (var it in items)
                    {
                        floatOptions.Add(new FloatMenuOption(it.label, it.action, it.icon, it.iconColor));
                    }
                    Find.WindowStack.Add(new FloatMenu(floatOptions));
                }
            }
        }

        private static Dictionary<string, int> getAllFolderSaveCounts()
        {
            var counts = new Dictionary<string, int>();
            try
            {
                string savesDir = getBasePathSaves();
                foreach (string file in Directory.EnumerateFiles(savesDir, "*.rws"))
                {
                    string name = Path.GetFileName(file);
                    int idx = name.IndexOf(VFOLDERSEP, StringComparison.Ordinal);
                    string folder = (idx > 0) ? name.Substring(0, idx) : "Default";
                    counts[folder] = counts.TryGetValue(folder, out int cur) ? cur + 1 : 1;
                }
            }
            catch (Exception)
            {
            }
            return counts;
        }

        public static void changeFolder(string cfolder, Dialog_FileList instance)
        {
            Settings.curFolder = cfolder;
            curModRef.WriteSettings();
            DialogNeedOrdering = true;
            Dialog_FileList_Patch.InvalidateDialogCaches();
            Traverse.Create(instance).Method("ReloadFiles").GetValue();
        }

        public static void getVFPosFromPath(string path, out int pos1, out int pos2)
        {
            pos1 = 0;
            pos2 = path.IndexOf(VFOLDERSEP, StringComparison.Ordinal);

            for (int i = pos2; i > 0; i--)
            {
                if (path[i] == Path.DirectorySeparatorChar)
                {
                    pos1 = i + 1;
                    break;
                }
            }
        }

        public static string getFilenameWithoutVF(string fn)
        {
            int pos1 = fn.IndexOf(VFOLDERSEP, StringComparison.Ordinal);
            if (pos1 >= 0)
                return fn.Substring(pos1 + 3);
            return fn;
        }

        public static int getNbSavesInVF(string vf)
        {
            try
            {
                string savesDir = getBasePathSaves();
                int count = 0;
                if (vf == "Default")
                {
                    foreach (string file in Directory.EnumerateFiles(savesDir, "*.rws"))
                    {
                        if (!Path.GetFileName(file).Contains(VFOLDERSEP))
                            count++;
                    }
                }
                else
                {
                    string prefix = vf + VFOLDERSEP;
                    foreach (string file in Directory.EnumerateFiles(savesDir, "*.rws"))
                    {
                        if (Path.GetFileName(file).StartsWith(prefix, StringComparison.Ordinal))
                            count++;
                    }
                }
                return count;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public static void renameCurFolder(string newName)
        {
            string text = getBasePathSaves();
            DirectoryInfo directoryInfo = new DirectoryInfo(text);

            string curPrefix = Settings.curFolder + VFOLDERSEP;
            string newPrefix = newName + VFOLDERSEP;

            var res = directoryInfo.GetFiles("*.rws")
                .Where(f => f.Name.StartsWith(curPrefix, StringComparison.Ordinal))
                .ToList();

            foreach (var file in res)
            {
                string newPath = Path.Combine(text, ReplaceFirst(file.Name, curPrefix, newPrefix));
                File.Move(file.FullName, newPath);
            }

            string text2 = getBasePathRSPreviews();
            directoryInfo = new DirectoryInfo(text2);
            var previewFiles = directoryInfo.GetFiles()
                .Where(f => (f.Extension == ".jpg" || f.Extension == ".dat") && f.Name.StartsWith(curPrefix, StringComparison.Ordinal))
                .ToList();

            foreach (var file in previewFiles)
            {
                string newPath = Path.Combine(text2, ReplaceFirst(file.Name, curPrefix, newPrefix));
                File.Move(file.FullName, newPath);
                updateCachedPreviewPath(file.FullName, newPath);
            }

            text2 = getBasePathRSMeta();
            directoryInfo = new DirectoryInfo(text2);
            var metaFiles = directoryInfo.GetFiles("*.dat")
                .Where(f => f.Name.StartsWith(curPrefix, StringComparison.Ordinal))
                .ToList();

            foreach (var file in metaFiles)
            {
                string newPath = Path.Combine(text2, ReplaceFirst(file.Name, curPrefix, newPrefix));
                File.Move(file.FullName, newPath);
                updateCachedMetaPath(file.FullName, newPath);
            }

            int idx = Settings.folders.FindIndex(ind => ind.Equals(Settings.curFolder));
            if (idx >= 0)
                Settings.folders[idx] = newName;
            Settings.curFolder = newName;
            curModRef.WriteSettings();
        }

        public static bool isValidFilename(string fn)
        {
            return !string.IsNullOrEmpty(fn) && fn.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        public static void logMsg(string msg)
        {
            Log.Message("[RimSaves] " + msg);
        }

        public static bool ControlIsHeld
        {
            get { return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand); }
        }

        public static object Serializer { get; private set; }

        static void serialize(Dictionary<string, string> data, string path)
        {
            if (data == null)
                return;

            var snapshot = new Dictionary<string, string>(data);
            Task.Run(() =>
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096))
                    using (var writer = new BinaryWriter(fs, Encoding.UTF8))
                    {
                        writer.Write(MetaMagicHeader);
                        writer.Write(snapshot.Count);
                        foreach (var el in snapshot)
                        {
                            writer.Write(el.Key ?? string.Empty);
                            writer.Write(el.Value ?? string.Empty);
                        }
                    }
                }
                catch (Exception e)
                {
                    logMsg("serialize failed (" + path + ") : " + e.Message);
                }
            });
        }

        public static Dictionary<string, string> unserialize(string path)
        {
            if (!File.Exists(path))
                return null;

            try
            {
                byte[] raw = File.ReadAllBytes(path);
                if (raw.Length >= 8 &&
                    raw[0] == MetaMagicHeader[0] &&
                    raw[1] == MetaMagicHeader[1] &&
                    raw[2] == MetaMagicHeader[2] &&
                    raw[3] == MetaMagicHeader[3])
                {
                    using (var ms = new MemoryStream(raw, 4, raw.Length - 4))
                    using (var reader = new BinaryReader(ms, Encoding.UTF8))
                    {
                        int count = reader.ReadInt32();
                        var ret = new Dictionary<string, string>(count);
                        for (int i = 0; i < count; i++)
                        {
                            string key = reader.ReadString();
                            string val = reader.ReadString();
                            ret[key] = val;
                        }
                        return ret;
                    }
                }

                // retro-compat 
                string text = Encoding.UTF8.GetString(raw);
                string[] parts = text.Split(',');
                Dictionary<string, string> legacyRet = null;
                foreach (var cp in parts)
                {
                    int sepIdx = cp.IndexOf(':');
                    if (sepIdx < 0)
                        continue;

                    if (legacyRet == null)
                        legacyRet = new Dictionary<string, string>();
                    legacyRet[Uri.UnescapeDataString(cp.Substring(0, sepIdx))] = Uri.UnescapeDataString(cp.Substring(sepIdx + 1));
                }

                if (legacyRet != null)
                {
                    serialize(legacyRet, path);
                }
                return legacyRet;
            }
            catch (Exception e)
            {
                logMsg("unserialize failed (" + path + ") : " + e.Message);
                return null;
            }
        }

        public static string getUniqueSuffix()
        {
            return "." + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        }

        public static string SanitizeFileName(string fileName, char replacementChar = '-')
        {
            var blackList = new HashSet<char>(Path.GetInvalidFileNameChars());
            var output = fileName.ToCharArray();
            for (int i = 0, ln = output.Length; i < ln; i++)
            {
                if (blackList.Contains(output[i]))
                {
                    output[i] = replacementChar;
                }
            }
            return new string(output);
        }

        public static void showSaveOrderModeList()
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();
            list.Add(new FloatMenuOption(OPTNSTART + "ARS_SaveOrderByDateDESC".Translate(), delegate
            {
                Settings.currentSavesOrderMode = 1;
                DialogNeedOrdering = true;
            }));

            list.Add(new FloatMenuOption(OPTNSTART + "ARS_SaveOrderByDateASC".Translate(), delegate
            {
                Settings.currentSavesOrderMode = 2;
                DialogNeedOrdering = true;
            }));

            list.Add(new FloatMenuOption(OPTNSTART + "ARS_SaveOrderByNameDESC".Translate(), delegate
            {
                Settings.currentSavesOrderMode = 3;
                DialogNeedOrdering = true;
            }));

            list.Add(new FloatMenuOption(OPTNSTART + "ARS_SaveOrderByNameASC".Translate(), delegate
            {
                Settings.currentSavesOrderMode = 4;
                DialogNeedOrdering = true;
            }));

            list.Add(new FloatMenuOption(OPTNSTART + "ARS_SaveOrderBySizeDESC".Translate(), delegate
            {
                Settings.currentSavesOrderMode = 5;
                DialogNeedOrdering = true;
            }));

            list.Add(new FloatMenuOption(OPTNSTART + "ARS_SaveOrderBySizeASC".Translate(), delegate
            {
                Settings.currentSavesOrderMode = 6;
                DialogNeedOrdering = true;
            }));

            Find.WindowStack.Add(new FloatMenu(list));
        }

        public static void deleteSaveMetas(string prefixedFileName)
        {
            string pathPreviewBase = getBasePathRSPreviews();
            string pathPreviewDat = Path.Combine(pathPreviewBase, prefixedFileName + ".dat");
            string pathPreviewJpg = Path.Combine(pathPreviewBase, prefixedFileName + ".jpg");

            removeCachedPreview(pathPreviewDat);
            removeCachedPreview(pathPreviewJpg);

            string pathPreview = File.Exists(pathPreviewDat) ? pathPreviewDat : pathPreviewJpg;
            if (File.Exists(pathPreview))
            {
                try
                {
                    File.Delete(pathPreview);
                }
                catch (Exception)
                {
                    Log.Message("Cannot delete " + pathPreview);
                }
            }

            cachedMeta.Remove(prefixedFileName);
            string pathMeta = Path.Combine(getBasePathRSMeta(), prefixedFileName + ".dat");
            if (File.Exists(pathMeta))
            {
                try
                {
                    File.Delete(pathMeta);
                }
                catch (Exception)
                {
                    Log.Message("Cannot delete " + pathMeta);
                }
            }
        }

        public static void keepLatestSaves(string predicate, int max)
        {
            string path = getBasePathSaves();
            string prefix = (Settings.curFolder != "Default") ? Settings.curFolder + VFOLDERSEP : "";

            DirectoryInfo directoryInfo = new DirectoryInfo(path);
            var res = directoryInfo.GetFiles("*.rws")
                .Where(f => f.Name.StartsWith(prefix + predicate, StringComparison.Ordinal))
                .OrderByDescending(f => f.LastWriteTime);

            foreach (var el in res.Skip(max))
            {
                string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(el.Name);
                string prefixedFileName = addPrefix(fileNameWithoutExtension, false);
                el.Delete();
                deleteSaveMetas(prefixedFileName);
            }
        }

        public static string ReplaceFirst(string str, string term, string replace)
        {
            int position = str.IndexOf(term, StringComparison.Ordinal);
            if (position < 0)
                return str;

            return str.Substring(0, position) + replace + str.Substring(position + term.Length);
        }


        public static void moveToTrash(string prefixedFileName)
        {
            try
            {
                // extraction du dosssier d'origine et du nom brut
                string originFolder = "Default";
                string baseName = prefixedFileName;
                int idx = prefixedFileName.IndexOf(VFOLDERSEP, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    originFolder = prefixedFileName.Substring(0, idx);
                    baseName = prefixedFileName.Substring(idx + VFOLDERSEP.Length);
                }

                string trashPrefixedName = $"{TRASH_FOLDER}{VFOLDERSEP}{originFolder}__{baseName}";

                // Gestion des doublons dans la corbeille
                string savesDir = getBasePathSaves();
                string srcRws = Path.Combine(savesDir, prefixedFileName + ".rws");
                string dstRws = Path.Combine(savesDir, trashPrefixedName + ".rws");
                int suffix = 1;
                while (File.Exists(dstRws))
                {
                    trashPrefixedName = $"{TRASH_FOLDER}{VFOLDERSEP}{originFolder}__{baseName} ({suffix++})";
                    dstRws = Path.Combine(savesDir, trashPrefixedName + ".rws");
                }

                if (File.Exists(srcRws))
                    File.Move(srcRws, dstRws);

                // Déplacement de la preview
                string previewDir = getBasePathRSPreviews();
                string srcPrev = Path.Combine(previewDir, prefixedFileName + ".dat");
                if (!File.Exists(srcPrev))
                    srcPrev = Path.Combine(previewDir, prefixedFileName + ".jpg");
                if (File.Exists(srcPrev))
                {
                    string dstPrev = Path.Combine(previewDir, trashPrefixedName + ".dat");
                    File.Move(srcPrev, dstPrev);
                    updateCachedPreviewPath(srcPrev, dstPrev);
                }

                // move des meta + ajout du ts de suppression
                string metaDir = getBasePathRSMeta();
                string srcMeta = Path.Combine(metaDir, prefixedFileName + ".dat");
                var meta = getSaveMeta(prefixedFileName) ?? new Dictionary<string, string>();
                meta["deletedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();

                cachedMeta.Remove(prefixedFileName);
                if (File.Exists(srcMeta))
                    File.Delete(srcMeta);

                string dstMeta = Path.Combine(metaDir, trashPrefixedName + ".dat");
                cachedMeta[trashPrefixedName] = meta;
                serializeSync(meta, dstMeta);
            }
            catch (Exception e)
            {
                logMsg("moveToTrash error : " + e.Message);
            }
        }

        public static void restoreFromTrash(string trashPrefixedName)
        {
            try
            {
                string payload = getFilenameWithoutVF(trashPrefixedName);
                string targetFolder = "Default";
                string baseName = payload;

                int sepIdx = payload.IndexOf("__", StringComparison.Ordinal);
                if (sepIdx > 0)
                {
                    string parsedFolder = payload.Substring(0, sepIdx);
                    baseName = payload.Substring(sepIdx + 2);

                    if (!string.IsNullOrEmpty(parsedFolder) && !parsedFolder.Equals(TRASH_FOLDER, StringComparison.OrdinalIgnoreCase))
                    {
                        targetFolder = parsedFolder;
                        if (targetFolder != "Default" && !Settings.folders.Contains(targetFolder))
                        {
                            Settings.folders.Add(targetFolder);
                            curModRef?.WriteSettings();
                        }
                    }
                }

                string restoredPrefixed = (targetFolder == "Default") ? baseName : $"{targetFolder}{VFOLDERSEP}{baseName}";
                string savesDir = getBasePathSaves();
                string srcRws = Path.Combine(savesDir, trashPrefixedName + ".rws");
                string dstRws = Path.Combine(savesDir, restoredPrefixed + ".rws");

                int suffix = 1;
                while (File.Exists(dstRws))
                {
                    string newBase = $"{baseName} #{suffix++}";
                    restoredPrefixed = (targetFolder == "Default") ? newBase : $"{targetFolder}{VFOLDERSEP}{newBase}";
                    dstRws = Path.Combine(savesDir, restoredPrefixed + ".rws");
                }

                if (File.Exists(srcRws))
                    File.Move(srcRws, dstRws);

                // Restauration de la preview
                string previewDir = getBasePathRSPreviews();
                string srcPrev = Path.Combine(previewDir, trashPrefixedName + ".dat");
                if (File.Exists(srcPrev))
                {
                    string dstPrev = Path.Combine(previewDir, restoredPrefixed + ".dat");
                    File.Move(srcPrev, dstPrev);
                    updateCachedPreviewPath(srcPrev, dstPrev);
                }

                // restauration des meta (en retirant deletedAt)
                string metaDir = getBasePathRSMeta();
                string srcMeta = Path.Combine(metaDir, trashPrefixedName + ".dat");
                var meta = getSaveMeta(trashPrefixedName);
                cachedMeta.Remove(trashPrefixedName);
                if (File.Exists(srcMeta))
                    File.Delete(srcMeta);

                if (meta != null)
                {
                    meta.Remove("deletedAt");
                    string dstMeta = Path.Combine(metaDir, restoredPrefixed + ".dat");
                    cachedMeta[restoredPrefixed] = meta;
                    serializeSync(meta, dstMeta);
                }
            }
            catch (Exception e)
            {
                logMsg("restoreFromTrash error : " + e.Message);
            }
        }

        public static void purgeExpiredTrashAsync(int retentionDays)
        {
            if (retentionDays <= 0)
                return;

            Task.Run(() =>
            {
                try
                {
                    long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    long cutoffUnix = DateTimeOffset.UtcNow.AddDays(-retentionDays).ToUnixTimeSeconds();
                    string savesDir = getBasePathSaves();
                    string trashPrefix = TRASH_FOLDER + VFOLDERSEP;

                    foreach (string rwsPath in Directory.EnumerateFiles(savesDir, trashPrefix + "*.rws"))
                    {
                        string trashPrefixedName = Path.GetFileNameWithoutExtension(rwsPath);
                        string metaPath = Path.Combine(getBasePathRSMeta(), trashPrefixedName + ".dat");

                        var meta = unserialize(metaPath);
                        if (meta != null && meta.TryGetValue("deletedAt", out string delStr) && long.TryParse(delStr, out long delUnix))
                        {
                            if (delUnix < cutoffUnix)
                            {
                                try { File.Delete(rwsPath); } catch { }
                                string prevDat = Path.Combine(getBasePathRSPreviews(), trashPrefixedName + ".dat");
                                if (File.Exists(prevDat))
                                    try { File.Delete(prevDat); } catch { }
                                if (File.Exists(metaPath))
                                    try { File.Delete(metaPath); } catch { }
                            }
                        }
                        else
                        {
                            // sécurité : si deletedAt est absent (vieille sauvegarde ou écriture interrompue),
                            // on initialise deletedAt à maintenant au lieu de se fier à LastWriteTimeUtc du .rws
                            if (meta == null)
                                meta = new Dictionary<string, string>();
                            meta["deletedAt"] = nowUnix.ToString();
                            serializeSync(meta, metaPath);
                        }
                    }
                }
                catch (Exception e)
                {
                    logMsg("purgeExpiredTrashAsync error : " + e.Message);
                }
            });
        }

        public static void serializeSync(Dictionary<string, string> data, string path)
        {
            if (data == null || string.IsNullOrEmpty(path))
                return;

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tmpPath = path + ".tmp";
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096))
                using (var bw = new BinaryWriter(fs, System.Text.Encoding.UTF8))
                {
                    bw.Write(new byte[] { (byte)'R', (byte)'S', (byte)'M', (byte)'1' });
                    bw.Write(data.Count);
                    foreach (var kv in data)
                    {
                        bw.Write(kv.Key ?? "");
                        bw.Write(kv.Value ?? "");
                    }
                }

                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tmpPath, path);
            }
            catch (Exception e)
            {
                logMsg("serializeSync error : " + e.Message);
            }
        }

        public static string getTrashRemainingTimeText(string trashPrefixedName)
        {
            if (Settings.trashRetentionDays <= 0)
                return null;

            var meta = getSaveMeta(trashPrefixedName);
            if (meta == null || !meta.TryGetValue("deletedAt", out string delStr) || !long.TryParse(delStr, out long delUnix))
                return null;

            long expireUnix = delUnix + (Settings.trashRetentionDays * 86400L);
            long remainingSec = expireUnix - DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (remainingSec <= 0)
                return "< 1h";

            TimeSpan ts = TimeSpan.FromSeconds(remainingSec);
            if (ts.TotalDays >= 1)
                return $"{(int)ts.TotalDays}{"LetterDay".Translate()} {ts.Hours}{"LetterHour".Translate()}";
            if (ts.TotalHours >= 1)
                return $"{(int)ts.TotalHours}{"LetterHour".Translate()}";

            return "< 1h";
        }


        public struct FolderMenuItem
        {
            public string label;
            public Action action;
            public Texture2D icon;
            public Color iconColor;

            public FolderMenuItem(string label, Action action, Texture2D icon, Color iconColor)
            {
                this.label = label;
                this.action = action;
                this.icon = icon;
                this.iconColor = iconColor;
            }
        }

        public class AnchoredFolderMenu : Window
        {
            private readonly List<FolderMenuItem> items;
            private readonly Vector2 anchorPos;
            private readonly float exactWidth;
            private Vector2 scrollPos = Vector2.zero;

            private const float RowHeight = 30f;
            private const float MaxVisibleHeight = 360f;

            public override Vector2 InitialSize
            {
                get
                {
                    float contentHeight = items.Count * RowHeight;
                    float height = Mathf.Min(contentHeight, MaxVisibleHeight) + (Margin * 2f);
                    return new Vector2(exactWidth, height);
                }
            }

            protected override float Margin => 4f;

            public AnchoredFolderMenu(List<FolderMenuItem> items, Vector2 screenPos, float exactWidth)
            {
                this.items = items;
                this.anchorPos = screenPos;
                this.exactWidth = exactWidth;

                layer = WindowLayer.Super;
                closeOnClickedOutside = true;
                doWindowBackground = true;
                drawShadow = true;
                preventCameraMotion = false;
                onlyOneOfTypeAllowed = true;
            }

            protected override void SetInitialSizeAndPosition()
            {
                base.SetInitialSizeAndPosition();
                float x = Mathf.Min(anchorPos.x, UI.screenWidth - windowRect.width);
                float y = Mathf.Min(anchorPos.y, UI.screenHeight - windowRect.height);
                windowRect.x = Mathf.Max(0f, x);
                windowRect.y = Mathf.Max(0f, y);
            }

            public override void DoWindowContents(Rect inRect)
            {
                float totalHeight = items.Count * RowHeight;
                bool needsScroll = totalHeight > inRect.height;
                float rowWidth = needsScroll ? (inRect.width - 16f) : inRect.width;

                Rect viewRect = new Rect(0f, 0f, rowWidth, totalHeight);
                Widgets.BeginScrollView(inRect, ref scrollPos, viewRect, needsScroll);
                try
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        FolderMenuItem item = items[i];
                        float curY = i * RowHeight;
                        Rect rowRect = new Rect(0f, curY, rowWidth, RowHeight);

                        if (i % 2 == 1)
                            Widgets.DrawAltRect(rowRect);

                        Widgets.DrawHighlightIfMouseover(rowRect);

                        float textX = 6f;
                        if (item.icon != null)
                        {
                            Rect iconRect = new Rect(6f, curY + (RowHeight - 20f) / 2f, 20f, 20f);
                            GUI.color = item.iconColor;
                            GUI.DrawTexture(iconRect, item.icon);
                            GUI.color = Color.white;
                            textX = 32f;
                        }

                        Text.Font = GameFont.Small;
                        Text.Anchor = TextAnchor.MiddleLeft;
                        Rect labelRect = new Rect(textX, curY, rowWidth - textX - 6f, RowHeight);
                        Widgets.Label(labelRect, item.label);
                        Text.Anchor = TextAnchor.UpperLeft;

                        if (Widgets.ButtonInvisible(rowRect))
                        {
                            item.action?.Invoke();
                            Close();
                            break;
                        }
                    }
                }
                finally
                {
                    Widgets.EndScrollView();
                }
            }
        }

        public static List<string> negativeIncidents = null;
        public static List<string> positiveIncidents = null;
        static public bool focusedNameArea = false;
        static public bool DialogNeedOrdering = true;

        public static GCQS GCQSI;
        public static readonly string VFOLDERSEP = "#§#";
        public static readonly string OPTNSTART = "-            ";
        public static readonly string TRASH_FOLDER = "__Trash__";
        public static RimSaves curModRef;
        public static readonly string RSRelease = "RimSaves NX rev30";
    }
}
