using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Fyp.Development.EnvironmentV2.Production;

namespace Fyp.Development.Story.EditorTools
{
    /// <summary>Ruin III Phase 4: Blessing of the Ancient Tree. Idempotent: builds Production_Gameplay/Story/AncientTreeBlessing
    /// (root energy, canopy shimmer, glow), four camera shots around the Ancient Tree, the separate Guardian's Blessing panel
    /// (cloned from the ending panel's style), registers the panel as a modal, adds the two blessing events to the
    /// StoryDirector and wires it. Only the Ancient Tree's own renderer is referenced; no shared material is modified.
    /// Refuses Play Mode, a dirty scene or the wrong scene.</summary>
    public static class Ruin03BlessingInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        const string TreePath = "CWP_Production/Environment/P1_Trees_Playable/P1_Tree_Ancient/LIB_Tree_Ancient_Grand_v2.001";

        [MenuItem("Tools/FYP/Ruin III/Install Ancient Tree Blessing (Phase 4)")]
        static void Menu() => Debug.Log(Install());

        public static string Install()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: active scene is " + scene.path;
            if (scene.isDirty) return "Refused: scene has unsaved changes.";
            var storyGo = GameObject.Find("Production_Gameplay/Story");
            var director = storyGo != null ? storyGo.GetComponent<StoryDirector>() : null;
            var anchors = storyGo != null ? storyGo.transform.Find("CinematicAnchors") : null;
            var treeGo = GameObject.Find(TreePath);
            var tree = treeGo != null ? treeGo.GetComponent<MeshRenderer>() : null;
            var ihm = Object.FindFirstObjectByType<InteractionHintManager>(FindObjectsInactive.Include);
            var effects = Object.FindFirstObjectByType<MagicMomentEffects>(FindObjectsInactive.Include);
            var canvas = GameObject.Find("Canvas");
            var finalOverlay = canvas != null ? canvas.transform.Find("FinalPortalOverlay") : null;
            var ending = finalOverlay != null ? finalOverlay.Find("EndingPanel") : null;
            if (director == null || anchors == null || tree == null || ihm == null || ending == null)
                return "Refused: StoryDirector, CinematicAnchors, Ancient Tree renderer, InteractionHintManager or EndingPanel missing.";
            int slot = System.Array.FindIndex(tree.sharedMaterials, m => m != null && m.name == "M_CW_Leaf_A");
            if (slot < 0) return "Refused: Ancient Tree foliage slot (M_CW_Leaf_A) not found.";

            Vector3 root = new Vector3(33f, 1f, -31f);                // trunk base (P1_Tree_Ancient)
            Vector3 canopy = tree.bounds.center + Vector3.up * 2f;     // upper canopy

            var blessingT = Child(storyGo.transform, "AncientTreeBlessing");
            blessingT.position = root;
            var blessing = Get<AncientTreeBlessing>(blessingT.gameObject);
            Undo.RecordObject(blessing, "Ancient Tree blessing");
            blessing.tree = tree;
            blessing.foliageSlot = slot;
            blessing.effects = effects;
            blessing.rootEnergy = BuildRootEnergy(blessingT, root, effects);
            blessing.canopyShimmer = BuildShimmer(blessingT, canopy, tree.bounds.size, effects);
            blessing.glow = BuildGlow(blessingT, canopy);

