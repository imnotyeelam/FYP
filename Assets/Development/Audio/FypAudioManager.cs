using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Fyp.Development.Story;

namespace Fyp.Development.Audio
{
    /// <summary>
    /// Persistent audio (Phase 1 BGM, Phase 2 SFX + ambience). Created automatically before the first scene loads
    /// from <c>Resources/FypAudioLibrary</c> and kept across scene loads, so neither scene holds an instance and Replay /
    /// Main Menu never create duplicates. It only READS game state (scene, StoryDirector opening/region, Final Portal,
    /// Ruin III restoration, blessing, modal panels) and never changes gameplay, progression or UI.
    ///
    /// Music priority: MainMenu scene -> MainMenu; opening -> Storyline; Ruin III final sequence (from the accepted
    /// recursive spell through the crystal simulation, Library Restoration, return to the Hub, Ancient Tree and
    /// Guardian's Blessing ending) -> AfterRuin3, one continuous playback in every region; Final Portal activation and
    /// stone reconstruction -> Ruin2 (BGM_Ruin2_Tidewell), then from the fully restored moment through the ending
    /// dialogue and the completion panel -> PortalRestore (SRC_Restore.mp3 from 164 s, section loop); otherwise by region (Ruin II and the Farm share one
    /// continuous track). The final-sequence state lives in the scene (spell console, restoration, blessing), so
    /// Replay / Main Menu reset it with the scene load. Ambience: Hub, Farm, Ruin III forest; Ruin I wind; none on
    /// the menu, in the opening, in the Ruin II chamber or during major restoration cinematics and endings.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class FypAudioManager : MonoBehaviour
    {
        public static FypAudioManager Instance { get; private set; }

        /// <summary>Two looping sources that crossfade (equal power) between clips; a clip still fading out is reclaimed.</summary>
        sealed class Layer
        {
            public readonly AudioSource[] sources = new AudioSource[2];
            readonly float[] weights = new float[2], gains = new float[2];
            int active;
            /// <summary>Optional section loop (seconds; end <= start = play the whole file): at end, the same clip
            /// restarts at start on the other source and the two crossfade, so a tail never plays out.</summary>
            public float loopStart, loopEnd;

            public void Switch(AudioClip clip, float gain, float startSeconds = 0f)
            {
                if (clip == null) { active = -1; return; }
                for (int i = 0; i < 2; i++)
                    if (sources[i].clip == clip && sources[i].isPlaying) { active = i; gains[i] = gain; return; }
                int next = weights[0] <= weights[1] ? 0 : 1;   // reuse the quieter source
                var s = sources[next];
                s.Stop(); s.clip = clip; s.volume = 0f; s.time = Mathf.Clamp(startSeconds, 0f, Mathf.Max(0f, clip.length - .1f));
                weights[next] = 0f; gains[next] = gain; active = next;
                s.Play();
            }

            public void Tick(float step, float master)
            {
                if (loopEnd > loopStart && active >= 0)
                {
                    var a = sources[active];
                    if (a.isPlaying && a.clip != null && a.time >= loopEnd && loopStart < a.clip.length)
                    {
                        int next = 1 - active; var n = sources[next];
                        n.Stop(); n.clip = a.clip; n.volume = 0f; n.time = loopStart;
                        weights[next] = 0f; gains[next] = gains[active]; active = next;
                        n.Play();   // the previous source keeps playing and fades out in the loop below
                    }
                }
                for (int i = 0; i < 2; i++)
                {
                    var s = sources[i];
                    if (s.clip == null) continue;
                    weights[i] = Mathf.MoveTowards(weights[i], i == active ? 1f : 0f, step);
                    s.volume = Mathf.Clamp01(master * gains[i] * Mathf.Sin(weights[i] * Mathf.PI * .5f));
                    if (i != active && weights[i] <= 0f) { s.Stop(); s.clip = null; }
                }
            }
        }

        sealed class Voice
        {
            public AudioSource source;
            public SfxEntry entry;
            public float started, envelope = 1f, fadeRate;   // fadeRate > 0: fading out
            public bool Busy => source.isPlaying && entry != null;
            public bool Live => Busy && fadeRate <= 0f;
        }

        struct Pending { public float at; public SfxId id; }

        const int VoiceCount = 12;
        FypAudioLibrary library;
        readonly Layer music = new Layer(), ambience = new Layer();
        readonly List<Voice> voices = new List<Voice>();
        readonly Dictionary<SfxId, float> lastPlayed = new Dictionary<SfxId, float>();
        readonly List<Pending> pending = new List<Pending>();
        readonly HashSet<int> hookedButtons = new HashSet<int>();
        float duck = 1f, cinematicDuck = 1f, lastRewardAt = -100f;
        int clickFrame = -1, answerFrame = -1;
        AudioListener fallbackListener;
        StoryDirector director;
        InteractionHintManager interactions;
        Fyp.Development.Progress.FragmentProgressTracker tracker;
        float nextLookup, nextListenerCheck, nextButtonScan, lastUpdate;
        StoryDirector.Region lastRegion = StoryDirector.Region.Unknown;

        public MusicCue CurrentCue { get; private set; } = MusicCue.None;
        public AmbienceCue CurrentAmbience { get; private set; } = AmbienceCue.None;
        public bool Ducked => duck < .999f;
        public FypAudioLibrary Library => library;
        /// <summary>Number of voices currently audible for a sound (diagnostics).</summary>
        public int LiveVoices(SfxId id) { int n = 0; foreach (var v in voices) if (v.Live && v.entry.id == id) n++; return n; }
        public int PendingRewards => pending.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var lib = Resources.Load<FypAudioLibrary>(FypAudioLibrary.ResourcePath);
            if (lib == null) { Debug.LogWarning("[Audio] Resources/FypAudioLibrary not found; audio disabled."); return; }
            var go = new GameObject("FypAudioManager");
            DontDestroyOnLoad(go);
            go.AddComponent<FypAudioManager>().library = lib;
        }

