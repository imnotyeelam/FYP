using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Fyp.Development.Audio
{
    /// <summary>Background music cues. The manager picks one from the scene, story and region state.</summary>
    public enum MusicCue { None, MainMenu, Storyline, MainHub, Ruin1, Ruin2, Ruin3, AfterRuin3, PortalRestore }

    /// <summary>Environmental ambience beds (Phase 2).</summary>
    public enum AmbienceCue { None, Forest, Wind }

    /// <summary>Sound effects (Phase 2). Gameplay code calls <see cref="FypSfx.Play"/> with one of these.</summary>
    public enum SfxId
    {
        None, ButtonClick, AnswerCorrect, AnswerWrong, Teleport, MagicStoneActivation, BridgeStone, PortalStone,
        JumpTrail, PlatformAppear, FragmentCollected, RuinComplete, StaffActivation, CarrotHarvest,
        CrystalAwakening, CrystalEnergy, RestoreLibrary, RestoreShort, BookFly, BookOnShelf
    }

    /// <summary>Mixing category: each has one configurable gain in the library (applied once, on the source).</summary>
    public enum SfxCategory { Gameplay, UI, Reward, Cinematic }

    [Serializable]
    public sealed class SfxEntry
    {
        public SfxId id;
        public AudioClip clip;
        public SfxCategory category;
        [Tooltip("Per-clip gain (loudness compensation). Final volume = category gain x this.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Simultaneous voices of this sound; a new one replaces the oldest.")]
        [Min(1)] public int maxInstances = 1;
        [Tooltip("Requests closer together than this are ignored (prevents accumulation).")]
        [Min(0f)] public float minInterval = .05f;
        [Tooltip("Long sound: faded out on scene load, region change and explicit Stop.")]
        public bool sustained;
        [Tooltip("Lowers the background music while this sound plays (music-like cinematic sounds).")]
        public bool duckMusic;
        [Tooltip("Active-segment RMS (dBFS) of the processed clip when measured (reference only).")]
        public float measuredRmsDb;
    }

    [Serializable]
    public sealed class AmbienceTrack
    {
        public AmbienceCue cue;
        public AudioClip clip;
        [Range(0f, 2f)] public float volume = 1f;
        public float measuredRmsDb;
    }

    [Serializable]
    public sealed class MusicTrack
    {
        public MusicCue cue;
        public AudioClip clip;
        [Tooltip("Per-track gain (loudness compensation). Final volume = music volume x this x duck.")]
        [Range(0f, 2f)] public float volume = 1f;
        [Tooltip("Measured whole-track RMS in dBFS when the library was built (reference only).")]
        public float measuredRmsDb;
        [Tooltip("Playback starts here (seconds) when the cue begins.")]
        [Min(0f)] public float startSeconds;
        [Tooltip("Optional section loop (seconds): at loop end the clip restarts at loop start with a crossfade. " +
                 "End <= start = loop the whole file.")]
        [Min(0f)] public float loopStartSeconds, loopEndSeconds;
    }

    /// <summary>Audio asset library and tuning, loaded from Resources by <see cref="FypAudioManager"/>. Built and
    /// refreshed by "Tools/FYP/Audio/Build Audio Library"; every value can be tuned in the Inspector.</summary>
    [CreateAssetMenu(menuName = "FYP/Audio Library", fileName = "FypAudioLibrary")]
    public sealed class FypAudioLibrary : ScriptableObject
    {
        public const string ResourcePath = "FypAudioLibrary";

        [Header("Mixer (Master > Music / Ambience / SFX / UI)")]
        public AudioMixer mixer;
        public AudioMixerGroup musicGroup, ambienceGroup, sfxGroup, uiGroup;

        [Header("Background music")]
        [Tooltip("Overall BGM level for a track at the reference loudness (quiet, non-distracting).")]
        [Range(0f, 1f)] public float musicVolume = .15f;
        [Tooltip("Reference loudness (dBFS RMS) the per-track gains are computed for.")]
        public float referenceRmsDb = -18f;
        [Min(.1f)] public float crossfadeSeconds = 2.5f;
        [Tooltip("BGM multiplier while a learning panel or Magic Book is open.")]
        [Range(0f, 1f)] public float learningDuck = .5f;
        [Min(.05f)] public float duckSeconds = .6f;
        [Tooltip("Modal panels that are cinematics or endings, not learning UI: they do not duck the music.")]
        public string[] duckIgnoredPanels = { "FinalPortalOverlay", "Ruin03SimulationOverlay", "GuardianBlessingOverlay" };

        public MusicTrack[] tracks = new MusicTrack[0];

        [Header("Sound effects (gains applied once on the source; mixer groups stay at 0 dB)")]
        [Range(0f, 1f)] public float gameplayVolume = .40f;
        [Range(0f, 1f)] public float uiVolume = .25f;
        [Range(0f, 1f)] public float rewardVolume = .50f;
        [Range(0f, 1f)] public float cinematicVolume = .50f;
        [Tooltip("Minimum spacing between reward sounds (fragment collected, ruin complete); later ones are queued.")]
        [Min(0f)] public float rewardGapSeconds = 1.6f;
        [Tooltip("Music multiplier while a music-like cinematic sound (Restore) plays.")]
        [Range(0f, 1f)] public float cinematicMusicDuck = .45f;
        public SfxEntry[] sfx = new SfxEntry[0];

        [Header("Ambience")]
        [Range(0f, 1f)] public float ambienceVolume = .06f;
        [Min(.1f)] public float ambienceFadeSeconds = 3f;
        public AmbienceTrack[] ambience = new AmbienceTrack[0];

        public float CategoryGain(SfxCategory c) =>
            c == SfxCategory.UI ? uiVolume : c == SfxCategory.Reward ? rewardVolume : c == SfxCategory.Cinematic ? cinematicVolume : gameplayVolume;

        public SfxEntry FindSfx(SfxId id)
        {
            if (sfx != null) foreach (var e in sfx) if (e != null && e.id == id && e.clip != null) return e;
            return null;
        }

        public AmbienceTrack FindAmbience(AmbienceCue cue)
        {
            if (ambience != null) foreach (var a in ambience) if (a != null && a.cue == cue && a.clip != null) return a;
            return null;
        }

        public MusicTrack Find(MusicCue cue)
        {
            if (tracks != null) foreach (var t in tracks) if (t != null && t.cue == cue && t.clip != null) return t;
            return null;
        }
    }
}