            // Shots: from the sanctuary side (the guardian's familiar view), low at the roots, craning up, then a high wide.
            Vector3 toSanctuary = new Vector3(-.84f, 0f, .54f).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, toSanctuary);
            blessing.shotWide = Shot(anchors, "Blessing_Wide", root + toSanctuary * 20f + Vector3.up * 5f, root + Vector3.up * 5f);
            blessing.shotRoots = Shot(anchors, "Blessing_Roots", root + toSanctuary * 10f + Vector3.up * .4f, root + Vector3.up * 2.5f);
            blessing.shotCanopy = Shot(anchors, "Blessing_Canopy", root + (toSanctuary * 17f + side * 5f) + Vector3.up * 3.5f, root + Vector3.up * 7f);
            blessing.shotFinal = Shot(anchors, "Blessing_Final", root + (toSanctuary * .82f - side * .57f) * 21f + Vector3.up * 9f, root + Vector3.up * 5.5f);

            string panel = BuildPanel(canvas.transform, ending, blessing);
            EditorUtility.SetDirty(blessing);

            // Modal registration so prompts and the objective HUD stay hidden while the panel is open.
            var so = new SerializedObject(ihm);
            var modals = so.FindProperty("modalPanels");
            bool registered = false;
            for (int i = 0; i < modals.arraySize; i++) if (modals.GetArrayElementAtIndex(i).objectReferenceValue == blessing.overlay) registered = true;
            if (!registered) { modals.InsertArrayElementAtIndex(modals.arraySize); modals.GetArrayElementAtIndex(modals.arraySize - 1).objectReferenceValue = blessing.overlay; }
            so.ApplyModifiedProperties();

            Undo.RecordObject(director, "Ancient Tree blessing events");
            var events = new List<StoryEvent>(director.events ?? new StoryEvent[0]);
            int added = 0;
            foreach (var e in StoryScript.DefaultEvents())
            {
                if (e.id != StoryScript.K_Blessing && e.id != StoryScript.K_BlessingGranted) continue;
                int at = events.FindIndex(x => x != null && x.id == e.id);
                if (at >= 0) events[at] = e; else { events.Add(e); added++; }
            }
            director.events = events.ToArray();
            director.blessing = blessing;
            EditorUtility.SetDirty(director);

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            return $"Ancient Tree blessing installed: foliage slot {slot}; events added={added} (total {director.events.Length}); panel {panel}; " +
                   $"modal registered={(registered ? "already" : "now")} (modals {ihm.modalPanels.Length}); saved={saved}";
        }

        static Transform Shot(Transform anchors, string name, Vector3 at, Vector3 look)
        {
            var t = Child(anchors, name);
            t.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
            return t;
        }

        static Material Mote(MagicMomentEffects effects) =>
            effects != null && effects.burst != null ? effects.burst.GetComponent<ParticleSystemRenderer>().sharedMaterial : null;

        static Gradient Fade()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .2f), new GradientAlphaKey(.8f, .7f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        /// <summary>Golden energy rising from a ring around the roots, spiralling gently up the trunk.</summary>
        static ParticleSystem BuildRootEnergy(Transform parent, Vector3 root, MagicMomentEffects effects)
        {
            var t = Child(parent, "RootEnergy");
            t.SetPositionAndRotation(root + Vector3.down * .6f, Quaternion.Euler(-90f, 0f, 0f));
            var ps = Get<ParticleSystem>(t.gameObject);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(.12f, .32f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .82f, .3f, 1f), new Color(1f, .6f, .14f, .9f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 900;
            var em = ps.emission; em.rateOverTime = 190f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 3.4f; sh.radiusThickness = .45f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(.7f); vel.radial = new ParticleSystem.MinMaxCurve(-.35f);
            vel.x = new ParticleSystem.MinMaxCurve(0f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
            var col = ps.colorOverLifetime; col.enabled = true; col.color = Fade();
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, .3f));
            var noise = ps.noise; noise.enabled = true; noise.strength = .4f; noise.frequency = .5f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            var mat = Mote(effects); if (mat != null) r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        /// <summary>Gentle golden motes drifting through the canopy (the lasting blessed look).</summary>
        static ParticleSystem BuildShimmer(Transform parent, Vector3 canopy, Vector3 treeSize, MagicMomentEffects effects)
        {
            var t = Child(parent, "CanopyShimmer");
            t.SetPositionAndRotation(canopy, Quaternion.identity);
            var ps = Get<ParticleSystem>(t.gameObject);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.duration = 6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.1f, .35f);
            main.startSize = new ParticleSystem.MinMaxCurve(.1f, .22f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .85f, .38f, .95f), new Color(1f, .66f, .2f, .8f));
            main.gravityModifier = -.03f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;
            var em = ps.emission; em.rateOverTime = 26f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(treeSize.x * .75f, treeSize.y * .35f, treeSize.z * .75f);
            var col = ps.colorOverLifetime; col.enabled = true; col.color = Fade();
            var noise = ps.noise; noise.enabled = true; noise.strength = .3f; noise.frequency = .4f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            var mat = Mote(effects); if (mat != null) r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        static Light BuildGlow(Transform parent, Vector3 canopy)
        {
            var t = Child(parent, "BlessingGlow");
            t.position = canopy + Vector3.down * 2.5f;
            var l = Get<Light>(t.gameObject);
            l.type = LightType.Point; l.color = new Color(1f, .74f, .3f); l.range = 20f; l.intensity = 0f;
            l.shadows = LightShadows.None; l.enabled = false;
            return l;
        }

        /// <summary>Separate panel in the ending panel's style: title, subtitle, quote, footer, Replay and Main Menu.
        /// Cloned once from EndingPanel; fragment chips and the Ruin III reminder are removed from the copy.</summary>
        static string BuildPanel(Transform canvas, Transform ending, AncientTreeBlessing blessing)
        {
            var existing = canvas.Find("GuardianBlessingOverlay");
            GameObject overlay;
            if (existing != null) overlay = existing.gameObject;
            else
            {
                overlay = Object.Instantiate(ending.gameObject, canvas);
                overlay.name = "GuardianBlessingOverlay";
                Undo.RegisterCreatedObjectUndo(overlay, "Guardian's Blessing panel");
                var rt = (RectTransform)overlay.transform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                var p = overlay.transform.Find("Panel");
                foreach (var n in new[] { "CallingChip", "ReturningChip", "Ruin3OptionalReminder" })
                {
                    var c = p.Find(n); if (c != null) Object.DestroyImmediate(c.gameObject);
                }
                var sub = Object.Instantiate(p.Find("Footer").gameObject, p);
                sub.name = "Subtitle";
                sub.transform.SetSiblingIndex(p.Find("HeaderRule").GetSiblingIndex() + 1);
            }
            overlay.transform.SetAsLastSibling();
            var panel = overlay.transform.Find("Panel");
            var title = panel.Find("Title").GetComponent<TMP_Text>();
            var subtitle = panel.Find("Subtitle").GetComponent<TMP_Text>();
            var body = panel.Find("Story").GetComponent<TMP_Text>();
            var footer = panel.Find("Footer").GetComponent<TMP_Text>();
            // Compact layout (owner feedback 10 Dec): shorter parchment, tighter spacing, no italics on quote/footer.
            var panelRt = (RectTransform)panel;
            Undo.RecordObject(panelRt, "Blessing panel layout");
            panelRt.anchorMin = new Vector2(panelRt.anchorMin.x, .21f); panelRt.anchorMax = new Vector2(panelRt.anchorMax.x, .79f);
            var rule = (RectTransform)panel.Find("HeaderRule");
            Undo.RecordObject(rule, "Blessing panel layout");
            rule.anchorMin = new Vector2(rule.anchorMin.x, .816f); rule.anchorMax = new Vector2(rule.anchorMax.x, .823f);   // span = thickness
            foreach (var t in new[] { title, subtitle, body, footer }) Undo.RecordObject(t.rectTransform, "Blessing panel layout");
            Anchor(title, .84f, .95f, .06f, .94f); Anchor(subtitle, .69f, .79f); Anchor(body, .47f, .66f); Anchor(footer, .34f, .43f);
            body.fontStyle = FontStyles.Normal;
            footer.fontStyle = FontStyles.Normal; footer.enableAutoSizing = false; footer.fontSize = 30f;
            subtitle.text = blessing.subtitle; subtitle.color = new Color(.66f, .4f, .05f);   // deep amber: readable on the parchment subtitle.fontStyle = FontStyles.Bold;
            subtitle.enableAutoSizing = false; subtitle.fontSize = Mathf.Max(footer.fontSize * 1.35f, 30f); subtitle.alignment = TextAlignmentOptions.Center;
            body.alignment = TextAlignmentOptions.Center; body.enableAutoSizing = true; body.fontSizeMin = 22f; body.fontSizeMax = 40f;
            blessing.body = blessing.body.Replace("<i>", "").Replace("</i>", "");   // quote shown upright
            title.text = blessing.title; body.text = blessing.body; footer.text = blessing.footer;
            foreach (var t in new[] { title, subtitle, body, footer }) EditorUtility.SetDirty(t);
            blessing.overlay = overlay;
            blessing.group = overlay.GetComponent<CanvasGroup>();
            blessing.titleText = title; blessing.subtitleText = subtitle; blessing.bodyText = body; blessing.footerText = footer;
            var dim = overlay.transform.Find("Dim");
            blessing.backdrop = dim != null ? dim.GetComponent<Image>() : null;
            // Final ending buttons: the cloned Continue button becomes Replay; Main Menu is a copy beside it.
            var replay = panel.Find("ReplayButton");
            if (replay == null) { replay = panel.Find("ContinueButton"); Undo.RecordObject(replay.gameObject, "Replay button"); replay.name = "ReplayButton"; }
            var menu = panel.Find("MainMenuButton");
            if (menu == null)
            {
                menu = Object.Instantiate(replay.gameObject, panel).transform;
                menu.name = "MainMenuButton";
                Undo.RegisterCreatedObjectUndo(menu.gameObject, "Main Menu button");
            }
            blessing.replayButton = Button(replay, "Replay", .14f, .48f);
            blessing.mainMenuButton = Button(menu, "Main Menu", .52f, .86f);
            overlay.SetActive(false);
            return existing != null ? "refreshed" : "created";
        }

        static Button Button(Transform t, string text, float xMin, float xMax)
        {
            var rt = (RectTransform)t;
            Undo.RecordObject(rt, "Ending button");
            rt.anchorMin = new Vector2(xMin, .09f); rt.anchorMax = new Vector2(xMax, .21f); rt.offsetMin = rt.offsetMax = Vector2.zero;
            var b = t.GetComponent<Button>();
            // Clones carry the ending panel's persistent listeners (if any); the blessing adds its own at runtime.
            for (int i = b.onClick.GetPersistentEventCount() - 1; i >= 0; i--) UnityEditor.Events.UnityEventTools.RemovePersistentListener(b.onClick, i);
            var label = t.GetComponentInChildren<TMP_Text>(true);
            if (label != null) { Undo.RecordObject(label, "Ending button"); label.text = text; EditorUtility.SetDirty(label); }
            EditorUtility.SetDirty(b);
            return b;
        }

        static void Anchor(TMP_Text t, float yMin, float yMax, float xMin = .08f, float xMax = .92f)
        {
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(xMin, yMin); rt.anchorMax = new Vector2(xMax, yMax); rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                Undo.RegisterCreatedObjectUndo(t.gameObject, name);
                t.SetParent(parent, false);
            }
            return t;
        }

        static T Get<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : Undo.AddComponent<T>(go);
        }
    }
}