        AudioSource NewSource(bool loop, int priority)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f; s.priority = priority;
            s.ignoreListenerPause = true; s.bypassReverbZones = true; s.volume = 0f;
            return s;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            for (int i = 0; i < 2; i++) { music.sources[i] = NewSource(true, 0); ambience.sources[i] = NewSource(true, 64); }
            for (int i = 0; i < VoiceCount; i++) voices.Add(new Voice { source = NewSource(false, 32) });
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void Start()
        {
            if (library != null)
            {
                foreach (var s in music.sources) s.outputAudioMixerGroup = library.musicGroup;
                foreach (var s in ambience.sources) s.outputAudioMixerGroup = library.ambienceGroup;
            }
            CheckListener();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (tracker != null) tracker.FragmentCollected -= OnFragmentCollected;
            if (Instance == this) Instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            director = null; interactions = null; nextLookup = 0f; nextButtonScan = 0f;
            lastRegion = StoryDirector.Region.Unknown;
            // Replay / Main Menu: nothing from the previous scene may keep sounding (a UI click may finish).
            pending.Clear();
            foreach (var v in voices) if (v.Busy && v.entry.category != SfxCategory.UI) Fade(v, .3f);
            CheckListener();   // before the scene's first frame, so two listeners are never enabled together
        }

        // ------------------------------------------------------------------ public SFX API (via FypSfx)

        public void PlaySfx(SfxId id) => PlaySfx(id, 1f);

