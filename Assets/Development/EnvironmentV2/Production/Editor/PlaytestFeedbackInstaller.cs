// Internal playtest feedback (Dec 2026) applied to CozyWoodland_Production.unity in one editor pass (run once from a saved scene).
// Scene/asset wiring only; behaviour lives in the runtime scripts. Reuses existing assets: the Harvest Console UI elements
// (approved design reference) are cloned for the Magic Leap panel, the Ruin II ritual-circle mesh + hub amber rune material
// form the destination circle, the existing Ruin II magic rock is duplicated for the second teleport stone.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Fyp.Development.Progress;
using Fyp.Development.Recursion;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Fyp.Development.EnvironmentV2.Production
{
    public static class PlaytestFeedbackInstaller
    {
        const string FallSource = @"C:\Users\Yee Lam\Downloads\PolyArtWizardMesh@Falling Idle.fbx";
        const string FallAsset = "Assets/Animation/PolyArtWizardMesh@Falling Idle.fbx";
        const string JumpAsset = "Assets/Animation/PolyArtWizardMesh@Running Jump.fbx";
        const string ControllerAsset = "Assets/Animation/PlayerAnimator.controller";
        const string CirclePrefab = CozyWoodlandProductionBuilder.Root + "/Region_Ruin02/Prefabs/R2_RitualCircle_Outer.prefab";
        const string AmberBand = CozyWoodlandProductionBuilder.Root + "/Materials/M_CW_Rune_Band_Amber.mat";
        static readonly Vector3 OvershootLocal = new Vector3(0f, 0f, 170.5f);     // Ruin I region-local, verified clear terrain

        static Transform FindIn(Scene sc, string path)
        {
            var parts = path.Split(new[] { '/' }, 2); var r = sc.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
            return r == null ? null : parts.Length == 1 ? r.transform : r.transform.Find(parts[1]);
        }

        // ------------------------------------------------------------------ falling clip
        public static string ImportFallingAnimation()
        {
            var log = new StringBuilder();
            if (!File.Exists(FallAsset))
            {
                if (!File.Exists(FallSource)) throw new FileNotFoundException(FallSource);
                File.Copy(FallSource, FallAsset); AssetDatabase.ImportAsset(FallAsset);
            }
            var jump = (ModelImporter)AssetImporter.GetAtPath(JumpAsset);
            var mi = (ModelImporter)AssetImporter.GetAtPath(FallAsset);
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            mi.sourceAvatar = jump.sourceAvatar;
            mi.importAnimation = true; mi.importCameras = false; mi.importLights = false; mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.SaveAndReimport();
            var clips = mi.defaultClipAnimations;
            if (clips.Length == 0) throw new System.InvalidOperationException("Falling FBX has no animation take.");
            var c = clips[0]; c.name = "Falling Idle"; c.loopTime = true;
            c.lockRootRotation = true; c.keepOriginalOrientation = true;
            c.lockRootHeightY = true; c.keepOriginalPositionY = true;
            c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
            mi.clipAnimations = new[] { c };
            mi.SaveAndReimport();
            var clip = AssetDatabase.LoadAllAssetsAtPath(FallAsset).OfType<AnimationClip>().First(a => !a.name.StartsWith("__preview__"));
            log.AppendLine($"falling clip '{clip.name}' {clip.length:F2}s humanMotion={clip.isHumanMotion} avatar copied from {(jump.sourceAvatar ? jump.sourceAvatar.name : "null")}");
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAsset);
            var sm = ac.layers[0].stateMachine;
            var state = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Falling Idle");
            if (state == null)
            {
                var loco = sm.states.Select(s => s.state).First(s => s.name == "Locomotion");
                state = sm.AddState("Falling Idle", new Vector3(300, 220, 0));
                state.writeDefaultValues = loco.writeDefaultValues;
            }
            state.motion = clip; state.speed = 1f;
            EditorUtility.SetDirty(ac); AssetDatabase.SaveAssets();
            log.AppendLine("controller: 'Falling Idle' state on Base Layer (no transitions; entered/left by the jump controller only)");
            return log.ToString();
        }

        // ------------------------------------------------------------------ scene
        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var sc = SceneManager.GetActiveScene();
            if (sc.path != CozyWoodlandProductionBuilder.ScenePath || sc.isDirty) throw new System.InvalidOperationException("Open the saved production scene first.");
            var log = new StringBuilder();
            var jump = Object.FindFirstObjectByType<Ruin01MagicJumpController>(FindObjectsInactive.Include);
            var route = jump.jumpStartPoint.parent;
            if (route.Find("OvershootLanding") != null) throw new System.InvalidOperationException("Already applied; restore the checkpoint first.");
            var canvas = FindIn(sc, "Canvas");
            var cam = FindIn(sc, "Main Camera"); var tpc = cam.GetComponent<CwpThirdPersonCamera>();
            var r1 = FindIn(sc, "Region_Ruin01");

            // ---- 1. Magic Leap: overshoot landing, destination circle, fixed simulation camera, falling clip
            var over = new GameObject("OvershootLanding").transform; over.SetParent(route, false);
            var op = r1.position + OvershootLocal;
            if (!Physics.Raycast(op + Vector3.up * 25f, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore)) throw new System.InvalidOperationException("no ground at the overshoot landing");
            over.position = hit.point + Vector3.up * (jump.destinations[4].position.y - GroundY(jump.destinations[4].position));
            over.rotation = Quaternion.LookRotation(Vector3.forward);
            bool clear = !Physics.OverlapCapsule(hit.point + Vector3.up * .6f, hit.point + Vector3.up * 1.7f, .45f, ~(1 << 2), QueryTriggerInteraction.Ignore).Any(c => c != hit.collider);
            var rec = r1.GetComponentInChildren<CwpFallRecovery>(true);
            log.AppendLine($"overshoot landing {over.position:F2} on {hit.collider.name}, clear={clear}, inside boundary={rec.OutsideBy(hit.point) < -3f}, fall zone={rec.InFallZone(hit.point)}");
            if (!clear) throw new System.InvalidOperationException("overshoot landing blocked");

            var land = jump.destinations[4].position; float gy = GroundY(land);
            var circlePf = AssetDatabase.LoadAssetAtPath<GameObject>(CirclePrefab);
            var circle = (GameObject)PrefabUtility.InstantiatePrefab(circlePf, route); circle.name = "DestinationRuneCircle";
            circle.transform.position = new Vector3(land.x, gy + .03f, land.z); circle.transform.rotation = Quaternion.identity;
            var cr = circle.GetComponentInChildren<MeshRenderer>();
            float size = Mathf.Max(cr.bounds.size.x, cr.bounds.size.z);
            circle.transform.localScale = Vector3.one * (4.4f / Mathf.Max(.01f, size));
            var amber = AssetDatabase.LoadAssetAtPath<Material>(AmberBand);
            cr.sharedMaterials = cr.sharedMaterials.Select(_ => amber).ToArray();
            cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var col in circle.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            var glow = new GameObject("CircleGlow").AddComponent<Light>(); glow.transform.SetParent(circle.transform, false);
            glow.transform.position = circle.transform.position + Vector3.up * .8f; glow.type = LightType.Point; glow.range = 7f; glow.intensity = 2.5f;
            glow.color = jump.circleIdleColor; glow.shadows = LightShadows.None;
            log.AppendLine($"destination circle at {circle.transform.position:F2}, diameter 4.4 m (ritual-circle mesh, amber rune band)");

            // fixed camera: elevated, beside the route, framing start -> circle -> overshoot in the left part of the screen (panel on the right)
            var start = jump.jumpStartPoint.position; var mid = (start + over.position) * .5f;
            var camPose = new GameObject("JumpSimulationCamera").transform; camPose.SetParent(route, false);
            var lookAt = mid + new Vector3(9f, 0f, 6f);
            camPose.position = mid + new Vector3(62f, 46f, -58f);
            camPose.rotation = Quaternion.LookRotation(lookAt - camPose.position, Vector3.up);
            bool camBlocked = Physics.Linecast(lookAt + Vector3.up * 2f, camPose.position, out var camHit, ~(1 << 2), QueryTriggerInteraction.Ignore);
            log.AppendLine($"simulation camera {camPose.position:F1} looking at {lookAt:F1}; line of sight {(camBlocked ? "BLOCKED by " + camHit.collider.name : "clear")}");

            var fall = AssetDatabase.LoadAllAssetsAtPath(FallAsset).OfType<AnimationClip>().FirstOrDefault(a => !a.name.StartsWith("__preview__"));
            jump.overshootLanding = over; jump.destinationCircle = cr; jump.simulationCameraPose = camPose; jump.fallingClip = fall;

            // ---- 2. Magic Leap panel: structured layout cloned from the Harvest Console (approved reference)
            log.Append(BuildJumpPanel(canvas, jump));
            EditorUtility.SetDirty(jump);

            // ---- 3. challenge UI consistency: drop the grey backdrops behind non-interactive explanation text
            int boxes = 0;
            foreach (var p in new[] { "RecursionPracticePanel/InfoBox_Explanation", "Ruin02PracticePanel/InfoBox_Explanation", "JumpGuidedSimulationPanel/InfoBox_Instruction" })
            { var t = canvas.Find(p); var img = t != null ? t.GetComponent<Image>() : null; if (img != null && img.enabled) { img.enabled = false; EditorUtility.SetDirty(img); boxes++; } }
            var gh = canvas.Find("JumpGuidedSimulationPanel/StackHeading")?.GetComponent<TMP_Text>();
            if (gh != null) { gh.text = "CALL STACK  |  active frame at top"; EditorUtility.SetDirty(gh); }
            log.AppendLine($"grey explanation backdrops hidden: {boxes}; jump guided-simulation stack heading = active frame at top");

            // ---- 4. Ruin II: arrival faces the Magic Book and ritual circle; separate farm / hub stones
            log.Append(Ruin02Travel(sc, tpc));

            // ---- 5. Main Hub shrine completion glow (Ruin I amber, Ruin II blue)
            var tracker = Object.FindFirstObjectByType<FragmentProgressTracker>(FindObjectsInactive.Include);
            var glowRoot = new GameObject("HubShrineCompletionGlow").transform; glowRoot.SetParent(FindIn(sc, "Production_Gameplay"), false);
            foreach (var (id, marker) in new[] { (FragmentProgressTracker.Ruin01, "P2_MK_Skyward_TeleportStone"), (FragmentProgressTracker.Ruin02, "P2_MK_Tidewell_TeleportStone") })
            {
                var p = FindIn(sc, "CWP_Production/Markers_PlanningOnly/" + marker).position;
                var env = FindIn(sc, "CWP_Production/Environment");
                var rends = env.GetComponentsInChildren<MeshRenderer>(true).Where(r => Vector3.Distance(r.bounds.center, p) <= 12f &&
                    r.sharedMaterials.Any(m => m != null && m.IsKeywordEnabled("_EMISSION") && (m.name.Contains("Rune") || m.name.Contains("Crystal") || m.name.Contains("Magic")))).ToArray();
                var lights = FindIn(sc, "CWP_Production").GetComponentsInChildren<Light>(true).Where(l => Vector3.Distance(l.transform.position, p) < 12f).ToArray();
                var g = new GameObject("ShrineGlow_" + id).AddComponent<FragmentShrineGlow>(); g.transform.SetParent(glowRoot, false); g.transform.position = p;
                g.progress = tracker; g.fragmentId = id; g.renderers = rends; g.lights = lights;
                log.AppendLine($"shrine glow {id}: {rends.Length} emissive renderers, {lights.Length} lights ({marker})");
            }

            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(sc); EditorSceneManager.SaveScene(sc);
            log.AppendLine("saved " + sc.path);
            return log.ToString();
        }

        static float GroundY(Vector3 p) =>
            Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 30f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? h.point.y : p.y;

        static T Clone<T>(Transform src, Transform parent, string name = null) where T : Component
        {
            var go = Object.Instantiate(src.gameObject, parent, false); go.name = name ?? src.name;
            var rt = (RectTransform)go.transform; var s = (RectTransform)src;
            rt.anchorMin = s.anchorMin; rt.anchorMax = s.anchorMax; rt.offsetMin = s.offsetMin; rt.offsetMax = s.offsetMax; rt.pivot = s.pivot;
            go.SetActive(true);
            foreach (var b in go.GetComponentsInChildren<Button>(true)) { b.onClick = new Button.ButtonClickedEvent(); }
            foreach (var f in go.GetComponentsInChildren<TMP_InputField>(true))
            { f.onEndEdit = new TMP_InputField.SubmitEvent(); f.onSubmit = new TMP_InputField.SubmitEvent(); f.onValueChanged = new TMP_InputField.OnChangeEvent(); f.onSelect = new TMP_InputField.SelectionEvent(); f.onDeselect = new TMP_InputField.SelectionEvent(); }
            return go.GetComponent<T>();
        }

        static void Anchor(Transform t, float x0, float y0, float x1, float y1)
        { var rt = (RectTransform)t; rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1); rt.offsetMin = rt.offsetMax = Vector2.zero; }

        static string BuildJumpPanel(Transform canvas, Ruin01MagicJumpController jump)
        {
            var hp = canvas.Find("MagicHarvestConsolePanel"); var jp = canvas.Find("Ruin01JumpPanel");
            var view = hp.GetComponentInParent<Canvas>().GetComponentsInChildren<Ruin02HarvestConsoleView>(true).FirstOrDefault()
                ?? Object.FindFirstObjectByType<Ruin02HarvestConsoleView>(FindObjectsInactive.Include);
            // same footprint as the Harvest Console: right third, full height (the simulation view stays on the left)
            var jrt = (RectTransform)jp; var hrt = (RectTransform)hp;
            jrt.anchorMin = hrt.anchorMin; jrt.anchorMax = hrt.anchorMax; jrt.pivot = hrt.pivot; jrt.offsetMin = hrt.offsetMin; jrt.offsetMax = hrt.offsetMax;
            foreach (var n in new[] { "Prompt", "NInput", "CastButton", "CloseButton", "InfoBox_ExecutionStatus", "ExecutionStatus" })
            { var t = jp.Find(n); if (t != null) t.gameObject.SetActive(false); }   // retired (kept inactive, not deleted)
            var title = jp.Find("Title"); Anchor(title, .12f, .91f, .88f, .98f);
            var tt = title.GetComponent<TMP_Text>(); var ht = hp.Find("Title").GetComponent<TMP_Text>();
            tt.font = ht.font; tt.fontSharedMaterial = ht.fontSharedMaterial; tt.fontSize = 34; tt.text = "Recursive Magic Jump"; tt.enableAutoSizing = false;
            Clone<RectTransform>(hp.Find("HeaderRule"), jp);
            var state = Clone<TMP_Text>(hp.Find("State"), jp); Anchor(state.transform, .06f, .86f, .94f, .905f); state.text = "";
            var well = Clone<RectTransform>(hp.Find("CodeWell"), jp); Anchor(well, .06f, .655f, .94f, .85f);
            var code = Clone<TMP_Text>(hp.Find("Code"), jp); Anchor(code.transform, .09f, .665f, .92f, .84f); code.text = Ruin01MagicJumpController.BuildCode(-1);

            var stack = Clone<RectTransform>(hp.Find("StackCard"), jp, "StackCard"); Anchor(stack, .06f, .395f, .49f, .64f);
            var frames = Enumerable.Range(1, 5).Select(i => stack.Find("StackFrame" + i)).ToList();
            while (frames.Count < 7) { var f = Object.Instantiate(frames[4].gameObject, stack, false); f.name = "StackFrame" + (frames.Count + 1); frames.Add(f.transform); }
            for (int i = 0; i < 7; i++) Anchor(frames[i], .05f, .80f - (i + 1) * .112f + .01f, .95f, .80f - i * .112f);
            var more = stack.Find("StackMore"); if (more != null) more.gameObject.SetActive(false);
            var heading = stack.Find("StackHeading").GetComponent<TMP_Text>(); Anchor(heading.transform, .06f, .83f, .94f, .98f);
            jump.stackHeading = heading;
            jump.stackRows = frames.Select(f => f.GetComponent<Image>()).ToArray();
            jump.stackLabels = frames.Select(f => f.GetComponentInChildren<TMP_Text>(true)).ToArray();
            foreach (var l in jump.stackLabels) { l.text = ""; }

            var steps = Clone<RectTransform>(hp.Find("ProgressCard"), jp, "StepsCard"); Anchor(steps, .51f, .395f, .94f, .64f);
            var stepFont = steps.Find("ProgressHeading").GetComponent<TMP_Text>();
            var stepsGo = Object.Instantiate(stepFont.gameObject, steps, false); stepsGo.name = "Steps";
            foreach (Transform ch in steps.Cast<Transform>().ToList()) if (ch.gameObject != stepsGo) Object.DestroyImmediate(ch.gameObject);
            var stepsText = stepsGo.GetComponent<TMP_Text>(); Anchor(stepsGo.transform, .06f, .04f, .94f, .97f);
            stepsText.fontSize = 19; stepsText.enableAutoSizing = true; stepsText.fontSizeMin = 14; stepsText.fontSizeMax = 19;
            stepsText.alignment = TextAlignmentOptions.TopLeft; stepsText.lineSpacing = 6; stepsText.text = "";
            jump.stepsText = stepsText;

            var fb = Clone<RectTransform>(hp.Find("FeedbackBox"), jp); Anchor(fb, .06f, .205f, .94f, .38f);
            var fbText = Clone<TMP_Text>(hp.Find("Feedback"), jp); Anchor(fbText.transform, .17f, .21f, .92f, .375f);
            fbText.enableAutoSizing = true; fbText.fontSizeMin = 15; fbText.fontSizeMax = 21; fbText.text = "";
            jump.statusText = fbText; jump.feedbackFill = fb.GetComponent<Image>(); jump.feedbackIcon = fb.Find("Icon")?.GetComponent<Image>();
            if (view != null) { jump.iconInfo = view.iconInfo; jump.iconCorrect = view.iconCorrect; jump.iconIncorrect = view.iconIncorrect; }

            var input = Clone<TMP_InputField>(hp.Find("AnswerInput"), jp, "NInput"); Anchor(input.transform, .06f, .12f, .94f, .19f);
            input.contentType = TMP_InputField.ContentType.IntegerNumber; input.characterLimit = 3; input.text = "";
            var ph = input.placeholder as TMP_Text; if (ph != null) ph.text = "Starting value of n (0 to " + Ruin01MagicJumpController.MaxN + ")";
            var cast = Clone<Button>(hp.Find("Submit"), jp, "CastButton"); Anchor(cast.transform, .06f, .04f, .60f, .11f);
            cast.GetComponentInChildren<TMP_Text>(true).text = "Cast Spell";
            var close = Clone<Button>(hp.Find("Close"), jp, "CloseButton"); Anchor(close.transform, .62f, .04f, .94f, .11f);
            close.GetComponentInChildren<TMP_Text>(true).text = "Close [ESC]";
            jump.input = input; jump.castButton = cast; jump.closeButton = close; jump.codeText = code; jump.stateText = state;
            // draw order: backdrops first, then text, then controls
            title.SetAsLastSibling(); fbText.transform.SetAsLastSibling(); input.transform.SetAsLastSibling(); cast.transform.SetAsLastSibling(); close.transform.SetAsLastSibling();
            return "jump panel: harvest-style layout (code, state, call stack x7 at top-left, spell steps, feedback, input, Cast/Close); old prompt/status hidden\n";
        }

        static string Ruin02Travel(Scene sc, CwpThirdPersonCamera tpc)
        {
            var log = new StringBuilder();
            var reg = FindIn(sc, "Region_Ruin02"); var area = reg.Find("Gameplay/Ruin02_Area"); var o = reg.position;
            var entry = area.Find("SpawnPoints/EntrySpawn"); entry.rotation = Quaternion.Euler(0f, 22f, 0f);
            var hubGate = FindIn(sc, "Production_Gameplay/Hub_Ruin02_Gateway").GetComponent<RuinEntrance>(); hubGate.alignCameraOnArrival = tpc; EditorUtility.SetDirty(hubGate);
            var farmReturn = Object.FindObjectsByType<Ruin02FarmAccess>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(f => f.enabled && f.name == "FarmReturnPoint");
            farmReturn.alignCameraOnArrival = true; EditorUtility.SetDirty(farmReturn);
            var book = area.GetComponentInChildren<Ruin02BookInteraction>(true).transform;
            var toBook = book.position - entry.position; toBook.y = 0;
            log.AppendLine($"Ruin II arrival yaw 22 (book {Vector3.SignedAngle(entry.forward, toBook, Vector3.up):F0} deg from view centre, ritual dais {Vector3.SignedAngle(entry.forward, o + new Vector3(0, 0, 4) - entry.position, Vector3.up):F0} deg); camera aligned on arrival from hub and farm");

            // existing stone -> Return to Main Hub only
            var rp = area.Find("Interactables/ReturnInteractionPoint"); var gate = rp.GetComponent<Ruin02ReturnGate>();
            gate.route = Ruin02ReturnGate.Route.HubOnly; gate.alignCameraOnArrival = true; EditorUtility.SetDirty(gate);
            var hubLabel = rp.GetComponentInChildren<Ruin02ReturnStoneLabel>(true);
            hubLabel.entranceText = hubLabel.collectText = "Return to Main Hub"; hubLabel.returnText = "Return to Main Hub"; EditorUtility.SetDirty(hubLabel);

            // new stone -> Magical Farm only (same state machine, same prerequisites), in front of the farm-gateway arch
            var farmStone = new GameObject("MagicalFarmGatewayStone").transform; farmStone.SetParent(area.Find("Interactables"), false);
            farmStone.position = o + new Vector3(-8.6f, 0.3f, -6.0f);
            var rockSrc = rp.Find("ReturnMagicRock"); var rock = Object.Instantiate(rockSrc.gameObject, farmStone, true); rock.name = "FarmMagicRock";
            rock.transform.position = farmStone.position;
            var labelSrc = rp.Find("DestinationLabel"); var label = Object.Instantiate(labelSrc.gameObject, farmStone, true); label.name = "DestinationLabel";
            label.transform.position = farmStone.position + (labelSrc.position - rp.position);
            var fgate = farmStone.gameObject.AddComponent<Ruin02ReturnGate>();
            fgate.returnEntrance = gate.returnEntrance; fgate.progress = gate.progress; fgate.lockedMessage = gate.lockedMessage; fgate.farmAccess = gate.farmAccess;
            fgate.messageSeconds = gate.messageSeconds; fgate.route = Ruin02ReturnGate.Route.FarmOnly; fgate.originOverride = farmStone; fgate.rangeOverride = 3f; fgate.alignCameraOnArrival = true;
            var flabel = label.GetComponent<Ruin02ReturnStoneLabel>(); flabel.gate = fgate;
            flabel.entranceText = "Magical Farm"; flabel.collectText = "Magical Farm (complete)"; flabel.returnText = "Magical Farm (complete)";
            var tint = rock.GetComponent<Fyp.Development.UI.FypEmissionTint>();
            if (tint != null) { tint.emission = new Color(.45f, 1.9f, .55f); EditorUtility.SetDirty(tint); }   // green farm accent; the hub stone keeps blue
            var face = Ruin02.Ruin02GameplayMigration.FaceRune(rock.transform, o + new Vector3(-3f, 0f, -3f));
            log.AppendLine($"farm gateway stone at {(farmStone.position - o):F1} (green rune, {face}); original stone = Return to Main Hub");

            var ihm = Object.FindFirstObjectByType<InteractionHintManager>();
            var so = new SerializedObject(ihm); var arr = so.FindProperty("interactionTargets");
            arr.arraySize++; arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = fgate; so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"interaction targets: {arr.arraySize}");
            return log.ToString();
        }
    }
}
