using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;
using UnityEngine;

namespace aRandomKiwi.ARS
{
    [StaticConstructorOnStartup]
    static class Tex
    {
        public static readonly Texture2D texMoveOutTrash;
        public static readonly Texture2D texMoveToTrashSelected;
        public static readonly Texture2D texFolderToTrash;
        public static readonly Texture2D texTrash;
        public static readonly Texture2D texDeleteFolder;
        public static readonly Texture2D texDeleteSelected;
        public static readonly Texture2D texDeleteX;
        public static readonly Texture2D texDeleteX2;
        public static readonly Texture2D texAdd;
        public static readonly Texture2D texMove;
        public static readonly Texture2D texMoveDisabled;
        public static readonly Texture2D texMore;
        public static readonly Texture2D texLogo;
        public static readonly Texture2D texEdit;
        public static readonly Texture2D texSearch;
        public static readonly Texture2D texFolder;
        public static readonly Texture2D texFolder2;
        public static readonly Texture2D texEditDisabled;
        public static readonly Texture2D texBGNoPreview;
        public static readonly Texture2D texLogoVer;
        public static readonly Texture2D texSettings;
        public static readonly Texture2D texSel;
        public static readonly Texture2D texUnSel;
        public static readonly Texture2D texCheckAll;
        public static readonly Texture2D texUnCheckAll;
        public static readonly Texture2D texMoreSettings;

        public static readonly Texture2D texOrderDateASC;
        public static readonly Texture2D texOrderDateDESC;
        public static readonly Texture2D texOrderNameASC;
        public static readonly Texture2D texOrderNameDESC;
        public static readonly Texture2D texOrderSizeASC;
        public static readonly Texture2D texOrderSizeDESC;

        static Tex()
        {
            try
            {
                texMoveOutTrash = ContentFinder<Texture2D>.Get("UI/MoveOutTrash", true);
                texMoveToTrashSelected = ContentFinder<Texture2D>.Get("UI/MoveToTrashSelected", true);
                texFolderToTrash = ContentFinder<Texture2D>.Get("UI/FolderToTrash", true);
                texTrash = ContentFinder<Texture2D>.Get("UI/Trash", true);
                texDeleteFolder = ContentFinder<Texture2D>.Get("UI/DeleteFolder2", true);
                texDeleteSelected = ContentFinder<Texture2D>.Get("UI/DeleteSelected", true);
                texDeleteX = ContentFinder<Texture2D>.Get("UI/DeleteX", true);
                texDeleteX2 = ContentFinder<Texture2D>.Get("UI/DeleteX2", true);
                texAdd = ContentFinder<Texture2D>.Get("UI/Add", true);
                texMove = ContentFinder<Texture2D>.Get("UI/Move2", true);
                texMoveDisabled = ContentFinder<Texture2D>.Get("UI/MoveDisabled", true);
                texMore = ContentFinder<Texture2D>.Get("UI/More", true);
                texLogo = ContentFinder<Texture2D>.Get("UI/Logo", true);
                texEdit = ContentFinder<Texture2D>.Get("UI/Edit2", true);
                texSearch = ContentFinder<Texture2D>.Get("UI/Search", true);
                texFolder = ContentFinder<Texture2D>.Get("UI/Folder", true);
                texFolder2 = ContentFinder<Texture2D>.Get("UI/Folder2", true);
                texEditDisabled = ContentFinder<Texture2D>.Get("UI/EditDisabled2", true);
                texBGNoPreview = ContentFinder<Texture2D>.Get("BG/NoPreview", true);
                texLogoVer = ContentFinder<Texture2D>.Get("UI/LogoVer", true);
                texSettings = ContentFinder<Texture2D>.Get("UI/RimSavesSettings", true);
                texSel = ContentFinder<Texture2D>.Get("UI/Sel", true);
                texUnSel = ContentFinder<Texture2D>.Get("UI/UnSel", true);
                texCheckAll = ContentFinder<Texture2D>.Get("UI/CheckAll", true);
                texUnCheckAll = ContentFinder<Texture2D>.Get("UI/UnCheckAll", true);
                texMoreSettings = ContentFinder<Texture2D>.Get("UI/MoreSettings", true);

                texOrderDateASC = ContentFinder<Texture2D>.Get("UI/orderDateASC", true);
                texOrderDateDESC = ContentFinder<Texture2D>.Get("UI/orderDateDESC", true);
                texOrderNameASC = ContentFinder<Texture2D>.Get("UI/orderNameASC", true);
                texOrderNameDESC = ContentFinder<Texture2D>.Get("UI/orderNameDESC", true);
                texOrderSizeASC = ContentFinder<Texture2D>.Get("UI/orderSizeASC", true);
                texOrderSizeDESC = ContentFinder<Texture2D>.Get("UI/orderSizeDESC", true);
            }
            catch (Exception ex)
            {
                Log.Message("[RimSaves] An error occured while loading tex ressources");
            }
        }
    }
}