        public void PlaySfx(SfxId id, float pitch)
        {
            if (library == null || id == SfxId.None) return;
            if (id == SfxId.ButtonClick) { clickFrame = Time.frameCount; return; }   // decided in LateUpdate
            var e = library.FindSfx(id);
            if (e == null) return;
            // A correct/wrong result replaces the click of the button that submitted it (never both).
            if (id == SfxId.AnswerCorrect || id == SfxId.AnswerWrong) answerFrame = Time.frameCount;
            if (e.category == SfxCategory.Reward)
            {
                float now = Time.unscaledTime;
                if (lastPlayed.TryGetValue(id, out float last) && now - last < e.minInterval) return;
                float at = Mathf.Max(now, lastRewardAt + library.rewardGapSeconds);
                lastRewardAt = at;
                if (at > now + .01f) { pending.Add(new Pending { at = at, id = id }); lastPlayed[id] = now; return; }
            }
            StartVoice(e, pitch);
        }

        public void StopSfx(SfxId id, float fadeSeconds)
        {
            foreach (var v in voices) if (v.Busy && v.entry.id == id) Fade(v, fadeSeconds);
        }

        void StartVoice(SfxEntry e, float pitch = 1f)
        {
            float now = Time.unscaledTime;
            if (e.category != SfxCategory.Reward && lastPlayed.TryGetValue(e.id, out float last) && now - last < e.minInterval) return;
            lastPlayed[e.id] = now;
            Voice oldest = null; int count = 0;
            foreach (var v in voices)
                if (v.Live && v.entry.id == e.id) { count++; if (oldest == null || v.started < oldest.started) oldest = v; }
            if (count >= Mathf.Max(1, e.maxInstances) && oldest != null) Fade(oldest, .06f);   // replace, short fade avoids clicks

            Voice free = null;
            foreach (var v in voices) if (!v.Busy) { free = v; break; }
            if (free == null)   // all busy: take the oldest non-sustained voice
                foreach (var v in voices) if (!v.entry.sustained && (free == null || v.started < free.started)) free = v;
            if (free == null) return;
            var s = free.source;
            s.Stop();
            free.entry = e; free.started = now; free.envelope = 1f; free.fadeRate = 0f;
            s.clip = e.clip;
            s.pitch = Mathf.Clamp(pitch, .5f, 2f);   // pooled voices: every start sets it, so unrelated sounds play at 1
            s.outputAudioMixerGroup = e.category == SfxCategory.UI ? library.uiGroup : library.sfxGroup;
            s.volume = VoiceVolume(free);
            s.Play();
        }

        float VoiceVolume(Voice v) => Mathf.Clamp01(library.CategoryGain(v.entry.category) * v.entry.volume * v.envelope);

        static void Fade(Voice v, float seconds) => v.fadeRate = 1f / Mathf.Max(.02f, seconds);

        // ------------------------------------------------------------------ state reading (read only)

        void Lookup()
        {
            if (Time.unscaledTime < nextLookup) return;
            nextLookup = Time.unscaledTime + .5f;
            if (director == null) director = FindFirstObjectByType<StoryDirector>();
            if (director != null && interactions == null) interactions = director.interactionManager;
            // Fragment collection (Calling, Returning, Ruin III): the shared tracker's event, raised once per known id.
            var progress = director != null ? director.progress : null;
            if (progress != tracker)
            {
                if (tracker != null) tracker.FragmentCollected -= OnFragmentCollected;
                tracker = progress;
                if (tracker != null) tracker.FragmentCollected += OnFragmentCollected;
            }
            if (interactions == null) interactions = FindFirstObjectByType<InteractionHintManager>();
            // The Final Portal keeps its own AudioSource for the existing fragment-arrival Coin Pop; route it to SFX.
            var portal = director != null ? director.finalPortal : null;
            if (portal != null && portal.audioSource != null && portal.audioSource.outputAudioMixerGroup != library.sfxGroup)
                portal.audioSource.outputAudioMixerGroup = library.sfxGroup;
        }

