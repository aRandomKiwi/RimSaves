using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace aRandomKiwi.ARS
{
    public class Dialog_EditSaveNote : Window
    {
        private const int MaxNoteLength = 350;
        private readonly string prefixedSaveName;
        private string noteText;
        private bool focused = false;

        public override Vector2 InitialSize => new Vector2(460f, 260f);

        public Dialog_EditSaveNote(string prefixedSaveName, string currentNote)
        {
            this.prefixedSaveName = prefixedSaveName;
            this.noteText = currentNote ?? "";
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
        }

        public override void OnAcceptKeyPressed()
        {
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                && (Event.current.control || Event.current.command))
            {
                Event.current.Use();
                SaveNote();
                Close();
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width - 90f, 32f), "ARS_EditNoteTitle".Translate());

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            if (noteText.Length >= MaxNoteLength)
                GUI.color = new Color(1f, 0.45f, 0.45f);
            else if (noteText.Length >= MaxNoteLength - 40)
                GUI.color = new Color(1f, 0.80f, 0.35f);
            else
                GUI.color = Color.gray;

            Widgets.Label(new Rect(inRect.width - 90f, 4f, 90f, 24f), $"{noteText.Length} / {MaxNoteLength}");
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            Rect textAreaRect = new Rect(0f, 40f, inRect.width, 145f);
            GUI.SetNextControlName("ARS_NoteTextArea");
            string updated = Widgets.TextArea(textAreaRect, noteText);
            if (updated.Length <= MaxNoteLength)
                noteText = updated;

            if (!focused)
            {
                focused = true;
                UI.FocusControl("ARS_NoteTextArea", this);
            }

            float btnWidth = 120f;
            if (Widgets.ButtonText(new Rect(inRect.width - btnWidth, inRect.height - 35f, btnWidth, 35f), "Confirm".Translate()))
            {
                SaveNote();
                Close();
            }

            if (Widgets.ButtonText(new Rect(0f, inRect.height - 35f, btnWidth, 35f), "Clear".Translate()))
            {
                noteText = "";
                SaveNote();
                Close();
            }
        }

        private void SaveNote()
        {
            var meta = Utils.getSaveMeta(prefixedSaveName) ?? new Dictionary<string, string>();
            meta["note"] = noteText.Trim();
            Utils.cachedMeta[prefixedSaveName] = meta;
            Utils.setSaveMeta(prefixedSaveName, meta);
            Dialog_FileList_Patch.InvalidateDialogCaches();
        }
    }
}