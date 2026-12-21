using System.Collections.Generic;
using System.Linq;
using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Verse.Sound;

namespace aRandomKiwi.ARS
{
    [StaticConstructorOnStartup]
    internal static class Dialog_FileList_Patch
    {
        public static bool needReload = false;

        // Délégué mis en cache (remplace Traverse.Create().Method("FileNameColor") dans la boucle)
        private static readonly Func<Dialog_FileList, SaveFileInfo, Color> FileNameColorDelegate =
            AccessTools.MethodDelegate<Func<Dialog_FileList, SaveFileInfo, Color>>(
                AccessTools.Method(typeof(Dialog_FileList), "FileNameColor"));

        private static readonly Regex UniqueSuffixRegex = new Regex(@"\.[0-9]{5,}$", RegexOptions.Compiled);

        private static Vector2 noteScrollPosition = Vector2.zero;

        // Caches
        private static string cachedSelectedSave = null;
        private static string cachedSelectedSaveSizeStr = "";
        private static string cachedSelectedTrashInfo = "";
        private static Texture2D cachedSelectedPreview = null;

        private static string cachedFolderForCount = null;
        private static int cachedFolderSaveCount = 0;
        private static float lastFolderCountCheckTime = -10f;

        private static int cachedTrashCount = 0;
        private static float lastTrashCountCheckTime = -10f;

        private static readonly Dictionary<string, string> cachedMetaLabelKeys = new Dictionary<string, string>();

        public static void InvalidateDialogCaches()
        {
            cachedSelectedSave = null;
            cachedSelectedSaveSizeStr = "";
            cachedSelectedTrashInfo = "";
            cachedSelectedPreview = null;
            cachedFolderForCount = null;
            lastFolderCountCheckTime = -10f;
            lastTrashCountCheckTime = -10f;
            noteScrollPosition = Vector2.zero;
        }

