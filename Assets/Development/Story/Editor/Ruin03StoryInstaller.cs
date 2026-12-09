using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Fyp.Development.Recursion;

namespace Fyp.Development.Story.EditorTools
{
    /// <summary>Ruin III storyline (Phase 1 of the Ruin III narrative plan). Idempotent: adds the missing Ruin III story
    /// events to the scene's StoryDirector (existing events untouched), wires the read-only Ruin III references, and
    /// installs the Magic Book interaction on R3_MK_MagicBook. Refuses Play Mode, a dirty scene or the wrong scene.</summary>
    public static class Ruin03StoryInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";

        [MenuItem("Tools/FYP/Ruin III/Install Storyline (Phase 1)")]
        static void Menu() => Debug.Log(Install());

        public static string Install()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: active scene is " + scene.path;
            if (scene.isDirty) return "Refused: scene has unsaved changes.";
            var directorGo = GameObject.Find("Production_Gameplay/Story");
            var director = directorGo != null ? directorGo.GetComponent<StoryDirector>() : null;
            if (director == null) return "Refused: StoryDirector missing.";
            var markers = GameObject.Find("Region_Ruin03/Markers_GameplayMigration");
            var bookMarker = markers != null ? markers.transform.Find("R3_MK_MagicBook") : null;
            var platform = markers != null ? markers.transform.Find("R3_MK_PlatformCentre") : null;
            var console = Object.FindFirstObjectByType<Ruin03SpellConsole>(FindObjectsInactive.Include);
            var ihm = Object.FindFirstObjectByType<InteractionHintManager>(FindObjectsInactive.Include);
            if (bookMarker == null || platform == null || console == null || console.simulation == null || console.movement == null || ihm == null)
                return "Refused: Ruin III markers, Spell Console, simulation or InteractionHintManager missing.";

            // Fixed view for the Magic Book reading: the follow camera behind a player at the lectern sits in the path-side tree.
            var anchors = directorGo.transform.Find("CinematicAnchors");
            if (anchors == null) return "Refused: Story/CinematicAnchors missing.";
            var bookView = anchors.Find("Ruin3_MagicBookView");
            if (bookView == null)
            {
                bookView = new GameObject("Ruin3_MagicBookView").transform;
                Undo.RegisterCreatedObjectUndo(bookView.gameObject, "Ruin III book view");
                bookView.SetParent(anchors, false);
            }
            Vector3 viewAt = new Vector3(-6.0f, 2.5f, -1512.2f), viewLook = new Vector3(-3.2f, 1.0f, -1509.8f);
            bookView.SetPositionAndRotation(viewAt, Quaternion.LookRotation(viewLook - viewAt));

            Undo.RecordObject(director, "Ruin III storyline");
            var events = new List<StoryEvent>(director.events ?? new StoryEvent[0]);
            int added = 0;
            foreach (var e in StoryScript.DefaultEvents())
            {
                if (e.id != StoryScript.I_Ruin3Arrival && e.id != StoryScript.I_Ruin3MagicBook && e.id != StoryScript.J_Ruin3Complete) continue;
                // Arrival: turn toward the library during the lines, then guide the player to the Magic Book.
                if (e.id == StoryScript.I_Ruin3Arrival) { e.lookDuring = platform; e.lookAfter = bookMarker; }
                if (e.id == StoryScript.I_Ruin3MagicBook) e.poseDuring = bookView;
                if (e.id == StoryScript.J_Ruin3Complete) e.lookDuring = platform;        // the awakened crystals
                int at = events.FindIndex(x => x != null && x.id == e.id);
                if (at >= 0) events[at] = e;                                              // refresh text and camera from StoryScript
                else { events.Add(e); added++; }
            }
            director.events = events.ToArray();
            director.ruin3Console = console;
            director.ruin3Simulation = console.simulation;
            EditorUtility.SetDirty(director);

            var book = bookMarker.GetComponent<Ruin03MagicBook>();
            if (book == null) book = Undo.AddComponent<Ruin03MagicBook>(bookMarker.gameObject);
            Undo.RecordObject(book, "Ruin III Magic Book");
            book.director = director; book.movement = console.movement;
            EditorUtility.SetDirty(book);

            var so = new SerializedObject(ihm);
            var targets = so.FindProperty("interactionTargets");
            bool registered = false;
            for (int i = 0; i < targets.arraySize; i++) if (targets.GetArrayElementAtIndex(i).objectReferenceValue == book) registered = true;
            if (!registered) { targets.InsertArrayElementAtIndex(targets.arraySize); targets.GetArrayElementAtIndex(targets.arraySize - 1).objectReferenceValue = book; }
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            return $"Ruin III storyline installed: events added={added} (total {director.events.Length}); book registered={(registered ? "already" : "now")}; " +
                   $"targets={ihm.interactionTargets.Length}; saved={saved}";
        }
    }
}
