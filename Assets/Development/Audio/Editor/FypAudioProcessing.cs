using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Fyp.Development.Audio.EditorTools
{
    /// <summary>
    /// Audio Phase 2 preparation (no external tools: the imported MP3 copies under SFX/Source and Ambience/Source are
    /// decoded by Unity). Each definition cuts a provisional segment chosen from the measured envelope, adds short
    /// fades (and an equal-power crossfaded loop for ambience), normalises the peak to -1 dBFS and writes a 16-bit WAV
    /// next to the sources. Loudness differences are then compensated per clip in the library (never baked twice).
    /// The source copies stay untouched; the originals in Downloads are never read after the copy.
    /// </summary>
    public static class FypAudioProcessing
    {
        public const string SfxFolder = "Assets/Development/Audio/SFX";
        public const string AmbienceFolder = "Assets/Development/Audio/Ambience";
        const float PeakTarget = .891f;   // -1 dBFS

        public sealed class Def
        {
            public string source, output; public float start, end, fadeIn, fadeOut, loopCrossfade;
            public SfxId id; public AmbienceCue ambience; public SfxCategory category = SfxCategory.Gameplay;
            public int maxInstances = 1; public float minInterval = .05f; public bool sustained, duckMusic;
            public string why;
        }

        static Def S(SfxId id, string src, float start, float end, float fadeIn, float fadeOut, SfxCategory cat, string why,
                     int max = 1, float interval = .05f, bool sustained = false, bool duck = false) =>
            new Def { id = id, source = src, output = "SFX_" + id, start = start, end = end, fadeIn = fadeIn, fadeOut = fadeOut,
                      category = cat, maxInstances = max, minInterval = interval, sustained = sustained, duckMusic = duck, why = why };

        // Times in seconds of the source copy. Provisional: chosen from 10 ms / 100 ms / 2 s RMS envelopes (see handover 70).
        public static readonly Def[] Sfx =
        {
            S(SfxId.ButtonClick, "SRC_Button_Interaction", 0f, .05f, .002f, .01f, SfxCategory.UI, "50 ms click used whole; 2/10 ms fades.", 2, .04f),
            S(SfxId.AnswerCorrect, "SRC_Correctanswer", .05f, 1.08f, .005f, .3f, SfxCategory.Gameplay, "70 ms lead silence removed; chime to -50 dB at 0.64 s, reverb kept to 1.08 s.", 1, .3f),
            S(SfxId.AnswerWrong, "SRC_Wrong_answer", .05f, 1.4f, .005f, .3f, SfxCategory.Gameplay, "Lead silence removed; body ends ~0.78 s, tail kept to 1.4 s.", 1, .3f),
            S(SfxId.Teleport, "SRC_teleport", .06f, 1.9f, .005f, .5f, SfxCategory.Gameplay, "Whoosh 0.1-1.5 s; cut before an unrelated rise at 2.6 s.", 1, .4f),
            S(SfxId.MagicStoneActivation, "SRC_magic_stone_activation", .03f, 2.0f, .005f, .5f, SfxCategory.Gameplay, "Body ends ~1.35 s; 2.0 s with faded tail.", 1, .5f),
            S(SfxId.BridgeStone, "SRC_stone", 7.70f, 11.90f, .05f, 1.2f, SfxCategory.Gameplay,
              "The 24.6 s file is one continuous grinding rumble (-9..-15 dB) with no isolated impacts; 7.7 s is the clearest " +
              "onset (quiet -26..-30 dB dip at 7.5-7.7 s, then a -9 dB attack). Phase 3: 4.2 s so the grind lasts the real " +
              "4 s FloatingIslandMotion move; the 1.2 s fade follows its smoothstep ease into the settle.", 2, .25f),
            S(SfxId.PortalStone, "SRC_stone", .15f, 1.15f, .01f, .3f, SfxCategory.Gameplay,
              "Opening attack of the file (-41 dB -> -11 dB at 0.2 s); 1 s keeps rapid successive portal stones separate.", 3, .12f),
            S(SfxId.JumpTrail, "SRC_Jump_trail", .15f, 1.8f, .005f, .5f, SfxCategory.Gameplay,
              "8 s file = 0.2-0.9 s burst, decay to -60 dB by 1.5 s, then 6.5 s of digital silence. Kept 0.15-1.8 s; one per 0.8 s leap.", 1, .3f),
            S(SfxId.PlatformAppear, "SRC_platform_appearAndCarrot_harvest", 0f, .6f, .002f, .3f, SfxCategory.Gameplay,
              "Short pluck (main energy in the first 0.1 s); 0.6 s with faded tail.", 2, .12f),
            S(SfxId.CarrotHarvest, "SRC_platform_appearAndCarrot_harvest", 0f, .6f, .002f, .3f, SfxCategory.Gameplay,
              "Same processed segment as PlatformAppear (one shared source); separate entry for separate limits.", 2, .15f),
            S(SfxId.FragmentCollected, "SRC_Fragment_collected", .06f, 1.6f, .005f, .5f, SfxCategory.Reward, "Lead silence removed; body ends ~0.54 s, shimmer tail to 1.6 s.", 1, 1f),
            S(SfxId.RuinComplete, "SRC_every_ruin_complete", 0f, 2.6f, .002f, .8f, SfxCategory.Reward,
              "5 s file: 0-0.5 s fanfare hit, reverb to -60 dB at ~2 s, silence after. Kept 2.6 s.", 1, 2f),
            S(SfxId.StaffActivation, "SRC_Staff_activation", .05f, 2.8f, .005f, .6f, SfxCategory.Gameplay, "Body to ~2.2 s; faded at 2.8 s.", 1, .5f),
            S(SfxId.CrystalAwakening, "SRC_Crystal_awakening", .22f, 2.6f, .01f, .5f, SfxCategory.Gameplay, "0.26 s lead silence removed; body to 2.2 s.", 2, .3f),
            S(SfxId.CrystalEnergy, "SRC_Crystal_energy", .03f, 1.5f, .005f, .4f, SfxCategory.Cinematic, "Quiet 24 kHz source (peak 0.18): normalised; body ends ~0.86 s.", 1, .6f),
            S(SfxId.RestoreLibrary, "SRC_Restore", 156f, 172f, 1.0f, 2.5f, SfxCategory.Cinematic,
              "The 422 s file is a piece in two passes: quiet intro, build from ~34 s, climax ~164-280 s, break at 280 s, " +
              "then a repeat. 156-172 s = 8 s of rising build into the climax onset at 164 s, timed so the climax meets the " +
              "books' departure (7.4-9.2 s) of the 17 s Library Restoration.", 1, 2f, true, true),
            S(SfxId.RestoreShort, "SRC_Restore", 164f, 171f, .4f, 2.0f, SfxCategory.Cinematic,
              "7 s from the climax onset (164 s) for the restored Final Portal and the Ancient Tree's golden transformation (4.2 s + holds).", 1, 2f, true, true),
            S(SfxId.BookFly, "SRC_Bookfly", .12f, 2.50f, .005f, .3f, SfxCategory.Cinematic,
              "2.83 s owner clip: 0-0.12 s is silent decoder padding (trimmed so the swell starts with the first book's lift); " +
              "the tail is below -90 dB from 2.45 s (a -71 dB MP3 artefact at 2.65-2.83 s is cut). Once per Library Restoration.", 1, 1f),
            S(SfxId.BookOnShelf, "SRC_BookOnShelf", .01f, .72f, .003f, .15f, SfxCategory.Cinematic,
              "0.72 s owner clip: 10 ms leading padding trimmed (attack at ~20 ms), decays to -64 dB by the end; short fade " +
              "avoids a click at the cut. Quiet source (peak -17.9 dB) normalised like the rest; level set by the entry gain. " +
              "Once per frame of real shelf arrivals; 0.45 s interval and 2 voices limit the 12-book run to a light rhythm.", 2, .45f),
        };

        public static readonly Def[] Ambience =
        {
            new Def { ambience = AmbienceCue.Forest, source = "SRC_forest_ambience", output = "AMB_Forest_Loop", start = .1f, end = 25.7f, loopCrossfade = 2.5f,
                      why = "Very quiet 24 kHz bed (-40.7 dB RMS): full length, 2.5 s equal-power loop crossfade, normalised." },
            new Def { ambience = AmbienceCue.Wind, source = "SRC_gentle_wind", output = "AMB_Wind_Loop", start = .2f, end = 27.4f, loopCrossfade = 2.5f,
                      why = "Steady wind (-32.9 dB RMS): full length, 2.5 s equal-power loop crossfade, normalised." },
        };

        /// <summary>Processes every definition whose WAV is missing (or all with force). Returns a report line per clip.</summary>
        public static string ProcessAll(bool force)
        {
            var log = new StringBuilder();
            foreach (var d in Sfx) Process(d, SfxFolder, force, log);
            foreach (var d in Ambience) Process(d, AmbienceFolder, force, log);
            AssetDatabase.Refresh();
            foreach (var d in Sfx) ApplyImport(SfxFolder + "/" + d.output + ".wav", d.sustained);
            foreach (var d in Ambience) ApplyImport(AmbienceFolder + "/" + d.output + ".wav", true);
            return log.ToString();
        }

        public static string OutputPath(Def d) => (d.ambience != AmbienceCue.None ? AmbienceFolder : SfxFolder) + "/" + d.output + ".wav";

        static void Process(Def d, string folder, bool force, StringBuilder log)
        {
            string outPath = folder + "/" + d.output + ".wav";
            if (!force && File.Exists(outPath)) return;
            string srcPath = folder + "/Source/" + d.source + ".mp3";
            var importer = AssetImporter.GetAtPath(srcPath) as AudioImporter;
            if (importer == null) { log.AppendLine("MISSING " + srcPath); return; }
            var settings = importer.defaultSampleSettings;
            if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
            { settings.loadType = AudioClipLoadType.DecompressOnLoad; importer.defaultSampleSettings = settings; importer.SaveAndReimport(); }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(srcPath);
            clip.LoadAudioData();
            int ch = clip.channels, hz = clip.frequency;
            var src = new float[clip.samples * ch];
            if (!clip.GetData(src, 0)) { log.AppendLine("DECODE FAILED " + srcPath); return; }

            int a = Mathf.Clamp(Mathf.RoundToInt(d.start * hz), 0, clip.samples - 1);
            int b = Mathf.Clamp(Mathf.RoundToInt(d.end * hz), a + 1, clip.samples);
            int frames = b - a;
            float[] dst;
            if (d.loopCrossfade > 0f)
            {
                // Seamless loop: output = segment[x..n); its last x frames are blended (equal power) with segment[0..x),
                // so the end flows straight back into frame 0 of the output (= segment[x]).
                int x = Mathf.Min(Mathf.RoundToInt(d.loopCrossfade * hz), frames / 3);
                int outFrames = frames - x;
                dst = new float[outFrames * ch];
                for (int f = 0; f < outFrames; f++)
                    for (int c = 0; c < ch; c++)
                    {
                        float v = src[(a + x + f) * ch + c];
                        int k = f - (outFrames - x);
                        if (k >= 0)
                        {
                            float t = (k + .5f) / x;
                            v = v * Mathf.Cos(t * Mathf.PI * .5f) + src[(a + k) * ch + c] * Mathf.Sin(t * Mathf.PI * .5f);
                        }
                        dst[f * ch + c] = v;
                    }
            }
            else
            {
                dst = new float[frames * ch];
                Array.Copy(src, a * ch, dst, 0, frames * ch);
                int fi = Mathf.Max(1, Mathf.RoundToInt(d.fadeIn * hz)), fo = Mathf.Max(1, Mathf.RoundToInt(d.fadeOut * hz));
                for (int f = 0; f < frames; f++)
                {
                    float g = 1f;
                    if (f < fi) g *= Mathf.Sin((f + .5f) / fi * Mathf.PI * .5f);
                    int r = frames - 1 - f;
                    if (r < fo) g *= Mathf.Sin((r + .5f) / fo * Mathf.PI * .5f);
                    for (int c = 0; c < ch; c++) dst[f * ch + c] *= g;
                }
            }
            float peak = 0f;
            foreach (var v in dst) { float av = Math.Abs(v); if (av > peak) peak = av; }
            float gain = peak > 1e-6f ? PeakTarget / peak : 1f;
            for (int i = 0; i < dst.Length; i++) dst[i] *= gain;
            WriteWav(outPath, dst, ch, hz);
            log.AppendLine($"{d.output}: {d.source} {d.start:F2}-{d.end:F2} s -> {dst.Length / ch / (float)hz:F2} s, peak gain {20f * Mathf.Log10(gain):+0.0;-0.0} dB");
        }

        static void ApplyImport(string path, bool longClip)
        {
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return;
            var s = importer.defaultSampleSettings;
            if (longClip) { s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = .7f; }
            else { s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.ADPCM; }
            s.preloadAudioData = true;
            importer.defaultSampleSettings = s;
            importer.loadInBackground = longClip;
            importer.SaveAndReimport();
        }

        /// <summary>Active-segment RMS (dBFS): mean energy of 10 ms windows within 30 dB of the loudest window.</summary>
        public static float ActiveRmsDb(AudioClip clip)
        {
            // Read the processed 16-bit WAV written above (works for every import setting, unlike GetData).
            string path = clip != null ? AssetDatabase.GetAssetPath(clip) : null;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".wav") || !File.Exists(path)) return float.NaN;
            byte[] bytes = File.ReadAllBytes(path);
            int channels = BitConverter.ToInt16(bytes, 22), hz = BitConverter.ToInt32(bytes, 24);
            var data = new float[(bytes.Length - 44) / 2];
            for (int i = 0; i < data.Length; i++) data[i] = BitConverter.ToInt16(bytes, 44 + i * 2) / 32768f;
            int win = Mathf.Max(1, hz / 100) * channels, n = data.Length / win;
            if (n == 0) return float.NaN;
            var e = new double[n]; double max = 0;
            for (int w = 0; w < n; w++) { double s = 0; for (int j = w * win; j < (w + 1) * win; j++) s += data[j] * data[j]; e[w] = s / win; if (e[w] > max) max = e[w]; }
            double floor = max * .001, sum = 0; int cnt = 0;
            foreach (var x in e) if (x >= floor) { sum += x; cnt++; }
            return (float)(10.0 * Math.Log10(sum / Math.Max(1, cnt) + 1e-12));
        }

        static void WriteWav(string path, float[] samples, int channels, int hz)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = samples.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)channels);
                w.Write(hz); w.Write(hz * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var v in samples) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
            }
        }
    }
}
