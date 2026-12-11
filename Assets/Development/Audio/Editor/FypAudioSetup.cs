using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Fyp.Development.Audio.EditorTools
{
    /// <summary>
    /// "Tools/FYP/Audio/Build Audio Library" (idempotent; touches no scene): creates the AudioMixer
    /// (Master > Music, Ambience, SFX, UI) if missing, applies streaming import settings to the BGM, measures each
    /// track's RMS loudness and creates/updates <c>Resources/FypAudioLibrary.asset</c>. Per-track volumes are only
    /// computed for new entries (or with the "Recompute Track Gains" menu), so Inspector tuning is preserved.
    /// </summary>
    public static class FypAudioSetup
    {
        const string Root = "Assets/Development/Audio";
        const string MusicFolder = Root + "/Music";
        const string MixerPath = Root + "/FypAudioMixer.mixer";
        const string LibraryPath = Root + "/Resources/FypAudioLibrary.asset";
        static readonly string[] Groups = { "Music", "Ambience", "SFX", "UI" };
        // Loudness references for the per-clip compensation (active RMS of the peak-normalised processed clips).
        const float SfxReferenceDb = -20f, AmbienceReferenceDb = -26f;

        static readonly (MusicCue cue, string file)[] Tracks =
        {
            (MusicCue.MainMenu, "BGM_MainMenu.mp3"),
            (MusicCue.Storyline, "BGM_Storyline.mp3"),
            (MusicCue.MainHub, "BGM_MainHub.mp3"),
            (MusicCue.Ruin1, "BGM_Ruin1_Skyward.mp3"),
            (MusicCue.Ruin2, "BGM_Ruin2_Tidewell.mp3"),
            (MusicCue.Ruin3, "BGM_Ruin3_GuardiansTrial.mp3"),
            (MusicCue.AfterRuin3, "BGM_AfterRuin3_Restoration.mp3"),
            // Final Portal ending music: the original Restore recording (section start/loop set on the track entry).
            (MusicCue.PortalRestore, Root + "/SFX/Source/SRC_Restore.mp3"),
        };

        [MenuItem("Tools/FYP/Audio/Build Audio Library")]
        public static void Build() => Debug.Log(Run(false));

        [MenuItem("Tools/FYP/Audio/Recompute Track Gains")]
        public static void Recompute() => Debug.Log(Run(true));

        [MenuItem("Tools/FYP/Audio/Reprocess SFX and Ambience (overwrites processed WAVs)")]
        public static void Reprocess() => Debug.Log(Run(true, true));

        public static string Run(bool recomputeGains) => Run(recomputeGains, false);

        public static string Run(bool recomputeGains, bool reprocess)
        {
            var log = new StringBuilder("[Audio] ");
            var mixer = EnsureMixer(log);

            var lib = AssetDatabase.LoadAssetAtPath<FypAudioLibrary>(LibraryPath);
            if (lib == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));
                lib = ScriptableObject.CreateInstance<FypAudioLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
                log.Append("library created; ");
            }
            lib.mixer = mixer;
            if (mixer != null)
            {
                lib.musicGroup = FindGroup(mixer, "Music");
                lib.ambienceGroup = FindGroup(mixer, "Ambience");
                lib.sfxGroup = FindGroup(mixer, "SFX");
                lib.uiGroup = FindGroup(mixer, "UI");
            }

            var list = new List<MusicTrack>(lib.tracks ?? new MusicTrack[0]);
            foreach (var (cue, file) in Tracks)
            {
                string path = file.StartsWith("Assets/") ? file : MusicFolder + "/" + file;
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) { log.Append($"MISSING {path}; "); continue; }

                // Measure while decompressed, then switch to streaming (long music, low memory).
                float rmsDb = Measure(importer, path);
                ApplyStreaming(importer);

                var track = list.Find(t => t != null && t.cue == cue);
                bool isNew = track == null;
                if (isNew) { track = new MusicTrack { cue = cue }; list.Add(track); }
                track.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (!float.IsNaN(rmsDb)) track.measuredRmsDb = (float)Math.Round(rmsDb, 1);
                // A track played from a section keeps its hand-set gain (the whole-file RMS does not describe it).
                if ((isNew || recomputeGains) && !float.IsNaN(rmsDb) && track.loopEndSeconds <= 0f)
                    track.volume = Mathf.Clamp((float)Math.Round(Mathf.Pow(10f, (lib.referenceRmsDb - rmsDb) / 20f), 2), .1f, 2f);
                log.Append($"{cue}: {track.measuredRmsDb:F1} dB -> x{track.volume:F2}; ");
            }
            list.Sort((a, b) => a.cue.CompareTo(b.cue));
            lib.tracks = list.ToArray();

            // Phase 2: processed SFX and ambience (WAVs written only when missing unless reprocessing).
            log.Append(FypAudioProcessing.ProcessAll(reprocess).Replace("\n", "; "));
            // Processing decodes sources fully; the Restore source is also music, so it streams again afterwards.
            foreach (var (cue, file) in Tracks)
                if (file.StartsWith("Assets/") && AssetImporter.GetAtPath(file) is AudioImporter si &&
                    si.defaultSampleSettings.loadType != AudioClipLoadType.Streaming) ApplyStreaming(si);
            var sfx = new List<SfxEntry>(lib.sfx ?? new SfxEntry[0]);
            foreach (var d in FypAudioProcessing.Sfx)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(FypAudioProcessing.OutputPath(d));
                var e = sfx.Find(x => x != null && x.id == d.id);
                bool isNew = e == null;
                if (isNew)
                {
                    e = new SfxEntry { id = d.id, category = d.category, maxInstances = d.maxInstances, minInterval = d.minInterval,
                                       sustained = d.sustained, duckMusic = d.duckMusic };
                    sfx.Add(e);
                }
                e.clip = clip;
                float rms = FypAudioProcessing.ActiveRmsDb(clip);
                if (!float.IsNaN(rms)) e.measuredRmsDb = (float)Math.Round(rms, 1);
                if ((isNew || recomputeGains) && !float.IsNaN(rms))
                    e.volume = Mathf.Clamp((float)Math.Round(Mathf.Pow(10f, (SfxReferenceDb - rms) / 20f), 2), .1f, 1f);
            }
            sfx.Sort((a, b) => a.id.CompareTo(b.id));
            lib.sfx = sfx.ToArray();
            var amb = new List<AmbienceTrack>(lib.ambience ?? new AmbienceTrack[0]);
            foreach (var d in FypAudioProcessing.Ambience)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(FypAudioProcessing.OutputPath(d));
                var a = amb.Find(x => x != null && x.cue == d.ambience);
                bool isNew = a == null;
                if (isNew) { a = new AmbienceTrack { cue = d.ambience }; amb.Add(a); }
                a.clip = clip;
                float rms = FypAudioProcessing.ActiveRmsDb(clip);
                if (!float.IsNaN(rms)) a.measuredRmsDb = (float)Math.Round(rms, 1);
                if ((isNew || recomputeGains) && !float.IsNaN(rms))
                    a.volume = Mathf.Clamp((float)Math.Round(Mathf.Pow(10f, (AmbienceReferenceDb - rms) / 20f), 2), .1f, 2f);
            }
            lib.ambience = amb.ToArray();
            foreach (var e in lib.sfx) log.Append($"{e.id}: {e.measuredRmsDb:F1} dB -> x{e.volume:F2}; ");
            foreach (var a in lib.ambience) log.Append($"{a.cue}: {a.measuredRmsDb:F1} dB -> x{a.volume:F2}; ");
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static float Measure(AudioImporter importer, string path)
        {
            var s = importer.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) return float.NaN;
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return float.NaN;
            double sum = 0;
            foreach (var v in data) sum += v * v;
            return (float)(20.0 * Math.Log10(Math.Sqrt(sum / Math.Max(1, data.Length)) + 1e-9));
        }

        static void ApplyStreaming(AudioImporter importer)
        {
            var s = importer.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = .6f;
            s.preloadAudioData = false;
            importer.defaultSampleSettings = s;
            importer.loadInBackground = true;
            importer.forceToMono = false;
            importer.SaveAndReimport();
        }

        static AudioMixerGroup FindGroup(AudioMixer mixer, string name)
        {
            foreach (var g in mixer.FindMatchingGroups(name)) if (g.name == name) return g;
            return null;
        }

        /// <summary>Unity has no public API to create a mixer asset; this uses the Editor's own
        /// AudioMixerController (what Assets > Create > Audio Mixer calls) through reflection.</summary>
        static AudioMixer EnsureMixer(StringBuilder log)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            try
            {
                var type = typeof(Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController");
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                if (mixer == null)
                {
                    type.GetMethod("CreateMixerControllerAtPath", F).Invoke(null, new object[] { MixerPath });
                    AssetDatabase.ImportAsset(MixerPath);
                    mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
                    log.Append("mixer created; ");
                }
                object controller = mixer;
                var master = type.GetProperty("masterGroup", F).GetValue(controller);
                var createGroup = type.GetMethod("CreateNewGroup", F, null, new[] { typeof(string), typeof(bool) }, null);
                MethodInfo addChild = null;
                foreach (var m in type.GetMethods(F)) if (m.Name == "AddChildToParent" && m.GetParameters().Length == 2) addChild = m;
                foreach (var name in Groups)
                {
                    if (FindGroup(mixer, name) != null) continue;
                    var group = createGroup.Invoke(controller, new object[] { name, false });
                    addChild.Invoke(controller, new[] { group, master });
                    log.Append($"group {name} added; ");
                }
                EditorUtility.SetDirty(mixer);
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogError("[Audio] Could not create the mixer automatically (create it via Assets > Create > Audio Mixer " +
                               $"at {MixerPath} with groups Music/Ambience/SFX/UI under Master): {e}");
            }
            return mixer;
        }
    }
}