        /// <summary>Final Portal activation, reconstruction, Magic Restored and the Main Adventure Completed panel: held
        /// while the sequence is busy AND while its completion panel is still shown, so the track keeps looping until
        /// Continue Exploring closes the panel (Finish hides it and leaves the busy state together).</summary>
        bool PortalSequence
        {
            get
            {
                var portal = director != null ? director.finalPortal : null;
                return portal != null && (portal.IsBusy || (portal.endingGroup != null && portal.endingGroup.gameObject.activeInHierarchy));
            }
        }
        bool Restoring => director != null && director.ruin3Restoration != null && director.ruin3Restoration.IsPlaying;
        bool BlessingSequence => director != null && (director.HasPlayed(StoryScript.K_Blessing) ||
                                 (director.blessing != null && (director.blessing.Blessed || director.blessing.PanelOpen)));
        /// <summary>From the accepted Ruin III spell on (simulation, restoration, Hub, Ancient Tree, ending).</summary>
        bool Ruin3FinalSequence => director != null && ((director.ruin3Console != null && director.ruin3Console.Solved) ||
                                   (director.ruin3Restoration != null && (director.ruin3Restoration.IsPlaying || director.ruin3Restoration.Restored)) ||
                                   BlessingSequence);

        MusicCue ResolveCue()
        {
            if (SceneManager.GetActiveScene().name == GameFlow.MainMenuScene) return MusicCue.MainMenu;
            Lookup();
            if (director == null) return CurrentCue;
            if (!director.HasPlayed(StoryScript.Opening)) return MusicCue.Storyline;
            // Overrides take priority over the region. The Ruin III final sequence is one continuous playback.
            if (Ruin3FinalSequence) return MusicCue.AfterRuin3;
            // Final Portal: Ruin2 during activation and stone reconstruction; Restore from the fully restored moment
            // (its lasting recursive flow starts then) until Continue Exploring closes the completion panel.
            if (PortalSequence) return director.finalPortal.FlowActive ? MusicCue.PortalRestore : MusicCue.Ruin2;

            switch (director.CurrentRegion)
            {
                case StoryDirector.Region.Hub: return MusicCue.MainHub;
                case StoryDirector.Region.Ruin1: return MusicCue.Ruin1;
                case StoryDirector.Region.Ruin2:
                case StoryDirector.Region.Farm: return MusicCue.Ruin2;
                case StoryDirector.Region.Ruin3: return MusicCue.Ruin3;
                default: return CurrentCue == MusicCue.Storyline || CurrentCue == MusicCue.None ? MusicCue.MainHub : CurrentCue;
            }
        }

        AmbienceCue ResolveAmbience()
        {
            if (SceneManager.GetActiveScene().name == GameFlow.MainMenuScene || director == null) return AmbienceCue.None;
            if (!director.HasPlayed(StoryScript.Opening)) return AmbienceCue.None;
            if (PortalSequence || Restoring || BlessingSequence) return AmbienceCue.None;   // major cinematics and endings
            switch (director.CurrentRegion)
            {
                case StoryDirector.Region.Hub:
                case StoryDirector.Region.Farm:
                case StoryDirector.Region.Ruin3: return AmbienceCue.Forest;
                case StoryDirector.Region.Ruin1: return AmbienceCue.Wind;
                case StoryDirector.Region.Ruin2: return AmbienceCue.None;   // Ritual Chamber
                default: return CurrentAmbience;
            }
        }

        bool LearningUiOpen()
        {
            if (interactions == null || interactions.modalPanels == null) return false;
            foreach (var panel in interactions.modalPanels)
                if (panel != null && panel.activeInHierarchy && !Ignored(panel.name)) return true;
            return false;
        }

