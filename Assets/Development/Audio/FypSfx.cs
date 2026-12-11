namespace Fyp.Development.Audio
{
    /// <summary>One-line, presentation-only entry point for gameplay code. Never throws, never blocks and does
    /// nothing when the audio manager is absent; callers must not depend on it for any gameplay outcome.</summary>
    public static class FypSfx
    {
        public static void Play(SfxId id)
        {
            var m = FypAudioManager.Instance;
            if (m != null) m.PlaySfx(id);
        }

        /// <summary>Same sound at another pitch (e.g. the ascending Ruin III crystal awakenings). 1 = original.</summary>
        public static void Play(SfxId id, float pitch)
        {
            var m = FypAudioManager.Instance;
            if (m != null) m.PlaySfx(id, pitch);
        }

        /// <summary>Fades out every voice of a sustained sound (e.g. a cancelled cinematic).</summary>
        public static void Stop(SfxId id, float fadeSeconds = .5f)
        {
            var m = FypAudioManager.Instance;
            if (m != null) m.StopSfx(id, fadeSeconds);
        }
    }
}
