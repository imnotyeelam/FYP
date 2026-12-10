using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.UI.EditorTools
{
    /// <summary>One button system for the Magic Books and the guided-simulation (tutorial) panels: the same paper / moss
    /// sprites, tint states, label font and size, one button height and equal slots per row (Finish takes Close's slot).
    /// Book arrows and close icons share one size. Layout/appearance only: no listeners or behaviour change.
    /// Undo-recorded; anchors are recomputed from the new rects so panels keep scaling as before.</summary>
    public static class BookButtonStyleTools
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        static readonly string[] GuidedPanels = { "Ruin01GuidedSimulationPanel", "Ruin02GuidedSimulationPanel", "FarmGuidedSimulationPanel", "JumpGuidedSimulationPanel" };
        static readonly string[] BookPanels = { "AncientSpellbookPanel", "Ruin02AncientSpellbookPanel" };
        const float ButtonHeight = 64f, RowGap = 14f, BookIconSize = 88f, LabelSize = 26f;
        static readonly Color PaperInk = new Color32(0x30, 0x28, 0x20, 0xFF), MossInk = new Color32(0xF5, 0xE8, 0xCE, 0xFF);

        public static ColorBlock States => new ColorBlock
        {
            normalColor = Color.white,
            highlightedColor = new Color(1f, .95f, .84f, 1f),
            pressedColor = new Color(.82f, .76f, .66f, 1f),
            selectedColor = Color.white,                       // no "stuck" highlight after a click
            disabledColor = new Color(.78f, .76f, .72f, .5f),
            colorMultiplier = 1f,
            fadeDuration = .1f,
        };

        [MenuItem("Tools/FYP/UI/Unify Book and Tutorial Buttons")]
        static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: open " + ScenePath + ".";
            if (scene.isDirty) return "Refused: save or discard the scene's changes first.";

            var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Sprite paper = null, moss = null;
            foreach (var b in buttons)
            {
                if (!(b.targetGraphic is Image img) || img.sprite == null) continue;
                if (img.sprite.name == "UI_ButtonPaper") paper = img.sprite;
                if (img.sprite.name == "UI_ButtonMoss") moss = img.sprite;
            }
            if (paper == null || moss == null) return "Refused: UI_ButtonPaper / UI_ButtonMoss not found.";

            int styled = 0, rows = 0, icons = 0;
            var byRow = new Dictionary<Transform, List<Button>>();
            foreach (var b in buttons)
            {
                string panel = PanelOf(b.transform, GuidedPanels);
                if (panel != null && Kind(b.name) != null)
                {
                    if (!byRow.TryGetValue(b.transform.parent, out var list)) byRow[b.transform.parent] = list = new List<Button>();
                    list.Add(b);
                    Style(b, Kind(b.name) == "finish" ? moss : paper, Kind(b.name) == "finish" ? MossInk : PaperInk);
                    styled++;
                }
                else if (PanelOf(b.transform, BookPanels) != null)
                {
                    Undo.RecordObject(b, "Book button states");
                    b.transition = Selectable.Transition.ColorTint; b.colors = States;
                    var rt = (RectTransform)b.transform;
                    Resize(rt, BookIconSize, BookIconSize);
                    icons++;
                }
            }
            foreach (var row in byRow.Values) { LayoutRow(row); rows++; }
            int placed = PlaceBookControls();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"Book/tutorial buttons unified: {styled} text buttons in {rows} rows, {icons} book icon buttons, {placed} book controls positioned. Scene saved.";
        }

        // Reference: the Ruin I Magic Book (AncientSpellbookPanel) at 1920x1080, made symmetric and anchored to the
        // book centre (both books share the centred 1250x1000 parchment), so controls never drift on other aspect
        // ratios and hidden buttons cannot move anything (absolute positions, no layout groups).
        // Object names are historical: "NextButton" is wired as Previous (left), "PreviousButton (1)" as Next (right).
        static readonly Vector2 PreviousPos = new Vector2(-539f, 0f), NextPos = new Vector2(539f, 0f),
                                ClosePos = new Vector2(539f, 446f), PagePos = new Vector2(0f, -430f), PageSize = new Vector2(300f, 50f);

        static int PlaceBookControls()
        {
            int placed = 0;
            foreach (var t in Resources.FindObjectsOfTypeAll<RectTransform>())
            {
                if (!t.gameObject.scene.IsValid() || System.Array.IndexOf(BookPanels, t.name) < 0) continue;
                if (t.GetComponentInChildren<LayoutGroup>(true) != null) Debug.LogWarning("[BookButtonStyleTools] Layout group found in " + t.name);
                foreach (RectTransform ch in t)
                {
                    Vector2? pos = ch.name == "NextButton" ? PreviousPos : ch.name.StartsWith("PreviousButton") ? NextPos :
                                   ch.name == "CloseButton" ? ClosePos : ch.name == "PageNumberText" ? PagePos : (Vector2?)null;
                    if (pos == null) continue;
                    Undo.RecordObject(ch, "Book control position");
                    var size = ch.name == "PageNumberText" ? PageSize : new Vector2(BookIconSize, BookIconSize);
                    ch.anchorMin = ch.anchorMax = ch.pivot = new Vector2(.5f, .5f);
                    ch.sizeDelta = size; ch.anchoredPosition = pos.Value;
                    if (ch.GetComponent<TMP_Text>() is TMP_Text page) { Undo.RecordObject(page, "Page indicator"); page.alignment = TextAlignmentOptions.Center; }
                    placed++;
                }
            }
            return placed;
        }

        static string PanelOf(Transform t, string[] names)
        {
            for (; t != null; t = t.parent) if (System.Array.IndexOf(names, t.name) >= 0) return t.name;
            return null;
        }

        static string Kind(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.StartsWith("prev")) return "prev";
            if (n.StartsWith("next")) return "next";
            if (n.StartsWith("replay")) return "replay";
            if (n.StartsWith("finish")) return "finish";
            if (n.StartsWith("close")) return "close";
            return null;
        }

        static void Style(Button b, Sprite sprite, Color ink)
        {
            Undo.RecordObject(b, "Book button states");
            b.transition = Selectable.Transition.ColorTint; b.colors = States;
            if (b.targetGraphic is Image img)
            {
                Undo.RecordObject(img, "Book button sprite");
                img.sprite = sprite; img.type = Image.Type.Sliced; img.color = Color.white;
            }
            var label = b.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                Undo.RecordObject(label, "Book button label");
                label.enableAutoSizing = true; label.fontSizeMax = LabelSize; label.fontSizeMin = 18; label.fontSize = LabelSize;
                label.color = ink; label.fontStyle = FontStyles.Normal; label.alignment = TextAlignmentOptions.Center;
            }
        }

        // Equal slots across the row's current span, ordered Previous, Next, Replay, Close/Finish (Finish shares
        // Close's slot; where Finish sits on its own line it keeps that line). One height for every button.
        static void LayoutRow(List<Button> row)
        {
            var parent = (RectTransform)row[0].transform.parent;
            float left = float.MaxValue, right = float.MinValue;
            foreach (var b in row) { var r = LocalRect(b); left = Mathf.Min(left, r.xMin); right = Mathf.Max(right, r.xMax); }
            // Finish shares Close's slot only where Close is hidden (Ruin I/II guides need an explicit Finish) or where
            // Finish sits on its own line (farm guide); otherwise (jump guide) it gets its own slot before Close.
            var close = row.Find(b => Kind(b.name) == "close");
            var finish = row.Find(b => Kind(b.name) == "finish");
            bool finishOwnLine = finish != null && close != null && Mathf.Abs(LocalRect(finish).center.y - LocalRect(close).center.y) > ButtonHeight;
            bool finishSharesClose = finish != null && (close == null || !close.gameObject.activeSelf || finishOwnLine);
            var order = new List<string> { "prev", "next", "replay", "finish", "close" };
            if (finishSharesClose) order.Remove("finish");
            order.RemoveAll(k => !row.Exists(b => Kind(b.name) == k || (k == "close" && finishSharesClose && Kind(b.name) == "finish")));
            int slots = order.Count;
            float width = (right - left - RowGap * (slots - 1)) / slots;
            foreach (var b in row)
            {
                string k = Kind(b.name) == "finish" && finishSharesClose ? "close" : Kind(b.name);
                int slot = order.IndexOf(k);
                var cur = LocalRect(b);
                var target = new Rect(left + slot * (width + RowGap), cur.center.y - ButtonHeight / 2f, width, ButtonHeight);
                SetLocalRect((RectTransform)b.transform, parent, target);
            }
        }

        static Rect LocalRect(Button b)
        {
            var rt = (RectTransform)b.transform; var parent = (RectTransform)rt.parent;
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            Vector2 a = parent.InverseTransformPoint(c[0]), z = parent.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(a.x, a.y, z.x, z.y);
        }

        static void SetLocalRect(RectTransform rt, RectTransform parent, Rect r)
        {
            Undo.RecordObject(rt, "Book button layout");
            var p = parent.rect;
            rt.anchorMin = new Vector2((r.xMin - p.xMin) / p.width, (r.yMin - p.yMin) / p.height);
            rt.anchorMax = new Vector2((r.xMax - p.xMin) / p.width, (r.yMax - p.yMin) / p.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void Resize(RectTransform rt, float w, float h)
        {
            Undo.RecordObject(rt, "Book icon size");
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, w);
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
        }
    }
}