        bool Ignored(string panelName)
        {
            if (library.duckIgnoredPanels != null) foreach (var n in library.duckIgnoredPanels) if (n == panelName) return true;
            return false;
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (library == null) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            if (now >= nextListenerCheck) CheckListener();
            if (now >= nextButtonScan) HookButtons();

            var cue = ResolveCue();
            if (cue != CurrentCue)
            {
                CurrentCue = cue; var t = library.Find(cue);
                music.Switch(t != null ? t.clip : null, t != null ? t.volume : 0f, t != null ? t.startSeconds : 0f);
                music.loopStart = t != null ? t.loopStartSeconds : 0f;   // optional section loop of the current track
                music.loopEnd = t != null ? t.loopEndSeconds : 0f;
            }
            var amb = ResolveAmbience();
            if (amb != CurrentAmbience) { CurrentAmbience = amb; var a = library.FindAmbience(amb); ambience.Switch(a != null ? a.clip : null, a != null ? a.volume : 0f); }

            if (director != null && director.CurrentRegion != lastRegion)
            {
                // Leaving a region ends its sustained sounds.
                if (lastRegion != StoryDirector.Region.Unknown) foreach (var v in voices) if (v.Busy && v.entry.sustained && v.started < lastUpdate) Fade(v, .8f);   // not one started with the move
                lastRegion = director.CurrentRegion;
            }

            float learnTarget = CurrentCue != MusicCue.MainMenu && CurrentCue != MusicCue.Storyline && LearningUiOpen() ? library.learningDuck : 1f;
            duck = Mathf.MoveTowards(duck, learnTarget, dt / library.duckSeconds);
            bool cinematic = false;
            foreach (var v in voices) if (v.Live && v.entry.duckMusic) { cinematic = true; break; }
            cinematicDuck = Mathf.MoveTowards(cinematicDuck, cinematic ? library.cinematicMusicDuck : 1f, dt / 1.2f);

            music.Tick(dt / library.crossfadeSeconds, library.musicVolume * duck * cinematicDuck);
            ambience.Tick(dt / library.ambienceFadeSeconds, library.ambienceVolume);

            lastUpdate = now;
            for (int i = pending.Count - 1; i >= 0; i--)
                if (now >= pending[i].at) { var e = library.FindSfx(pending[i].id); pending.RemoveAt(i); if (e != null) StartVoice(e); }

            foreach (var v in voices)
            {
                if (!v.Busy) continue;
                if (v.fadeRate > 0f)
                {
                    v.envelope = Mathf.MoveTowards(v.envelope, 0f, v.fadeRate * dt);
                    if (v.envelope <= 0f) { v.source.Stop(); v.source.clip = null; v.entry = null; continue; }
                }
                v.source.volume = VoiceVolume(v);
            }
        }

        void LateUpdate()
        {
            // Button clicks are decided after every Update of the frame, so a correct/wrong result from the same
            // click suppresses it regardless of listener order.
            // (A click raised outside the player loop is resolved at the next LateUpdate; same rule.)
            if (clickFrame < 0) return;
            if (answerFrame < clickFrame && library != null)
            {
                var e = library.FindSfx(SfxId.ButtonClick);
                if (e != null) StartVoice(e);
            }
            clickFrame = -1;
        }

        /// <summary>Adds exactly one click listener to every UI Button (tracked by instance id, never twice).</summary>
        void HookButtons()
        {
            nextButtonScan = Time.unscaledTime + 1.5f;
            foreach (var b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (hookedButtons.Add(b.GetInstanceID())) b.onClick.AddListener(OnButtonClicked);
        }

        void OnButtonClicked() => clickFrame = Time.frameCount;

        void OnFragmentCollected(string id) => PlaySfx(SfxId.FragmentCollected);

        /// <summary>The MainMenu scene has no AudioListener; the manager supplies one only while no other is enabled.</summary>
        void CheckListener()
        {
            nextListenerCheck = Time.unscaledTime + 1f;
            bool other = false;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l != fallbackListener && l.isActiveAndEnabled) { other = true; break; }
            if (!other && fallbackListener == null) fallbackListener = gameObject.AddComponent<AudioListener>();
            if (fallbackListener != null) fallbackListener.enabled = !other;
        }
    }
}
