// Ruin III Phase B installer: builds the Recursive Spell Console panel (Magic Farm design language) under Canvas, attaches
// Ruin03SpellConsole to the R3_MK_SpellConsole marker (top of the console prop), registers the shared E target and modal panel, and adds the
// Editor-only Developer Mode "Ruin III" teleport. Edit Mode only; refuses a dirty scene; idempotent (rebuilds its own panel).
// Menu: Tools/FYP/Ruin III/Install Spell Console (Phase B)
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Theme = Fyp.Development.UI.FypUiTheme;

namespace Fyp.Development.Recursion.EditorTools
{
    public static class Ruin03SpellConsoleInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity", PanelName = "Ruin03SpellConsolePanel";
        static TMP_FontAsset fantasy, mono;
        static Sprite paper, well, moss, paperButton, info;

        [MenuItem("Tools/FYP/Ruin III/Install Spell Console (Phase B)")]
        public static string Install()
        {
            if (Application.isPlaying) return Log("Refused: exit Play Mode first.");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return Log("Refused: open " + ScenePath + ".");
            if (scene.isDirty) return Log("Refused: the scene has unsaved changes. Save or discard them first.");

            var farm = Object.FindFirstObjectByType<Ruin02HarvestConsole>(FindObjectsInactive.Include);
            var prop = GameObject.Find("Region_Ruin03/Markers_GameplayMigration/R3_MK_SpellConsole");
            var arrival = GameObject.Find("Region_Ruin03/Markers_GameplayMigration/R3_MK_PlayerArrival");
            var ihm = Object.FindFirstObjectByType<InteractionHintManager>(FindObjectsInactive.Include);
            var dev = Object.FindFirstObjectByType<RuinDeveloperPanel>(FindObjectsInactive.Include);
            if (farm == null || farm.panel == null || prop == null || arrival == null || ihm == null)
                return Log("Refused: missing farm console, R3_MK_SpellConsole, R3_MK_PlayerArrival or InteractionHintManager.");
            var canvas = farm.panel.transform.parent;
            if (!ReadStyle(farm.panel.transform)) return Log("Refused: could not read the farm panel fonts/sprites.");

            Undo.SetCurrentGroupName("Install Ruin III Spell Console");
            var old = canvas.Find(PanelName);
            int oldModalIndex = -1;
            if (old != null)
            {
                for (int i = 0; i < ihm.modalPanels.Length; i++) if (ihm.modalPanels[i] == old.gameObject) oldModalIndex = i;
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            // ---------------------------------------------------------------- panel
            var panel = Rect(PanelName, canvas, 0, 0, 1, 1);
            panel.transform.SetSiblingIndex(farm.panel.transform.GetSiblingIndex() + 1);
            Img(Rect("Backdrop", panel, 0, 0, 1, 1), null, new Color(0.10f, 0.08f, 0.06f, 0.62f)).raycastTarget = true;
            var surface = Rect("PanelSurface", panel, 0.03f, 0.03f, 0.97f, 0.97f);
            Img(surface, paper, Color.white, Image.Type.Sliced);
            var title = Text("Title", surface, 0.04f, 0.905f, 0.96f, 0.985f, fantasy, 34, Theme.Ink, TextAlignmentOptions.Center);
            title.enableAutoSizing = true; title.fontSizeMin = 24; title.fontSizeMax = 34;
            Img(Rect("HeaderRule", surface, 0.06f, 0.897f, 0.94f, 0.9f), null, Hex("C6A15BD9"));

            // left column: four parchment cards (task, function + helper, expected behaviour, requirements)
            var cardA = Card("TaskCard", surface, 0.77f, 0.885f, "Your Task");
            var task = Text("TaskText", cardA, 0.045f, 0.06f, 0.955f, 0.64f, fantasy, 22, Theme.Ink, TextAlignmentOptions.TopLeft);
            AutoSize(task, 15, 22);

            var cardB = Card("FunctionCard", surface, 0.495f, 0.76f, "Function to Write", 0.83f);
            var sig = CodeBox("SignatureBox", cardB, 0.635f, 0.815f, out _);
            var sub = Text("HelperHeading", cardB, 0.045f, 0.475f, 0.955f, 0.62f, fantasy, 23, Theme.Ink, TextAlignmentOptions.BottomLeft);
            AutoSize(sub, 15, 23); sub.text = "Available Helper";
            var helperSig = CodeBox("HelperBox", cardB, 0.275f, 0.455f, out _);
            var helper = Text("HelperDoc", cardB, 0.045f, 0.04f, 0.955f, 0.255f, fantasy, 21, Hex("4A3B2E"), TextAlignmentOptions.Left);
            AutoSize(helper, 14, 21);

            var cardC = Card("BehaviourCard", surface, 0.27f, 0.485f, "Expected Behaviour", 0.8f);
            for (int i = 0; i < 3; i++)
            {
                float top = 0.775f - i * 0.245f;
                var row = Rect("Example" + (i + 1), cardC, 0.035f, top - 0.205f, 0.965f, top);
                Img(row, well, Hex("E8CA9259"), Image.Type.Sliced);
                var call = Text("Call", row, 0.03f, 0, 0.6f, 1, mono, 20, Hex("2B2721"), TextAlignmentOptions.Left);
                AutoSize(call, 13, 20); call.fontStyle = FontStyles.Bold; call.text = Ruin03SpellConsole.Examples[i, 0] + " <color=#A9853F>→</color>";
                var res = Text("Result", row, 0.6f, 0, 0.98f, 1, fantasy, 21, Theme.Ink, TextAlignmentOptions.Left);
                AutoSize(res, 13, 21); res.text = Ruin03SpellConsole.Examples[i, 1];
            }

            var cardD = Card("RequirementsCard", surface, 0.03f, 0.26f, "Requirements", 0.82f);
            var req = Text("RequirementList", cardD, 0.045f, 0.04f, 0.955f, 0.8f, fantasy, 21, Theme.Ink, TextAlignmentOptions.TopLeft);
            AutoSize(req, 14, 21); req.lineSpacing = 12;
            req.text = string.Join("\n", Ruin03SpellConsole.Requirements.Select(r => "<color=#A9853F>-</color>  " + r));

            // right column: code editor
            var editor = Rect("CodeEditor", surface, 0.39f, 0.4f, 0.965f, 0.885f);
            Img(editor, well, Hex("2B2721"), Image.Type.Sliced);
            var input = Undo.AddComponent<TMP_InputField>(editor.gameObject);
            var viewport = Rect("Text Area", editor, 0, 0, 1, 1); viewport.offsetMin = new Vector2(16, 12); viewport.offsetMax = new Vector2(-28, -12);
            Undo.AddComponent<RectMask2D>(viewport.gameObject);
            var ph = Text("Placeholder", viewport, 0, 0, 1, 1, mono, 22, new Color(0.96f, 0.91f, 0.81f, 0.42f), TextAlignmentOptions.TopLeft);
            ph.fontStyle = FontStyles.Italic;
            var code = Text("Text", viewport, 0, 0, 1, 1, mono, 22, Hex("F5E8CE"), TextAlignmentOptions.TopLeft);
            code.richText = false;
            var bar = BuildScrollbar(editor);
            input.textViewport = viewport; input.textComponent = code; input.placeholder = ph; input.verticalScrollbar = bar;
            input.lineType = TMP_InputField.LineType.MultiLineNewline; input.characterLimit = Ruin03SpellLanguage.MaxSourceLength;
            input.richText = false; input.fontAsset = mono; input.pointSize = 22; input.scrollSensitivity = 3;
            input.customCaretColor = true; input.caretColor = Hex("F5E8CE"); input.caretWidth = 2;
            input.selectionColor = new Color(0.78f, 0.63f, 0.36f, 0.45f); input.restoreOriginalTextOnEscape = false; input.onFocusSelectAll = false;
            input.targetGraphic = editor.GetComponent<Image>();

            var status = Text("Status", surface, 0.39f, 0.355f, 0.965f, 0.395f, fantasy, 18, Hex("5C4B3B"), TextAlignmentOptions.Left);
            AutoSize(status, 12, 18);

            // feedback box (farm FeedbackBox: fill + gold accent bar + information icon)
            var fb = Rect("FeedbackBox", surface, 0.39f, 0.215f, 0.965f, 0.345f);
            var fbImg = Img(fb, well, Hex("EFE3C8"), Image.Type.Sliced);
            var accent = Img(Rect("Accent", fb, 0, 0, 0.008f, 1), null, Hex("C6A15B"));
            Img(Rect("Icon", fb, 0.02f, 0.3f, 0.065f, 0.7f), info, Hex("C6A15B")).preserveAspect = true;
            var feedback = Text("Feedback", fb, 0.08f, 0.06f, 0.98f, 0.94f, fantasy, 19, Theme.Ink, TextAlignmentOptions.Left);
            AutoSize(feedback, 12, 19); feedback.richText = true;

            // Magic Tutor hint area
            var tutorBox = Rect("TutorBox", surface, 0.39f, 0.125f, 0.965f, 0.205f);
            Img(tutorBox, well, Hex("E8CA9273"), Image.Type.Sliced);
            var tutor = Text("Tutor", tutorBox, 0.025f, 0.06f, 0.975f, 0.94f, fantasy, 20, Theme.Ink, TextAlignmentOptions.Left);
            AutoSize(tutor, 13, 20); tutor.richText = true;

            // buttons
            var cast = Button("CastSpell", surface, 0.39f, 0.055f, 0.6f, 0.115f, moss, "Cast Spell", Hex("F5E8CE"));
            var clear = Button("ClearCode", surface, 0.615f, 0.055f, 0.765f, 0.115f, paperButton, "Clear", Theme.Ink);
            var close = Button("Close", surface, 0.78f, 0.055f, 0.965f, 0.115f, paperButton, "Close [ESC]", Theme.Ink);
            var keys = Text("KeysFooter", surface, 0.39f, 0.015f, 0.965f, 0.05f, fantasy, 19, Hex("6E5B47"), TextAlignmentOptions.Center);
            AutoSize(keys, 13, 19); keys.text = Ruin03SpellConsole.KeysHint;
            panel.gameObject.SetActive(false);

            // ---------------------------------------------------------------- controller on the existing prop
            var console = prop.GetComponent<Ruin03SpellConsole>(); if (console == null) console = Undo.AddComponent<Ruin03SpellConsole>(prop);
            var ai = prop.GetComponent<ChallengeAIFeedback>(); if (ai == null) ai = Undo.AddComponent<ChallengeAIFeedback>(prop);
            Undo.RecordObject(ai, "Configure tutor");
            ai.manager = farm.aiFeedback != null ? farm.aiFeedback.manager : null;
            ai.challengeId = "Ruin03GuardianTrial"; ai.ruinId = "Ruin03"; ai.challengeName = "The Guardian's Trial";
            ai.objective = "Write a recursive function awakenMagic(int n) that awakens crystals 1..n in ascending order as the calls return.";
            ai.functionCode = "void awakenMagic(int n)  // written by the player\nvoid awakenCrystal(int k)  // provided helper";
            Undo.RecordObject(console, "Configure console");
            console.player = farm.player; console.movement = farm.movement; console.cameraFollow = farm.cameraFollow;
            console.panel = panel.gameObject; console.title = title; console.taskText = task; console.signatureText = sig; console.helperSignatureText = helperSig; console.helperText = helper;
            console.statusText = status; console.feedbackText = feedback; console.tutorText = tutor; console.codeInput = input;
            console.feedbackBox = fbImg; console.feedbackAccent = accent;
            console.castButton = cast; console.clearButton = clear; console.closeButton = close;
            console.aiFeedback = ai; console.useMagicTutor = false; console.interactionRange = 3f;
            // Edit-time preview text (Start() rewrites the same strings at runtime).
            title.text = Ruin03SpellConsole.Title; task.text = Ruin03SpellConsole.TaskLine;
            sig.text = Ruin03SpellConsole.Signature; helperSig.text = Ruin03SpellConsole.HelperSignature; helper.text = Ruin03SpellConsole.HelperDoc;
            feedback.text = "Write your spell, then press Cast Spell.";
            tutor.text = "<color=#5C4B3B>Hints appear here after a cast that does not work.</color>";

            // ---------------------------------------------------------------- shared interaction + modal registration
            var so = new SerializedObject(ihm);
            AppendUnique(so.FindProperty("interactionTargets"), console);
            var modals = so.FindProperty("modalPanels");
            if (oldModalIndex >= 0 && oldModalIndex < modals.arraySize) modals.GetArrayElementAtIndex(oldModalIndex).objectReferenceValue = panel.gameObject;   // rebuild: same slot
            else AppendUnique(modals, panel.gameObject);
            so.ApplyModifiedProperties();

            // ---------------------------------------------------------------- Developer Mode: Ruin III teleport (Editor-only panel)
            string devNote = "dev panel not found";
            if (dev != null && dev.farmButton != null)
            {
                var farmRt = (RectTransform)dev.farmButton.transform;
                var existing = farmRt.parent.Find("TeleportRuin03Button");
                if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
                Undo.RecordObject(farmRt, "Split farm button");
                farmRt.anchorMax = new Vector2(0.495f, farmRt.anchorMax.y);
                var r3 = Object.Instantiate(dev.farmButton.gameObject, farmRt.parent); r3.name = "TeleportRuin03Button";
                Undo.RegisterCreatedObjectUndo(r3, "Ruin III dev button");
                r3.transform.SetSiblingIndex(farmRt.GetSiblingIndex() + 1);
                var rt = (RectTransform)r3.transform; rt.anchorMin = new Vector2(0.505f, farmRt.anchorMin.y); rt.anchorMax = new Vector2(0.9f, farmRt.anchorMax.y);
                var btn = r3.GetComponent<Button>(); btn.onClick = new Button.ButtonClickedEvent();
                var label = r3.GetComponentInChildren<TMP_Text>(true); if (label != null) label.text = "Ruin III (optional)";
                var farmLabel = dev.farmButton.GetComponentInChildren<TMP_Text>(true);
                foreach (var t in new[] { label, farmLabel }) if (t != null) { Undo.RecordObject(t, "Fit label"); t.enableAutoSizing = true; t.fontSizeMin = 12; t.fontSizeMax = Mathf.Max(14, t.fontSize); }
                Undo.RecordObject(dev, "Ruin III dev teleport");
                dev.ruin03Button = btn; dev.ruin03ArrivalSpawn = arrival.transform;
                devNote = "dev button added";
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            var scaler = canvas.GetComponent<CanvasScaler>();
            return Log($"Ruin III spell console installed ({devNote}); targets={ihm.interactionTargets.Length} modals={ihm.modalPanels.Length}; " +
                       $"canvas scaler {(scaler ? scaler.uiScaleMode + " " + scaler.referenceResolution + " match " + scaler.matchWidthOrHeight : "none")}. Scene saved.");
        }

        // ---------------------------------------------------------------- helpers
        static bool ReadStyle(Transform farmPanel)
        {
            var all = farmPanel.GetComponentsInChildren<Transform>(true);
            Image I(string n) => all.Where(t => t.name == n).Select(t => t.GetComponent<Image>()).FirstOrDefault(i => i != null && i.sprite != null);
            TMP_Text T(string n) => all.Where(t => t.name == n).Select(t => t.GetComponent<TMP_Text>()).FirstOrDefault(x => x != null);
            fantasy = T("Title")?.font; mono = T("Code")?.font;
            paper = I("PanelSurface")?.sprite; well = I("CodeWell")?.sprite; moss = I("Submit")?.sprite; paperButton = I("Close")?.sprite; info = I("Icon")?.sprite;
            return fantasy != null && mono != null && paper != null && well != null && moss != null && paperButton != null;
        }

        static RectTransform Rect(string name, Transform parent, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.layer = parent.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1); rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static Image Img(RectTransform rt, Sprite sprite, Color color, Image.Type type = Image.Type.Simple)
        {
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = sprite; img.color = color; img.type = sprite != null ? type : Image.Type.Simple;
            img.raycastTarget = false; return img;
        }

        static TextMeshProUGUI Text(string name, Transform parent, float x0, float y0, float x1, float y1, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            var t = Rect(name, parent, x0, y0, x1, y1).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font; t.fontSize = size; t.color = color; t.alignment = align; t.raycastTarget = false; t.richText = true;
            return t;
        }

        // Subtle parchment card with a heading; headingBottom is the card-relative y where the heading band starts.
        static RectTransform Card(string name, Transform parent, float y0, float y1, string heading, float headingBottom = 0.66f)
        {
            var card = Rect(name, parent, 0.035f, y0, 0.375f, y1);
            Img(card, well, Hex("E8CA924D"), Image.Type.Sliced);
            Img(Rect("Accent", card, 0, 0, 0.008f, 1), null, Hex("C6A15BB3"));
            var h = Text("Heading", card, 0.045f, headingBottom, 0.955f, 0.96f, fantasy, 24, Theme.Ink, TextAlignmentOptions.BottomLeft);
            AutoSize(h, 16, 24); h.fontStyle = FontStyles.Bold; h.text = heading;
            return card;
        }

        static TextMeshProUGUI CodeBox(string name, Transform card, float y0, float y1, out RectTransform box)
        {
            box = Rect(name, card, 0.045f, y0, 0.955f, y1);
            Img(box, well, Hex("2B2721"), Image.Type.Sliced);
            var t = Text("Code", box, 0.04f, 0.05f, 0.96f, 0.95f, mono, 21, Hex("F5E8CE"), TextAlignmentOptions.Left);
            AutoSize(t, 13, 21); t.richText = false;
            return t;
        }

        static void AutoSize(TMP_Text t, float min, float max) { t.enableAutoSizing = true; t.fontSizeMin = min; t.fontSizeMax = max; }

        static Button Button(string name, Transform parent, float x0, float y0, float x1, float y1, Sprite sprite, string label, Color labelColor)
        {
            var rt = Rect(name, parent, x0, y0, x1, y1);
            var img = Img(rt, sprite, Color.white, Image.Type.Sliced); img.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.colors = Theme.ButtonColors();
            var t = Text("Label", rt, 0, 0, 1, 1, fantasy, 24, labelColor, TextAlignmentOptions.Center); AutoSize(t, 14, 24); t.text = label;
            return b;
        }

        static Scrollbar BuildScrollbar(Transform parent)
        {
            var rt = Rect("Scrollbar", parent, 1, 0, 1, 1); rt.offsetMin = new Vector2(-18, 10); rt.offsetMax = new Vector2(-6, -10);
            Img(rt, well, new Color(1, 1, 1, 0.08f), Image.Type.Sliced).raycastTarget = true;
            var area = Rect("Sliding Area", rt, 0, 0, 1, 1);
            var handle = Rect("Handle", area, 0, 0, 1, 1);
            var hImg = Img(handle, well, new Color(0.78f, 0.63f, 0.36f, 0.75f), Image.Type.Sliced); hImg.raycastTarget = true;
            var bar = rt.gameObject.AddComponent<Scrollbar>(); bar.handleRect = handle; bar.targetGraphic = hImg; bar.direction = Scrollbar.Direction.BottomToTop;
            return bar;
        }

        static void AppendUnique(SerializedProperty arr, Object item)
        {
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == item) return;
            arr.InsertArrayElementAtIndex(arr.arraySize); arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = item;
        }

        static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
        static string Log(string m) { Debug.Log("[Ruin03SpellConsoleInstaller] " + m); return m; }
    }
}