        private static bool MatchesFilter(string displayName, string prefixedFileName, string filterLower)
        {
            if (displayName.IndexOf(filterLower, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (Settings.searchInNotes)
            {
                var meta = Utils.getSaveMeta(prefixedFileName);
                if (meta != null && meta.TryGetValue("note", out string note) && !string.IsNullOrEmpty(note))
                {
                    if (note.IndexOf(filterLower, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }

            return false;
        }

        private static string GetMetaTranslationKey(string fieldKey)
        {
            if (!cachedMetaLabelKeys.TryGetValue(fieldKey, out string transKey))
            {
                transKey = "ARS_SavePreview" + fieldKey.CapitalizeFirst();
                cachedMetaLabelKeys[fieldKey] = transKey;
            }
            return transKey;
        }

        [HarmonyPatch(typeof(Window), "PostClose")]
        public class PostClose_Patch
        {
            [HarmonyPostfix]
            public static void Listener(Window __instance)
            {
                if (!(__instance is Dialog_SaveFileList
                    || __instance is Dialog_SaveFileList_Load
                    || __instance is Dialog_SaveFileList_Save))
                {
                    return;
                }

                if (Settings.curFolder == Utils.TRASH_FOLDER)
                {
                    Settings.curFolder = "Default";
                    Utils.curModRef?.WriteSettings();
                    InvalidateDialogCaches();
                }
            }
        }

        [HarmonyPatch(typeof(Dialog_FileList), "get_InitialSize")]
        public class get_InitialSize
        {
            [HarmonyPrefix]
            public static bool Listener(Dialog_FileList __instance, ref Vector2 __result, ref string ___typingName)
            {
                if (!(__instance is Dialog_SaveFileList
                    || __instance is Dialog_SaveFileList_Load
                    || __instance is Dialog_SaveFileList_Save))
                {
                    return true;
                }

                if (Settings.curFolder == Utils.TRASH_FOLDER)
                {
                    Settings.curFolder = "Default";
                    Utils.curModRef.WriteSettings();
                    Traverse.Create(__instance).Method("ReloadFiles").GetValue();
                }

                Utils.focusedNameArea = false;
                Utils.DialogNeedOrdering = true;
                InvalidateDialogCaches();

                __result = new Vector2(1036f, 700f);
                Utils.initDialog = true;
                Utils.selectedSave = "";
                Utils.selectedSaves.Clear();
                Utils.selectedSavesToRestore.Clear();

                if (Settings.uniqueSaveName)
                {
                    if (UniqueSuffixRegex.IsMatch(___typingName))
                    {
                        ___typingName = UniqueSuffixRegex.Replace(___typingName, "");
                    }
                    ___typingName += Utils.getUniqueSuffix();
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(Dialog_FileList), "DoWindowContents")]
        public class DoWindowContents
        {
            [HarmonyPrefix]
            public static bool Listener(Dialog_FileList __instance, Rect inRect,
                ref List<SaveFileInfo> ___files, ref float ___bottomAreaHeight, ref Vector2 ___scrollPosition, ref string ___interactButLabel, ref string ___typingName, bool ___focusedNameArea)
            {
                try
                {
                    if (!(__instance is Dialog_SaveFileList
                        || __instance is Dialog_SaveFileList_Load
                        || __instance is Dialog_SaveFileList_Save))
                        return true;

                    if (Utils.DialogNeedOrdering)
                    {
                        if (Settings.currentSavesOrderMode == 1)
                            ___files = ___files.OrderByDescending(o => o.LastWriteTime).ToList();
                        else if (Settings.currentSavesOrderMode == 2)
                            ___files = ___files.OrderBy(o => o.LastWriteTime).ToList();
                        else if (Settings.currentSavesOrderMode == 3)
                            ___files = ___files.OrderByDescending(o => o.FileName).ToList();
                        else if (Settings.currentSavesOrderMode == 4)
                            ___files = ___files.OrderBy(o => o.FileName).ToList();
                        else if (Settings.currentSavesOrderMode == 5)
                            ___files = ___files.OrderByDescending(o => o.FileInfo.Length).ToList();
                        else if (Settings.currentSavesOrderMode == 6)
                            ___files = ___files.OrderBy(o => o.FileInfo.Length).ToList();

                        Utils.DialogNeedOrdering = false;
                    }

                    string filterLower = string.IsNullOrEmpty(Utils.filter) ? "" : Utils.filter.ToLowerInvariant();
                    bool hasFilter = filterLower.Length > 0;

                    // Comptage des lignes filtrées + calcul de la taille des sauvegardes sélectionnées sans allouer de widgets
                    int nbRow = 0;
                    long selectedSavesSize = 0;
                    bool hasSelection = Utils.selectedSaves.Count > 0;

                    for (int i = 0; i < ___files.Count; i++)
                    {
                        SaveFileInfo current = ___files[i];
                        string rawName = Path.GetFileNameWithoutExtension(current.FileInfo.Name);
                        string displayName = rawName;
                        int vfIdx = displayName.IndexOf(Utils.VFOLDERSEP, StringComparison.Ordinal);
                        if (vfIdx >= 0)
                            displayName = displayName.Substring(vfIdx + 3);

                        string prefixed = Utils.addPrefix(rawName, false);
                        if (!hasFilter || MatchesFilter(displayName, prefixed, filterLower))
                            nbRow++;

                        if (hasSelection && Utils.selectedSaves.Contains(prefixed))
                            selectedSavesSize += current.FileInfo.Length;
                    }

                    bool isSaveDialog = (__instance is Dialog_SaveFileList_Save);
                    Vector2 vector = new Vector2(inRect.width - 15f - 40f, 40f);
                    inRect.height -= 45f;
                    float y = vector.y;
                    float height = nbRow * y;
                    Rect viewRect = new Rect(300f, 0f, inRect.width - 356f, height);
                    Rect outRect = new Rect(inRect.AtZero());
                    outRect.x = 340f;
                    outRect.width = inRect.width - 340f;
                    outRect.height -= ___bottomAreaHeight + 70f;
                    outRect.y += 70f;

                    // Search area
                    Rect searchSelRect = new Rect(inRect.AtZero());
                    searchSelRect.width = inRect.width - (340f + 32f + 15f);
                    searchSelRect.height = 32f;
                    searchSelRect.x = 376f;

                    // Search icon
                    Rect searchSelRectIcon = new Rect(inRect.AtZero());
                    searchSelRectIcon.width = 32f;
                    searchSelRectIcon.height = 32f;
                    searchSelRectIcon.x = 340f;

                    bool isInTrash = (Settings.curFolder == Utils.TRASH_FOLDER);
                    bool showTrashBtn = (Settings.enableTrash || isInTrash);

                    // Folder selector : n'enlève les 36f que si le bouton Corbeille est visible (aucun gap sinon)
                    Rect folderSelRect = new Rect(inRect.AtZero());
                    folderSelRect.width = inRect.width - 340f - 150f - 8f - 36f - 36f - 36f - (showTrashBtn ? 36f : 0f);
                    folderSelRect.x = 374f;
                    folderSelRect.y += 36f;
                    folderSelRect.height = 32f;

                    Rect folderContentOrder = new Rect(folderSelRect);
                    folderContentOrder.width = 32f;
                    folderContentOrder.x = folderSelRect.x + folderSelRect.width + 4f;

                    Rect folderSelRectBtnAdd = new Rect(folderContentOrder);
                    folderSelRectBtnAdd.width = 32f;
                    folderSelRectBtnAdd.x = folderContentOrder.x + folderContentOrder.width + 4f;

                    Rect folderSelRectBtnEdit = new Rect(folderSelRectBtnAdd);
                    folderSelRectBtnEdit.x += folderSelRectBtnAdd.width + 4f;

                    Rect folderSelRectBtnMassMove = new Rect(folderSelRectBtnEdit);
                    folderSelRectBtnMassMove.x += folderSelRectBtnEdit.width + 4f;

                    Rect folderSelRectBtnDel = new Rect(folderSelRectBtnMassMove);
                    folderSelRectBtnDel.x += folderSelRectBtnMassMove.width + 4f;

                    Rect folderSelTrashBtn = new Rect(folderSelRectBtnDel);
                    if (showTrashBtn)
                    {
                        folderSelTrashBtn.x += folderSelRectBtnDel.width + 4f;
                    }

                    // Bouton "Tout sélectionner" placé tout à droite (après la corbeille si affichée, ou directement après Supprimer sinon)
                    Rect folderSelAllSaves = new Rect(showTrashBtn ? folderSelTrashBtn : folderSelRectBtnDel);
                    folderSelAllSaves.x += 36f;

                    // Mise en cache de la preview et de la taille disque pour éviter File.Exists / FileInfo à chaque frame
                    if (Utils.selectedSave != cachedSelectedSave)
                    {
                        cachedSelectedSave = Utils.selectedSave;
                        cachedSelectedPreview = null;
                        cachedSelectedSaveSizeStr = "";


                        if (!string.IsNullOrEmpty(cachedSelectedSave))
                        {
                            string previewpathBase = Utils.getBasePathRSPreviews();
                            string previewpath = Path.Combine(previewpathBase, cachedSelectedSave) + ".dat";
                            if (!File.Exists(previewpath))
                                previewpath = Path.Combine(previewpathBase, cachedSelectedSave) + ".jpg";

                            if (File.Exists(previewpath))
                                cachedSelectedPreview = Utils.loadPreview(previewpath);

                            string saveFilePath = Path.Combine(Utils.getBasePathSaves(), cachedSelectedSave + ".rws");
                            if (File.Exists(saveFilePath))
                                cachedSelectedSaveSizeStr = Utils.FormatSize(new FileInfo(saveFilePath).Length);
                        }

                        cachedSelectedTrashInfo = "";
                        if (isInTrash && !string.IsNullOrEmpty(cachedSelectedSave))
                        {
                            string remaining = Utils.getTrashRemainingTimeText(cachedSelectedSave);
                            string payload = Utils.getFilenameWithoutVF(cachedSelectedSave);
                            string originFolder = "Default";
                            int sepIdx = payload.IndexOf("__", StringComparison.Ordinal);
                            if (sepIdx > 0)
                                originFolder = payload.Substring(0, sepIdx);

                            if (!string.IsNullOrEmpty(remaining))
                                cachedSelectedTrashInfo = "ARS_TrashBannerInfo".Translate(originFolder, remaining).ToString();
                            else
                                cachedSelectedTrashInfo = "ARS_TrashBannerOriginOnly".Translate(originFolder).ToString();
                        }
                    }

                    Texture2D preview = cachedSelectedPreview ?? Tex.texBGNoPreview;

                    if (Widgets.ButtonImage(new Rect(0f, 0f, 335f, 220f), preview, Color.white, Color.yellow))
                    {
                        Find.WindowStack.Add(new Dialog_ShowPreview(preview));
                    }

                    // Filter icon & field
                    Widgets.ButtonImage(searchSelRectIcon, Tex.texSearch, Color.white, Color.white);
                    GUI.SetNextControlName("ARS_SearchBar");
                    Utils.filter = Widgets.TextField(searchSelRect, Utils.filter);
                    if (Utils.initDialog)
                    {
                        if (___bottomAreaHeight <= 10f)
                            UI.FocusControl("ARS_SearchBar", __instance);
                        Utils.initDialog = false;
                    }

                    if (isSaveDialog)
                    {
                        DoTypeInField(inRect.AtZero(), ref ___typingName, ref __instance);
                    }

                    Dictionary<string, string> meta = Utils.getSaveMeta(Utils.selectedSave);

                    // Cadre pour la note personnalisée (entre la preview à y=220 et les métadonnées)
                    float metaStartY = 230f;
                    if (!string.IsNullOrEmpty(Utils.selectedSave))
                    {
                        string note = null;
                        bool hasNote = meta != null && meta.TryGetValue("note", out note) && !string.IsNullOrEmpty(note);

                        if (hasNote || Settings.showEmptyNoteBox)
                        {
                            string displayText = hasNote ? note : "ARS_CreateNoteMenuOption".Translate().ToString();
                            float padding = 6f;
                            float maxBoxHeight = 120f; 

                            float innerWidthNoScroll = 335f - (padding * 2f);
                            float textHeight = Text.CalcHeight(displayText, innerWidthNoScroll);
                            float totalContentHeight = textHeight + (padding * 2f);

                            bool needsScroll = totalContentHeight > maxBoxHeight;
                            float boxHeight = needsScroll ? maxBoxHeight : totalContentHeight;

                            Rect noteBoxRect = new Rect(0f, metaStartY, 335f, boxHeight);

                            if (hasNote)
                            {
                                Widgets.DrawBoxSolidWithOutline(
                                    noteBoxRect,
                                    new Color(0.24f, 0.20f, 0.11f, 0.85f),
                                    new Color(0.55f, 0.46f, 0.25f, 0.90f)
                                );
                            }
                            else
                            {
                                Widgets.DrawBoxSolidWithOutline(
                                    noteBoxRect,
                                    new Color(0.14f, 0.14f, 0.14f, 0.65f),
                                    new Color(0.32f, 0.32f, 0.32f, 0.75f)
                                );
                            }

                            Widgets.DrawHighlightIfMouseover(noteBoxRect);

                            GUI.color = hasNote ? new Color(1f, 0.94f, 0.72f) : new Color(0.65f, 0.65f, 0.65f);

                            if (needsScroll)
                            {
                                // recalcull de la hauteur exacte en tenant compte de la largeur de l'ascenseur (~16px)
                                float scrollContentWidth = 335f - (padding * 2f) - 16f;
                                float scrollTextHeight = Text.CalcHeight(displayText, scrollContentWidth);

                                Rect scrollOutRect = noteBoxRect.ContractedBy(padding);
                                Rect scrollViewRect = new Rect(0f, 0f, scrollContentWidth, scrollTextHeight);

                                Widgets.BeginScrollView(scrollOutRect, ref noteScrollPosition, scrollViewRect, true);
                                try
                                {
                                    Rect labelRect = new Rect(0f, 0f, scrollContentWidth, scrollTextHeight);
                                    Widgets.Label(labelRect, displayText);

                                    if (Widgets.ButtonInvisible(labelRect))
                                    {
                                        Find.WindowStack.Add(new Dialog_EditSaveNote(Utils.selectedSave, hasNote ? note : ""));
                                    }
                                }
                                finally
                                {
                                    Widgets.EndScrollView();
                                }
                            }
                            else
                            {
                                Rect labelRect = noteBoxRect.ContractedBy(padding);
                                Widgets.Label(labelRect, displayText);

                                if (Widgets.ButtonInvisible(noteBoxRect))
                                {
                                    Find.WindowStack.Add(new Dialog_EditSaveNote(Utils.selectedSave, hasNote ? note : ""));
                                }
                            }

                            GUI.color = Color.white;

                            string tipKey = hasNote ? "ARS_EditNoteMenuOption" : "ARS_CreateNoteMenuOption";
                            TooltipHandler.TipRegion(noteBoxRect, tipKey.Translate());

                            metaStartY = noteBoxRect.yMax + 6f;
                        }
                    }

                    // Cadre d'information de corbeille (entre la note et les métadonnées, visible uniquement dans la corbeille)
                    if (isInTrash && !string.IsNullOrEmpty(cachedSelectedTrashInfo))
                    {
                        float padding = 6f;
                        float textWidth = 335f - (padding * 2f);
                        float textHeight = Text.CalcHeight(cachedSelectedTrashInfo, textWidth);
                        float boxHeight = textHeight + (padding * 2f);

                        Rect trashBoxRect = new Rect(0f, metaStartY, 335f, boxHeight);

                        // fnd rouge/bordeaux sombre + bordure corail pour signaler l'état poubell
                        Widgets.DrawBoxSolidWithOutline(
                            trashBoxRect,
                            new Color(0.28f, 0.12f, 0.12f, 0.85f),
                            new Color(0.68f, 0.28f, 0.28f, 0.90f)
                        );

                        GUI.color = new Color(1f, 0.78f, 0.75f);
                        Widgets.Label(trashBoxRect.ContractedBy(padding), cachedSelectedTrashInfo);
                        GUI.color = Color.white;

                        metaStartY = trashBoxRect.yMax + 6f;
                    }

                    // Selected map meta data (ajusté automatiquement sous le cadre de note)
                    float metaHeight = (630f - ___bottomAreaHeight) - metaStartY;
                    if (isSaveDialog)
                    {
                        metaHeight -= 50f;
                    }
                    Rect metaSaveRect = new Rect(0f, metaStartY, 335f, metaHeight);
                    Rect metaSaveRectData = new Rect(5f, metaStartY + 5f, 330f, metaHeight - 5f);
                    Widgets.DrawLightHighlight(metaSaveRect);

                    Rect metaOutRect = new Rect(metaSaveRect);
                    metaOutRect.height += 350f;
                    metaOutRect.width -= 25f;
                    if (isSaveDialog)
                    {
                        metaOutRect.height -= 50f;
                    }

                    if (!string.IsNullOrEmpty(Utils.selectedSave))
                    {
                        Widgets.BeginScrollView(metaSaveRectData, ref Utils.metaScrollPosition, metaOutRect, true);
                        try
                        {
                            Listing_Standard list = new Listing_Standard();
                            list.Begin(metaOutRect);

                            GUI.color = Color.cyan;
                            list.Label("ARS_SavePreviewSize".Translate(cachedSelectedSaveSizeStr));
                            GUI.color = Color.white;

                            if (meta != null)
                            {
                                foreach (var k in Utils.metaFields)
                                {
                                    meta.TryGetValue(k, out string val);
                                    list.Label(GetMetaTranslationKey(k).Translate(val ?? ""));
                                }

                                list.Label("ARS_SavePreviewLastIncident".Translate());

                                if (meta.TryGetValue("lastIncident", out string incidentData) && !string.IsNullOrEmpty(incidentData))
                                {
                                    string[] parts = incidentData.Split('\n');
                                    foreach (var cp in parts)
                                    {
                                        int dashIdx = cp.IndexOf('-');
                                        if (dashIdx <= 0)
                                            continue;
                                        string colorPart = cp.Substring(0, dashIdx);
                                        string textPart = cp.Substring(dashIdx + 1);
                                        string[] colors = colorPart.Split(',');
                                        if (colors.Length != 3)
                                            continue;

                                        if (float.TryParse(colors[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float r)
                                            && float.TryParse(colors[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float g)
                                            && float.TryParse(colors[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b))
                                        {
                                            GUI.color = new Color(r, g, b);
                                            list.Label("-" + textPart);
                                            GUI.color = Color.white;
                                        }
                                    }
                                }
                            }
                            else
                            {
                                GUI.color = Color.yellow;
                                list.Label("ARS_SavePreviewMissing".Translate());
                                GUI.color = Color.white;
                            }
                            list.End();
                        }
                        finally
                        {
                            Widgets.EndScrollView();
                        }
                    }

                    // Folder icon & button
                    Widgets.ButtonImage(new Rect(340f, 36f, 32f, 32f), Tex.texFolder, Color.white, Color.white);
                    GUI.color = isInTrash ? new Color(1f, 0.55f, 0.35f) : Color.green;
                    string folderDisplayLabel = isInTrash ? "ARS_TrashFolderName".Translate().ToString() : Settings.curFolder;
                    if (Widgets.ButtonText(folderSelRect, folderDisplayLabel))
                    {
                        Vector2 dropdownScreenPos = UI.GUIToScreenPoint(new Vector2(folderSelRect.x, folderSelRect.yMax));

                        Utils.showFolderList(delegate (string cfolder)
                        {
                            if (Settings.curFolder != cfolder)
                            {
                                Utils.selectedSave = "";
                                Utils.selectedSaves.Clear();
                                InvalidateDialogCaches();
                            }
                            Utils.changeFolder(cfolder, __instance);
                        }, "", true, true, dropdownScreenPos, folderSelRect.width);
                    }

                    GUI.color = Color.white;
                    Texture2D texOrder = Settings.currentSavesOrderMode switch
                    {
                        1 => Tex.texOrderDateDESC,
                        2 => Tex.texOrderDateASC,
                        3 => Tex.texOrderNameDESC,
                        4 => Tex.texOrderNameASC,
                        5 => Tex.texOrderSizeDESC,
                        6 => Tex.texOrderSizeASC,
                        _ => Tex.texOrderDateDESC
                    };

                    if (Widgets.ButtonImageWithBG(folderContentOrder, texOrder, new Vector2(24f, 24f)))
                    {
                        Utils.showSaveOrderModeList();
                    }

                    string toolTipOrderSaves = Settings.currentSavesOrderMode switch
                    {
                        1 => "ARS_SaveOrderByDateDESC".Translate(),
                        2 => "ARS_SaveOrderByDateASC".Translate(),
                        3 => "ARS_SaveOrderByNameDESC".Translate(),
                        4 => "ARS_SaveOrderByNameASC".Translate(),
                        5 => "ARS_SaveOrderBySizeDESC".Translate(),
                        6 => "ARS_SaveOrderBySizeASC".Translate(),
                        _ => ""
                    };
                    TooltipHandler.TipRegion(folderContentOrder, toolTipOrderSaves);

                    GUI.color = Color.white;
                    if (Widgets.ButtonImageWithBG(folderSelRectBtnAdd, Tex.texAdd, new Vector2(24f, 24f)))
                    {
                        Find.WindowStack.Add(new Dialog_Input(delegate (string value)
                        {
                            Settings.folders.Add(value);
                            Settings.curFolder = value;
                            Utils.curModRef.WriteSettings();
                            InvalidateDialogCaches();
                            Utils.changeFolder(Settings.curFolder, __instance);
                        }, delegate (string value)
                        {
                            foreach (string el in Settings.folders)
                            {
                                if (el == value)
                                {
                                    Messages.Message("ARS_FolderAlreadyExist".Translate(), MessageTypeDefOf.RejectInput, false);
                                    return false;
                                }
                            }
                            return true;
                        }));
                    }
                    TooltipHandler.TipRegion(folderSelRectBtnAdd, "ARS_ToolTipAddFolder".Translate());

                    bool canEditFolder = (Settings.curFolder != "Default" && !isInTrash);
                    Texture2D texEdit = canEditFolder ? Tex.texEdit : Tex.texEditDisabled;
                    if (Widgets.ButtonImageWithBG(folderSelRectBtnEdit, texEdit, new Vector2(24f, 24f)) && canEditFolder)
                    {
                        if (Settings.curFolder != "Default")
                        {
                            Find.WindowStack.Add(new Dialog_Input(delegate (string value)
                            {
                                Utils.renameCurFolder(value);
                                Utils.selectedSave = "";
                                Utils.selectedSaves.Clear();
                                InvalidateDialogCaches();
                                Utils.changeFolder(Settings.curFolder, __instance);
                            }, delegate (string value)
                            {
                                foreach (string el in Settings.folders)
                                {
                                    if (el == value)
                                    {
                                        Messages.Message("ARS_FolderAlreadyExist".Translate(), MessageTypeDefOf.RejectInput, false);
                                        return false;
                                    }
                                }
                                return true;
                            }, Settings.curFolder));
                        }
                    }
                    TooltipHandler.TipRegion(folderSelRectBtnEdit, "ARS_ToolTipEditFolderName".Translate());

                    bool massMoveAllowed = Utils.selectedSaves.Count > 0;
                    Texture2D texMove = massMoveAllowed ? Tex.texMove : Tex.texMoveDisabled;
                    if (isInTrash && texMove == Tex.texMove)
                    {
                        texMove = Tex.texMoveOutTrash;
                    }
                    if (Widgets.ButtonImageWithBG(folderSelRectBtnMassMove, texMove, new Vector2(24f, 24f)) && massMoveAllowed)
                    {
                        if (isInTrash)
                        {
                            int count = Utils.selectedSaves.Count;
                            Find.WindowStack.Add(new Dialog_Msg(
                                "ARS_ConfirmMassRestoreTitle".Translate(),
                                "ARS_ConfirmMassRestoreDesc".Translate(count),
                                delegate
                                {
                                    Utils.selectedSavesToRestore.AddRange(Utils.selectedSaves);
                                    Utils.selectedSaves.Clear();
                                    Messages.Message("ARS_MassRestoreSuccess".Translate(count), MessageTypeDefOf.TaskCompletion, false);
                                },
                                false,
                                Color.green
                            ));
                        }
                        else
                        {
                            Utils.showFolderList(delegate (string cfolder)
                            {
                                Utils.selectedSavesToMove.AddRange(Utils.selectedSaves);
                                Utils.selectedSavesToMoveFolder = cfolder;
                                Utils.selectedSaves.Clear();
                            }, Settings.curFolder);
                        }
                    }
                    TooltipHandler.TipRegion(folderSelRectBtnMassMove, isInTrash ? "ARS_MassRestoreSelectedSaves".Translate() : "ARS_MassMoveSelectedSaves".Translate());

                    bool canClickDeleteBtn = (Utils.selectedSaves.Count != 0) || !isInTrash || (___files.Count > 0);
                    Texture2D delTex = (Utils.selectedSaves.Count != 0) ? Tex.texDeleteSelected : Tex.texDeleteFolder;
                    if (showTrashBtn && !isInTrash)
                    {
                        delTex = (Utils.selectedSaves.Count != 0) ? Tex.texMoveToTrashSelected : Tex.texFolderToTrash;
                    }
                    if (Widgets.ButtonImageWithBG(folderSelRectBtnDel, delTex, new Vector2(24f, 24f)) && canClickDeleteBtn)
                    {
                        if (Utils.selectedSaves.Count != 0)
                        {
                            bool sendToTrash = (Settings.enableTrash && !isInTrash);

                            if (sendToTrash && !Settings.confirmTrashMove)
                            {
                                Utils.selectedSavesToDelete.AddRange(Utils.selectedSaves);
                                Utils.selectedSaves.Clear();
                            }
                            else
                            {
                                string titleKey = sendToTrash ? "ARS_ConfirmTrashSelectedTitle" : "ARS_ConfirmRemoveSelectedFilesTitle";
                                string descKey = sendToTrash ? "ARS_ConfirmTrashSelectedDesc" : "ARS_ConfirmRemoveSelectedFilesDesc";

                                Find.WindowStack.Add(new Dialog_Msg(titleKey.Translate(), descKey.Translate(Utils.selectedSaves.Count), delegate
                                {
                                    Utils.selectedSavesToDelete.AddRange(Utils.selectedSaves);
                                    Utils.selectedSaves.Clear();
                                }, false, Color.red));
                            }
                        }
                        else
                        {
                            bool sendFolderToTrash = (Settings.enableTrash && !isInTrash);

                            string confirmTitleKey = isInTrash
                                ? "ARS_ConfirmEmptyTrashTitle"
                                : (sendFolderToTrash ? "ARS_ConfirmTrashFolderTitle" : "ARS_ConfirmRemoveFolderTitle");

                            string confirmDescKey = isInTrash
                                ? "ARS_ConfirmEmptyTrashDesc"
                                : (sendFolderToTrash ? "ARS_ConfirmTrashFolderDesc" : "ARS_ConfirmRemoveFolderDesc");

                            Find.WindowStack.Add(new Dialog_Msg(confirmTitleKey.Translate(), confirmDescKey.Translate(Settings.curFolder), delegate
                            {
                                string curPrefix = (Settings.curFolder != "Default") ? Settings.curFolder + Utils.VFOLDERSEP : "";
                                bool isDefaultFolder = (curPrefix == "");
                                string savesDir = Utils.getBasePathSaves();

                                if (sendFolderToTrash)
                                {
                                    // Récupération des noms préfixés de toutes les sauvegardes du dossier courant
                                    List<string> folderSaves = new List<string>();
                                    foreach (string rwsFile in Directory.EnumerateFiles(savesDir, "*.rws"))
                                    {
                                        string fn = Path.GetFileName(rwsFile);
                                        bool matchesFolder = isDefaultFolder
                                            ? !fn.Contains(Utils.VFOLDERSEP)
                                            : fn.StartsWith(curPrefix, StringComparison.Ordinal);

                                        if (matchesFolder)
                                            folderSaves.Add(Path.GetFileNameWithoutExtension(fn));
                                    }

                                    // Envoi propre de chaque sauvegarde (avec sa preview et ses métadonnées) dans la corbeille
                                    foreach (string prefixedSave in folderSaves)
                                    {
                                        Utils.moveToTrash(prefixedSave);
                                    }
                                }
                                else
                                {
                                    // Suppression définitive (corbeille désactivée OU vidage de la corbeille)
                                    foreach (string rwsFile in Directory.EnumerateFiles(savesDir, "*.rws"))
                                    {
                                        string fn = Path.GetFileName(rwsFile);
                                        bool matchesFolder = isDefaultFolder
                                            ? !fn.Contains(Utils.VFOLDERSEP)
                                            : fn.StartsWith(curPrefix, StringComparison.Ordinal);

                                        if (matchesFolder)
                                        {
                                            try { File.Delete(rwsFile); } catch { }
                                        }
                                    }

                                    string previewDir = Utils.getBasePathRSPreviews();
                                    foreach (string prevFile in Directory.EnumerateFiles(previewDir))
                                    {
                                        string ext = Path.GetExtension(prevFile);
                                        if (!ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".dat", StringComparison.OrdinalIgnoreCase))
                                            continue;

                                        string fn = Path.GetFileName(prevFile);
                                        bool matchesFolder = isDefaultFolder
                                            ? !fn.Contains(Utils.VFOLDERSEP)
                                            : fn.StartsWith(curPrefix, StringComparison.Ordinal);

                                        if (matchesFolder)
                                        {
                                            Utils.removeCachedPreview(prevFile);
                                            try { File.Delete(prevFile); } catch { }
                                        }
                                    }

                                    string metaDir = Utils.getBasePathRSMeta();
                                    foreach (string metaFile in Directory.EnumerateFiles(metaDir, "*.dat"))
                                    {
                                        string fn = Path.GetFileName(metaFile);
                                        bool matchesFolder = isDefaultFolder
                                            ? !fn.Contains(Utils.VFOLDERSEP)
                                            : fn.StartsWith(curPrefix, StringComparison.Ordinal);

                                        if (matchesFolder)
                                        {
                                            Utils.cachedMeta.Remove(Path.GetFileNameWithoutExtension(fn));
                                            try { File.Delete(metaFile); } catch { }
                                        }
                                    }
                                }

                                // Suppression du dossier virtuel vide (sauf "Default" et "__Trash__")
                                if (!isDefaultFolder && !isInTrash)
                                    Settings.folders.Remove(Settings.curFolder);

                                Utils.selectedSave = "";
                                Utils.selectedSaves.Clear();
                                InvalidateDialogCaches();

                                Utils.changeFolder(isInTrash ? Utils.TRASH_FOLDER : "Default", __instance);
                            }, false, Color.red));
                        }
                    }

                    bool trashModeActive = (Settings.enableTrash && !isInTrash);
                    string delTooltipKey;
                    if (Utils.selectedSaves.Count != 0)
                        delTooltipKey = trashModeActive ? "ARS_ToolTipTrashSelSaves" : "ARS_ToolTipDelSelSaves";
                    else if (isInTrash)
                        delTooltipKey = "ARS_ToolTipEmptyTrash";
                    else
                        delTooltipKey = trashModeActive ? "ARS_ToolTipTrashFolder" : "ARS_ToolTipDelFolder";

                    TooltipHandler.TipRegion(folderSelRectBtnDel, delTooltipKey.Translate());

                    GUI.color = Color.white;

                    Texture2D controlCheckSaves = (Utils.selectedSaves.Count != 0) ? Tex.texUnCheckAll : Tex.texCheckAll;
                    string controlCheckSavesTooltip = (Utils.selectedSaves.Count != 0) ? "ARS_ToolTipUnSelAllSaves" : "ARS_ToolTipSelAllSaves";

                    if (showTrashBtn)
                    {
                        if (Time.realtimeSinceStartup - lastTrashCountCheckTime > 1.0f)
                        {
                            cachedTrashCount = isInTrash ? ___files.Count : Utils.getNbSavesInVF(Utils.TRASH_FOLDER);
                            lastTrashCountCheckTime = Time.realtimeSinceStartup;
                        }

                        GUI.color = isInTrash ? new Color(1f, 0.45f, 0.45f) : Color.white;
                        if (Widgets.ButtonImageWithBG(folderSelTrashBtn, Tex.texTrash, new Vector2(24f, 24f)))
                        {
                            string targetFolder = isInTrash ? "Default" : Utils.TRASH_FOLDER;
                            Utils.selectedSave = "";
                            Utils.selectedSaves.Clear();
                            InvalidateDialogCaches();
                            Utils.changeFolder(targetFolder, __instance);
                        }
                        GUI.color = Color.white;

                        bool hasTrashItems = cachedTrashCount > 0;
                        string badgeText = cachedTrashCount > 99 ? "99+" : cachedTrashCount.ToString();
                        float badgeW = badgeText.Length > 2 ? 22f : 16f;
                        Rect badgeRect = new Rect(folderSelTrashBtn.xMax - badgeW, folderSelTrashBtn.yMax - 14f, badgeW, 14f);

                        Color badgeBg = hasTrashItems
                            ? new Color(0.65f, 0.18f, 0.18f, 0.95f)  
                            : new Color(0.22f, 0.22f, 0.22f, 0.90f); 

                        Color badgeBorder = hasTrashItems
                            ? new Color(0.95f, 0.55f, 0.55f, 1f)     
                            : new Color(0.45f, 0.45f, 0.45f, 0.85f); 

                        Widgets.DrawBoxSolidWithOutline(badgeRect, badgeBg, badgeBorder);

                        Text.Font = GameFont.Tiny;
                        Text.Anchor = TextAnchor.MiddleCenter;
                        GUI.color = hasTrashItems ? Color.white : new Color(0.75f, 0.75f, 0.75f);
                        Widgets.Label(badgeRect, badgeText);
                        GUI.color = Color.white;
                        Text.Anchor = TextAnchor.UpperLeft;
                        Text.Font = GameFont.Small;

                        string trashTooltip = isInTrash
                            ? "ARS_ToolTipExitTrash".Translate().ToString()
                            : $"{"ARS_ToolTipOpenTrash".Translate()} ({cachedTrashCount})";
                        TooltipHandler.TipRegion(folderSelTrashBtn, trashTooltip);
                    }

                    if (Widgets.ButtonImageWithBG(folderSelAllSaves, controlCheckSaves, new Vector2(24f, 24f)))
                    {
                        if (Utils.selectedSaves.Count != 0)
                        {
                            foreach (SaveFileInfo current in ___files)
                            {
                                string fn = Path.GetFileNameWithoutExtension(current.FileInfo.Name);
                                string prefixedFileName = Utils.addPrefix(fn, false);
                                if (hasFilter && !MatchesFilter(Utils.getFilenameWithoutVF(fn), prefixedFileName, filterLower))
                                    continue;
                                Utils.selectedSaves.Remove(prefixedFileName);
                            }
                            SoundDefOf.Checkbox_TurnedOff.PlayOneShotOnCamera();
                        }
                        else
                        {
                            foreach (SaveFileInfo current in ___files)
                            {
                                string fn = Path.GetFileNameWithoutExtension(current.FileInfo.Name);
                                string prefixedFileName = Utils.addPrefix(fn, false);
                                if (hasFilter && !MatchesFilter(Utils.getFilenameWithoutVF(fn), prefixedFileName, filterLower))
                                    continue;
                                if (!Utils.selectedSaves.Contains(prefixedFileName))
                                    Utils.selectedSaves.Add(prefixedFileName);
                            }
                            SoundDefOf.Checkbox_TurnedOn.PlayOneShotOnCamera();
                        }
                    }
                    TooltipHandler.TipRegion(folderSelAllSaves, controlCheckSavesTooltip.Translate());

                    if (isSaveDialog)
                    {
                        outRect.height -= 45f;
                        viewRect.height -= 45f;
                    }

                    Widgets.BeginScrollView(outRect, ref ___scrollPosition, viewRect, true);
                    try
                    {
                        float num = 0f;
                        int num2 = 0;
                        float visibleMinY = ___scrollPosition.y - vector.y;
                        float visibleMaxY = ___scrollPosition.y + outRect.height + vector.y;

                        for (int i = 0; i < ___files.Count; i++)
                        {
                            SaveFileInfo current = ___files[i];
                            string rawName = Path.GetFileNameWithoutExtension(current.FileInfo.Name);
                            string prefixedFileName = Utils.addPrefix(rawName, false);
                            string fileNameWithoutExtension = rawName;
                            int vfIdx = fileNameWithoutExtension.IndexOf(Utils.VFOLDERSEP, StringComparison.Ordinal);
                            if (vfIdx >= 0)
                                fileNameWithoutExtension = fileNameWithoutExtension.Substring(vfIdx + 3);

                            if (hasFilter && !MatchesFilter(fileNameWithoutExtension, prefixedFileName, filterLower))
                                continue;

                            string trashOriginFolder = null;
                            if (isInTrash)
                            {
                                int sepIdx = fileNameWithoutExtension.IndexOf("__", StringComparison.Ordinal);
                                if (sepIdx > 0)
                                {
                                    trashOriginFolder = fileNameWithoutExtension.Substring(0, sepIdx);
                                    fileNameWithoutExtension = fileNameWithoutExtension.Substring(sepIdx + 2);
                                }
                            }

                            if (num2 == 0 && Utils.selectedSave == "")
                                Utils.selectedSave = prefixedFileName;

                            bool needToBeDeleted = Utils.selectedSavesToDelete.Contains(prefixedFileName);
                            bool concernedByMassMove = Utils.selectedSavesToMove.Contains(prefixedFileName);

                            bool concernedByMassRestore = Utils.selectedSavesToRestore.Contains(prefixedFileName);
                            if (concernedByMassRestore)
                            {
                                Utils.restoreFromTrash(prefixedFileName);
                                Utils.selectedSavesToRestore.Remove(prefixedFileName);
                                if (Utils.selectedSave == prefixedFileName)
                                    Utils.selectedSave = "";
                                needReload = true;
                                continue;
                            }

                            // Virtualisation : on ne dessine pas les lignes hors de la zone visible (sauf si opération de masse en attente)
                            if (!needToBeDeleted && !concernedByMassMove && (num < visibleMinY || num > visibleMaxY))
                            {
                                num += vector.y;
                                num2++;
                                continue;
                            }

                            Rect rect = new Rect(0f, num, vector.x, vector.y);
                            if (num2 % 2 == 0)
                                Widgets.DrawAltRect(rect);

                            Widgets.DrawHighlightIfMouseover(rect);

                            if (prefixedFileName == Utils.selectedSave || Utils.selectedSaves.Contains(prefixedFileName))
                                Widgets.DrawHighlightSelected(rect);

                            GUI.BeginGroup(rect);
                            try
                            {
                                Texture2D texSel = Utils.selectedSaves.Contains(prefixedFileName) ? Tex.texSel : Tex.texUnSel;
                                Rect rectSelection = new Rect(rect.width - 36f, (rect.height - 36f) / 2f, 36f, 36f);
                                if (Widgets.ButtonImage(rectSelection, texSel, Color.white, GenUI.SubtleMouseoverColor))
                                {
                                    if (Utils.selectedSaves.Contains(prefixedFileName))
                                    {
                                        Utils.selectedSaves.Remove(prefixedFileName);
                                        SoundDefOf.Checkbox_TurnedOff.PlayOneShotOnCamera();
                                    }
                                    else
                                    {
                                        Utils.selectedSaves.Add(prefixedFileName);
                                        SoundDefOf.Checkbox_TurnedOn.PlayOneShotOnCamera();
                                    }
                                }
                                TooltipHandler.TipRegion(rectSelection, "ARS_SelectUnSelectSave".Translate());

                                Rect rect2 = new Rect(rect.width - 72f, (rect.height - 28f) / 2f, 28f, 28f);
                                Texture2D rowDelTex = (Settings.enableTrash && !isInTrash) ? Tex.texTrash : Tex.texDeleteX2;
                                if (needToBeDeleted || (!Settings.enableLiteMode && Widgets.ButtonImage(rect2, rowDelTex, Color.white, GenUI.SubtleMouseoverColor)))
                                {
                                    FileInfo localFile = current.FileInfo;
                                    bool sendToTrash = (Settings.enableTrash && !isInTrash);

                                    Action confirm = delegate
                                    {
                                        try
                                        {
                                            Utils.selectedSaves.Remove(prefixedFileName);
                                            if (sendToTrash)
                                            {
                                                Utils.moveToTrash(prefixedFileName);
                                            }
                                            else
                                            {
                                                localFile.Delete();
                                                Utils.deleteSaveMetas(prefixedFileName);
                                            }

                                            if (Utils.selectedSave == prefixedFileName)
                                            {
                                                Utils.selectedSave = "";
                                            }
                                            InvalidateDialogCaches();

                                            if (needToBeDeleted)
                                            {
                                                Utils.selectedSavesToDelete.Remove(prefixedFileName);
                                                needReload = true;
                                            }
                                            else
                                            {
                                                Traverse.Create(__instance).Method("ReloadFiles").GetValue();
                                            }
                                        }
                                        catch (Exception e)
                                        {
                                            Utils.logMsg("DeleteSave : " + e.Message);
                                        }
                                    };

                                    bool skipConfirm = needToBeDeleted || (sendToTrash && !Settings.confirmTrashMove);

                                    if (skipConfirm)
                                    {
                                        confirm();
                                        if (needToBeDeleted)
                                            continue;
                                    }
                                    else
                                    {
                                        string confirmKey = sendToTrash ? "ARS_ConfirmTrashSave" : "ConfirmDelete";
                                        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(confirmKey.Translate(fileNameWithoutExtension), confirm, true, null, WindowLayer.SubSuper));
                                    }
                                }
                                if (!Settings.enableLiteMode)
                                {
                                    string rowDelTipKey = (Settings.enableTrash && !isInTrash) ? "ARS_ToolTipTrashSingleSave" : "DeleteThisSavegame";
                                    TooltipHandler.TipRegion(rect2, rowDelTipKey.Translate());
                                }

                                Rect rect20 = new Rect(rect.width - 108f, (rect.height - 36f) / 2f, 36f, 36f);
                                if (!isInTrash && (concernedByMassMove || (!Settings.enableLiteMode && Widgets.ButtonImage(rect20, Tex.texMove, Color.white, GenUI.SubtleMouseoverColor))))
                                {
                                    Action<string> confirm = delegate (string cfolder)
                                    {
                                        try
                                        {
                                            Utils.selectedSaves.Remove(prefixedFileName);

                                            string newFile;
                                            if (!current.FileInfo.FullName.Contains(Utils.VFOLDERSEP))
                                            {
                                                string dir = Path.GetDirectoryName(current.FileInfo.FullName);
                                                newFile = dir + Path.DirectorySeparatorChar + cfolder + Utils.VFOLDERSEP + current.FileInfo.Name;
                                            }
                                            else
                                            {
                                                string tmpPath = current.FileInfo.FullName;
                                                Utils.getVFPosFromPath(tmpPath, out int pos1, out int pos2);

                                                bool isDefault = cfolder.ToLower() == "default";
                                                if (isDefault)
                                                    pos2 += 3;

                                                string toSubstitute = tmpPath.Substring(pos1, pos2 - pos1);
                                                newFile = isDefault
                                                    ? Utils.ReplaceFirst(tmpPath, toSubstitute, "")
                                                    : Utils.ReplaceFirst(tmpPath, toSubstitute, cfolder);
                                            }

                                            if (File.Exists(newFile))
                                            {
                                                for (int j = 1; j != 100; j++)
                                                {
                                                    string tmp = Utils.replaceLastOccurrence(newFile, ".rws", " #" + j + ".rws");
                                                    if (!File.Exists(tmp))
                                                    {
                                                        Messages.Message("ARS_WarningFileMoveAlreadyExist".Translate(Path.GetFileName(newFile), Path.GetFileName(tmp)), MessageTypeDefOf.NeutralEvent, false);
                                                        newFile = tmp;
                                                        break;
                                                    }
                                                }
                                            }

                                            File.Move(current.FileInfo.FullName, newFile);

                                            string pathPreviewBase = Utils.getBasePathRSPreviews();
                                            string pathPreview = Path.Combine(pathPreviewBase, prefixedFileName + ".dat");
                                            if (!File.Exists(pathPreview))
                                                pathPreview = Path.Combine(pathPreviewBase, prefixedFileName + ".jpg");
                                            if (File.Exists(pathPreview))
                                            {
                                                string lastPart = Path.GetFileName(newFile);
                                                string newPathPreview = Utils.replaceLastOccurrence(Path.Combine(pathPreviewBase, lastPart), ".rws", ".dat");

                                                try { File.Move(pathPreview, newPathPreview); }
                                                catch (Exception) { try { File.Copy(pathPreview, newPathPreview); } catch (Exception) { } }
                                                Utils.updateCachedPreviewPath(pathPreview, newPathPreview);
                                            }

                                            string pathMetaBase = Utils.getBasePathRSMeta();
                                            string pathMeta = Path.Combine(pathMetaBase, prefixedFileName + ".dat");
                                            if (File.Exists(pathMeta))
                                            {
                                                string lastPart = Path.GetFileName(newFile);
                                                string newPathMeta = Utils.replaceLastOccurrence(Path.Combine(pathMetaBase, lastPart), ".rws", ".dat");
                                                try { File.Move(pathMeta, newPathMeta); }
                                                catch (Exception) { try { File.Copy(pathMeta, newPathMeta); } catch (Exception) { } }
                                                Utils.updateCachedMetaPath(pathMeta, newPathMeta);
                                            }

                                            if (Utils.selectedSave == prefixedFileName)
                                                Utils.selectedSave = "";
                                            InvalidateDialogCaches();

                                            if (concernedByMassMove)
                                            {
                                                needReload = true;
                                                Utils.selectedSavesToMove.Remove(prefixedFileName);
                                                if (Utils.selectedSavesToMove.Count == 0)
                                                    Utils.selectedSavesToMoveFolder = "";
                                            }
                                            else
                                                Utils.changeFolder(Settings.curFolder, __instance);
                                        }
                                        catch (Exception e)
                                        {
                                            Utils.logMsg("MoveSave : " + e.Message);
                                        }
                                    };
                                    if (concernedByMassMove)
                                    {
                                        confirm(Utils.selectedSavesToMoveFolder);
                                        continue;
                                    }
                                    else
                                        Utils.showFolderList(confirm, Settings.curFolder);
                                }
                                if (!isInTrash && !Settings.enableLiteMode)
                                    TooltipHandler.TipRegion(rect20, "ARS_ToolTipMoveSave".Translate());

                                Rect rect21 = Settings.enableLiteMode
                                    ? rect2
                                    : new Rect(rect.width - 144f, (rect.height - 36f) / 2f, 36f, 36f);

                                if (Widgets.ButtonImage(rect21, Tex.texMore, Color.white, GenUI.SubtleMouseoverColor))
                                {
                                    List<FloatMenuOption> listFO = new List<FloatMenuOption>();

                                    if (Settings.enableLiteMode)
                                    {
                                        if (isInTrash)
                                        {
                                            listFO.Add(new FloatMenuOption(
                                                $"<color=#8CE68C>{"ARS_RestoreSaveBtn".Translate()}</color>",
                                                delegate
                                                {
                                                    Utils.restoreFromTrash(prefixedFileName);
                                                    Messages.Message("ARS_SingleRestoreSuccess".Translate(fileNameWithoutExtension), MessageTypeDefOf.TaskCompletion, false);
                                                    if (Utils.selectedSave == prefixedFileName)
                                                        Utils.selectedSave = "";
                                                    InvalidateDialogCaches();
                                                    Traverse.Create(__instance).Method("ReloadFiles").GetValue();
                                                },
                                                Tex.texMore,
                                                new Color(0.55f, 0.90f, 0.55f)
                                            ));
                                        }
                                        else
                                            {
                                                listFO.Add(new FloatMenuOption(
                                                    ___interactButLabel,
                                                    delegate
                                                    {
                                                        Utils.saveToLoad = prefixedFileName;
                                                        Traverse.Create(__instance).Method("DoFileInteraction", rawName).GetValue();
                                                    },
                                                    Tex.texMore,
                                                    Color.white
                                                ));
                                            }

                                            if (!isInTrash)
                                            {
                                                listFO.Add(new FloatMenuOption(
                                                    "ARS_ToolTipMoveSave".Translate(),
                                                    delegate
                                                    {
                                                        Utils.showFolderList(delegate (string cfolder)
                                                        {
                                                            Utils.selectedSavesToMove.Add(prefixedFileName);
                                                            Utils.selectedSavesToMoveFolder = cfolder;
                                                        }, Settings.curFolder);
                                                    },
                                                    Tex.texMore,
                                                    Color.white
                                                ));
                                            }

                                            // Option Supprimer / Mettre à la corbeille avec teinte rouge douce (#E06666)
                                            bool sendToTrashLite = (Settings.enableTrash && !isInTrash);
                                            string delLiteLabel = sendToTrashLite ? "ARS_ToolTipTrashSingleSave".Translate() : "DeleteThisSavegame".Translate();

                                            listFO.Add(new FloatMenuOption(
                                                $"<color=#E06666>{delLiteLabel}</color>",
                                                delegate
                                                {
                                                    FileInfo localFile = current.FileInfo;

                                                    if (sendToTrashLite && !Settings.confirmTrashMove)
                                                    {
                                                        Utils.selectedSavesToDelete.Add(prefixedFileName);
                                                    }
                                                    else
                                                    {
                                                        string confirmKey = sendToTrashLite ? "ARS_ConfirmTrashSave" : "ConfirmDelete";
                                                        string targetName = sendToTrashLite ? fileNameWithoutExtension : localFile.Name;
                                                        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(confirmKey.Translate(targetName), delegate
                                                        {
                                                            Utils.selectedSavesToDelete.Add(prefixedFileName);
                                                        }, true, null, WindowLayer.SubSuper));
                                                    }
                                                },
                                                Tex.texMore,
                                                new Color(0.88f, 0.40f, 0.40f)
                                            ));
                                        }

                                        if (!isInTrash)
                                        {
                                            listFO.Add(new FloatMenuOption(
                                                "ARS_OP_RENAME".Translate(),
                                                delegate
                                                {
                                                    Find.WindowStack.Add(new Dialog_Input(delegate (string value)
                                                    {
                                                        string savesDir = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
                                                        string prefix = (Settings.curFolder != "Default") ? Settings.curFolder + Utils.VFOLDERSEP : "";
                                                        string path = Path.Combine(savesDir, prefix + value + ".rws");

                                                        File.Move(current.FileInfo.FullName, path);

                                                        string pathPreviewBase = Utils.getBasePathRSPreviews();
                                                        string pathPreview = Path.Combine(pathPreviewBase, prefixedFileName + ".dat");
                                                        if (!File.Exists(pathPreview))
                                                            pathPreview = Path.Combine(pathPreviewBase, prefixedFileName + ".jpg");

                                                        if (File.Exists(pathPreview))
                                                        {
                                                            string newPathPreview = Path.Combine(pathPreviewBase, prefix + value + ".dat");
                                                            File.Move(pathPreview, newPathPreview);
                                                            Utils.updateCachedPreviewPath(pathPreview, newPathPreview);
                                                        }

                                                        string pathMetaBase = Utils.getBasePathRSMeta();
                                                        string pathMeta = Path.Combine(pathMetaBase, prefixedFileName + ".dat");
                                                        if (File.Exists(pathMeta))
                                                        {
                                                            string newPathMeta = Path.Combine(pathMetaBase, prefix + value + ".dat");
                                                            File.Move(pathMeta, newPathMeta);
                                                            Utils.updateCachedMetaPath(pathMeta, newPathMeta);
                                                        }

                                                        Utils.selectedSaves.Remove(prefixedFileName);
                                                        if (Utils.selectedSave == prefixedFileName)
                                                            Utils.selectedSave = "";
                                                        InvalidateDialogCaches();

                                                        Utils.changeFolder(Settings.curFolder, __instance);
                                                    }, delegate (string value)
                                                    {
                                                        string savesDir = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
                                                        string prefix = (Settings.curFolder != "Default") ? Settings.curFolder + Utils.VFOLDERSEP : "";
                                                        string path = Path.Combine(savesDir, prefix + value + ".rws");
                                                        if (File.Exists(path))
                                                        {
                                                            Messages.Message("ARS_SaveAlreadyExist".Translate(), MessageTypeDefOf.RejectInput, false);
                                                            return false;
                                                        }
                                                        return true;
                                                    }, Utils.getFilenameWithoutVF(rawName)));
                                                },
                                                Tex.texMore,
                                                Color.white
                                            ));

                                            listFO.Add(new FloatMenuOption(
                                                "ARS_OP_DUPLICATE".Translate(),
                                                delegate
                                                {
                                                    Find.WindowStack.Add(new Dialog_Input(delegate (string value)
                                                    {
                                                        string savesDir = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
                                                        string prefix = (Settings.curFolder != "Default") ? Settings.curFolder + Utils.VFOLDERSEP : "";
                                                        string path = Path.Combine(savesDir, prefix + value + ".rws");

                                                        File.Copy(current.FileInfo.FullName, path);

                                                        string pathPreviewBase = Utils.getBasePathRSPreviews();
                                                        string pathPreview = Path.Combine(pathPreviewBase, prefixedFileName + ".dat");
                                                        if (!File.Exists(pathPreview))
                                                            pathPreview = Path.Combine(pathPreviewBase, prefixedFileName + ".jpg");

                                                        if (File.Exists(pathPreview))
                                                        {
                                                            string newPathPreview = Path.Combine(pathPreviewBase, prefix + value + ".dat");
                                                            File.Copy(pathPreview, newPathPreview);
                                                        }

                                                        string pathMetaBase = Utils.getBasePathRSMeta();
                                                        string pathMeta = Path.Combine(pathMetaBase, prefixedFileName + ".dat");
                                                        if (File.Exists(pathMeta))
                                                        {
                                                            string newPathMeta = Path.Combine(pathMetaBase, prefix + value + ".dat");
                                                            File.Copy(pathMeta, newPathMeta);
                                                        }

                                                        InvalidateDialogCaches();
                                                        Utils.changeFolder(Settings.curFolder, __instance);
                                                    }, delegate (string value)
                                                    {
                                                        string savesDir = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
                                                        string prefix = (Settings.curFolder != "Default") ? Settings.curFolder + Utils.VFOLDERSEP : "";
                                                        string path = Path.Combine(savesDir, prefix + value + ".rws");
                                                        if (File.Exists(path))
                                                        {
                                                            Messages.Message("ARS_SaveAlreadyExist".Translate(), MessageTypeDefOf.RejectInput, false);
                                                            return false;
                                                        }
                                                        return true;
                                                    }, Utils.getFilenameWithoutVF(rawName)));
                                                },
                                                Tex.texMore,
                                                Color.white
                                            ));
                                        }

                                        // Récupération de la note existante
                                        string currentNote = "";
                                        string noteLib = "ARS_EditNoteMenuOption";
                                        var existingMeta = Utils.getSaveMeta(prefixedFileName);
                                        if (existingMeta != null && existingMeta.TryGetValue("note", out string savedNote) && !string.IsNullOrEmpty(savedNote))
                                        {
                                            currentNote = savedNote;
                                        }
                                        else
                                            noteLib = "ARS_CreateNoteMenuOption";

                                        listFO.Add(new FloatMenuOption(
                                            noteLib.Translate(),
                                            () =>
                                            {
                                                Find.WindowStack.Add(new Dialog_EditSaveNote(prefixedFileName, currentNote));
                                            },
                                            Tex.texMore,
                                            Color.white
                                        ));

                                        Find.WindowStack.Add(new FloatMenu(listFO));
                                    }


                                    Text.Font = GameFont.Small;
                                Rect rect3 = new Rect(rect21.x - 100f, (rect.height - 36f) / 2f, 100f, 36f);
                                if (!Settings.enableLiteMode)
                                {
                                    string actionLabel = isInTrash ? "ARS_RestoreSaveBtn".Translate().ToString() : ___interactButLabel;
                                    if (Widgets.ButtonText(rect3, actionLabel, true, false, true))
                                    {
                                        if (isInTrash)
                                        {
                                            Utils.restoreFromTrash(prefixedFileName);
                                            Messages.Message("ARS_SingleRestoreSuccess".Translate(fileNameWithoutExtension), MessageTypeDefOf.TaskCompletion, false);
                                            if (Utils.selectedSave == prefixedFileName)
                                                Utils.selectedSave = "";
                                            InvalidateDialogCaches();
                                            Traverse.Create(__instance).Method("ReloadFiles").GetValue();
                                        }
                                        else
                                        {
                                            Utils.saveToLoad = prefixedFileName;
                                            Traverse.Create(__instance).Method("DoFileInteraction", rawName).GetValue();
                                        }
                                    }
                                }

                                Rect rect4 = Settings.enableLiteMode
                                    ? new Rect(rect2.x - 94f, 0f, 94f, rect.height)
                                    : new Rect(rect3.x - 94f, 0f, 94f, rect.height);

                                Dialog_FileList.DrawDateAndVersion(current, rect4);
                                GUI.color = Color.white;
                                Text.Anchor = TextAnchor.UpperLeft;

                                string rowNote = null;
                                var rowMeta = Utils.getSaveMeta(prefixedFileName);
                                if (rowMeta != null && rowMeta.TryGetValue("note", out string n) && !string.IsNullOrEmpty(n))
                                {
                                    rowNote = n;
                                }

                                float noteBadgeOffset = 0f;
                                if (rowNote != null)
                                {
                                    noteBadgeOffset = 26f;
                                    Rect noteIconRect = new Rect(rect4.x - 26f, (rect.height - 20f) / 2f, 20f, 20f);

                                    Widgets.DrawBoxSolidWithOutline(
                                        noteIconRect,
                                        new Color(0.35f, 0.28f, 0.12f, 0.90f),
                                        new Color(0.85f, 0.72f, 0.35f, 1f)
                                    );

                                    Text.Anchor = TextAnchor.MiddleCenter;
                                    Text.Font = GameFont.Tiny;
                                    GUI.color = new Color(1f, 0.94f, 0.72f);
                                    Widgets.Label(noteIconRect, "N");
                                    GUI.color = Color.white;

                                    // Affiche directement le contenu de la note au survol de la souris !
                                    TooltipHandler.TipRegion(noteIconRect, rowNote);

                                    if (Widgets.ButtonInvisible(noteIconRect))
                                    {
                                        Find.WindowStack.Add(new Dialog_EditSaveNote(prefixedFileName, rowNote));
                                    }
                                }

                                GUI.color = (FileNameColorDelegate != null) ? FileNameColorDelegate(__instance, current) : Color.white;

                                Rect rect5;
                                string tfFN;
                                if (Settings.enableLiteMode)
                                {
                                    float maxW = rect4.x - 308f - noteBadgeOffset;
                                    rect5 = new Rect(308f, 0f, maxW, rect.height);
                                    tfFN = fileNameWithoutExtension.Truncate(maxW - 80f, null);
                                }
                                else
                                {
                                    float maxW = rect4.x - 320f - noteBadgeOffset;
                                    tfFN = fileNameWithoutExtension.Truncate(240f - noteBadgeOffset, null);
                                    rect5 = new Rect(308f, 0f, maxW, rect.height);
                                }

                                Text.Anchor = TextAnchor.MiddleLeft;
                                Text.Font = GameFont.Small;

                                if (Widgets.ButtonText(rect5, tfFN, false, false))
                                {
                                    Utils.selectedSave = prefixedFileName;
                                    ___typingName = fileNameWithoutExtension;
                                }
                                if (tfFN.EndsWith("..."))
                                {
                                    TooltipHandler.TipRegion(rect5, fileNameWithoutExtension);
                                }
                                GUI.color = Color.white;
                                Text.Anchor = TextAnchor.UpperLeft;
                            }
                            finally
                            {
                                GUI.EndGroup();
                            }

                            num += vector.y;
                            num2++;
                        }
                    }
                    finally
                    {
                        Widgets.EndScrollView();
                    }

                    if (needReload)
                    {
                        needReload = false;
                        InvalidateDialogCaches();
                        Utils.changeFolder(Settings.curFolder, __instance);
                    }

                    Rect saveFolder = new Rect(0f, inRect.height + 15f, 32f, 32f);
                    if (Widgets.ButtonImage(saveFolder, Tex.texFolder2, Color.white, Color.green))
                    {
                        string text = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves");
                        DirectoryInfo directoryInfo = new DirectoryInfo(text);
                        if (!directoryInfo.Exists)
                            directoryInfo.Create();
                        Process.Start(new ProcessStartInfo(text) { UseShellExecute = true });
                    }
                    TooltipHandler.TipRegion(saveFolder, "ARS_OpenSaveFolder".Translate());

                    if (Widgets.ButtonImage(new Rect(inRect.width - 52f, inRect.height + 5f, 40f, 40f), Tex.texMoreSettings, Color.white, Color.green))
                    {
                        var dialog = new Dialog_ModSettings(Utils.curModRef);
                        /*var selModField = Traverse.Create(dialog).Field<Mod>("selMod");
                        if (selModField.FieldExists())
                            selModField.Value = Utils.curModRef;*/
                        Traverse.Create(dialog).Field<Mod>("selMod").Value = Utils.curModRef;
                        Find.WindowStack.Add(dialog);
                    }

                    // Cache du comptage de sauvegardes dans le dossier courant (rafraîchi toutes les 1s max au lieu de 120x/s)
                    if (cachedFolderForCount != Settings.curFolder || Time.realtimeSinceStartup - lastFolderCountCheckTime > 1.0f)
                    {
                        cachedFolderForCount = Settings.curFolder;
                        cachedFolderSaveCount = Utils.getNbSavesInVF(Settings.curFolder);
                        lastFolderCountCheckTime = Time.realtimeSinceStartup;
                    }

                    Rect statusNbSavesRect = new Rect(inRect.width / 2f + 100f, inRect.height + 15f, 150f, 40f);
                    GUI.color = Color.gray;
                    Widgets.Label(statusNbSavesRect, "ARS_StatusTextP1".Translate(cachedFolderSaveCount));
                    GUI.color = Color.white;

                    if (Utils.selectedSaves.Count != 0)
                    {
                        Rect statusTextRect = new Rect(inRect.width / 2f + 260f, inRect.height + 15f, 240f, 40f);
                        Widgets.Label(new Rect(inRect.width / 2f + 230f, inRect.height + 15f, 20f, 40f), "|");
                        GUI.color = Color.green;
                        Widgets.Label(statusTextRect, "ARS_StatusTextP2".Translate(Utils.selectedSaves.Count, Utils.FormatSize(selectedSavesSize)));
                        GUI.color = Color.white;
                    }

                    return false;
                }
                catch (Exception e)
                {
                    Utils.logMsg("Error : " + e.Message + "\nStackTrace : " + e.StackTrace);
                    return true;
                }
            }

            static private void DoTypeInField(Rect rect, ref string typingName, ref Dialog_FileList instance)
            {
                Widgets.BeginGroup(rect);
                try
                {
                    bool flag = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
                    float y = rect.height - 35f;
                    Text.Font = GameFont.Small;
                    Text.Anchor = TextAnchor.MiddleLeft;
                    GUI.SetNextControlName("MapNameField");
                    string str = Widgets.TextField(new Rect(5f, y, 400f, 35f), typingName, Settings.maxSaveCharLength);

                    if (str.Length <= Settings.maxSaveCharLength)
                    {
                        typingName = str;
                    }

                    if (!Utils.focusedNameArea)
                    {
                        Utils.focusedNameArea = true;
                        UI.FocusControl("MapNameField", instance);
                    }
                    if (Widgets.ButtonText(new Rect(420f, y, rect.width - 400f - 20f, 35f), "SaveGameButton".Translate()) || flag)
                    {
                        if (typingName.NullOrEmpty())
                        {
                            Messages.Message("NeedAName".Translate(), MessageTypeDefOf.RejectInput, historical: false);
                        }
                        else
                        {
                            Traverse.Create(instance).Method("DoFileInteraction", typingName?.Trim()).GetValue();
                        }
                    }
                    Text.Anchor = TextAnchor.UpperLeft;
                }
                finally
                {
                    Widgets.EndGroup();
                }
            }
        }
    }
}
