using System;
using System.Collections;
using System.Collections.Generic;
using Fyp.Development.EnvironmentV2.Production;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Fyp.Development.Recursion
{
    /// <summary>Ruin III Phase C: plays the validated awakenMagic(5) trace on the five ritual crystals.
    /// Every visible change comes from Ruin03TracePlayback stepping through the real trace from Ruin03SpellLanguage;
    /// nothing here is a hard-coded sequence. Optional content: it never touches fragments or main-story progression.
    /// Completion (Completed / SimulationCompleted) is separate from a successful cast and is raised once per session.</summary>
    public sealed class Ruin03CrystalSimulation : MonoBehaviour
    {
        [Header("World")]
        [Tooltip("R3_Crystal_1..5 in order.")] public Transform[] crystals = new Transform[5];
        public Transform simulationCamera;
        public Transform platformCentre;
        public MagicMomentEffects effects;
        [Tooltip("Phase 2: Library Restoration cinematic played after a completed awakening, before control returns (once per playthrough).")]
        public Ruin03LibraryRestoration restoration;

        [Header("Player")]
        public Transform player;
        public PlayerMovement movement;
        public CwpThirdPersonCamera follow;
        public Camera cam;

        [Header("Overlay")]
        public GameObject overlay;
        public TMP_Text phaseText, actionText, counterText, footerText, completionText, stackEmptyText;
        public Image phaseAccent;
        [Tooltip("Stack slots from the bottom of the stack upward.")] public Image[] stackFrames;
        public TMP_Text[] stackLabels;
        public GameObject[] topTags;
        public Image[] crystalPips;
        public GameObject completionCard;
        public Button pauseButton;
        public TMP_Text pauseLabel;

        [Header("Look")]
        public Color awakenedColor = new Color(1f, .78f, .28f, 1f);
        [Range(0f, 3f)] public float emissionIntensity = .6f;   // above ~1 the bloom washes gold out to white
        public Color dormantPip = new Color(.55f, .53f, .5f, 1f);
        [Range(0, 60)] public int awakenParticles = 26;

        [Header("Timing (seconds, unscaled)")]
        public float cameraIn = 1.6f;
        public float firstEventDelay = .6f;
        public float callStep = .9f;
        public float baseCasePause = 1.8f;
        public float awakenStep = 1.6f;
        public float awakenGlow = .8f;
        public float returnStep = .7f;
        public float completionHold = 2.8f;
        public float cameraOut = 1.4f;

        public bool IsPlaying { get; private set; }
        public bool Paused { get; private set; }
        /// <summary>True once the complete valid trace has played to the end this session (Phase D reads this).</summary>
        public bool Completed { get; private set; }
        public Ruin03TracePlayback Playback { get; private set; }
        /// <summary>Raised exactly once per session, when the first full simulation finishes (for Phase D).</summary>
        public event Action SimulationCompleted;

        // saved state
        bool moveBefore, followBefore, allowBefore, visibleBefore;
        CursorLockMode lockBefore;
        Vector3 camPos; Quaternion camRot; float camFov;
        readonly List<Renderer> hiddenPlayer = new List<Renderer>();
        Coroutine routine;

        sealed class CrystalLook
        {
            public Renderer[] renderers; public Material[][] shared; public Material[][] runtime;
            public Transform pop; public Vector3 popScale; public Color[][] baseColors; public float glow;
        }
        CrystalLook[] looks;

        static readonly Color CallingAccent = new Color(.43f, .56f, .71f), BaseAccent = new Color(.78f, .63f, .36f), ReturnAccent = new Color(.37f, .55f, .29f);

        void Start()
        {
            if (overlay != null) overlay.SetActive(false);
            if (pauseButton != null) pauseButton.onClick.AddListener(TogglePause);
            CacheLooks();
        }

        void OnDisable() { if (IsPlaying) Stop(); }

        void OnDestroy()
        {
            if (pauseButton != null) pauseButton.onClick.RemoveListener(TogglePause);
            if (looks != null) foreach (var l in looks) ReleaseRuntime(l);
        }

        // ------------------------------------------------------------------ public API
        /// <summary>Starts playback of a validated trace. Returns false (and changes nothing) when busy or the trace is not a
        /// complete, consistent awakenMagic(5) run.</summary>
        public bool Play(IList<SpellTraceEvent> trace)
        {
            if (IsPlaying || !isActiveAndEnabled || trace == null || !IsPlayable(trace)) return false;
            CacheLooks();
            Playback = new Ruin03TracePlayback(trace);
            TakeControl();
            for (int i = 0; i < looks.Length; i++) SetGlow(i, 0f);   // replay starts dormant; Stop() restores the completed look
            ResetOverlay();
            IsPlaying = true; Paused = false;
            routine = StartCoroutine(Run());
            return true;
        }

        /// <summary>Dry run: the trace must play consistently to Complete.</summary>
        public static bool IsPlayable(IList<SpellTraceEvent> trace)
        {
            if (trace == null || trace.Count == 0) return false;
            var p = new Ruin03TracePlayback(trace);
            while (!p.Finished && p.Consistent) p.Step();
            return p.Consistent && p.Phase == SimulationPhase.Complete;
        }

        public void TogglePause()
        {
            if (!IsPlaying || Playback == null || Playback.Finished) return;
            Paused = !Paused;
            if (pauseLabel != null) pauseLabel.text = Paused ? "Resume [P]" : "Pause [P]";
            if (footerText != null) footerText.text = Paused ? "Paused" : "P pause  |  Esc stop";
        }

        /// <summary>Stops playback at once and gives control back. A stopped run never completes; crystals return to the
        /// session's legitimate state (gold only if a full simulation already completed).</summary>
        public void Stop()
        {
            if (!IsPlaying) return;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            for (int i = 0; i < looks.Length; i++) SetGlow(i, Completed ? 1f : 0f);
            ReleaseControl(true);
        }

        // ------------------------------------------------------------------ playback
        IEnumerator Run()
        {
            if (simulationCamera != null) yield return Blend(simulationCamera.position, simulationCamera.rotation, camFov, cameraIn);
            yield return Wait(firstEventDelay);
            while (!Playback.Finished)
            {
                var e = Playback.Step();
                Present(e);
                if (e.Kind == SpellTraceKind.Awaken)
                {
                    int i = e.Crystal - 1;
                    Burst(i);
                    // Same sound, rising pitch by actual awakening order (new playback per run = reset on restart).
                    Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.CrystalAwakening, AwakeningPitch(Playback.Awakened.Count - 1));
                    for (float t = 0f; t < awakenGlow;) { if (!Paused) { t += Time.unscaledDeltaTime; SetGlow(i, Mathf.SmoothStep(0f, 1f, t / awakenGlow)); Pop(i, t / awakenGlow); } yield return null; }
                    SetGlow(i, 1f); Pop(i, 1f);
                    yield return Wait(Mathf.Max(0f, awakenStep - awakenGlow));
                }
                else yield return Wait(Duration(e));
            }
            if (!Playback.Consistent)   // defensive: IsPlayable() already rejects such traces
            {
                if (actionText != null) actionText.text = "The spell faltered (" + Playback.Problem + ").";
                yield return Wait(1.5f);
                Stop(); yield break;
            }
            Complete();
            yield return Closing();
        }

        /// <summary>After a completed awakening: hold, the Library Restoration cinematic (first time only), then hand back.</summary>
        IEnumerator Closing()
        {
            yield return Wait(completionHold);
            if (Completed && restoration != null && restoration.CanPlay)
            {
                if (overlay != null) overlay.SetActive(false);
                yield return restoration.Play();
            }
            yield return Blend(camPos, camRot, camFov, cameraOut);
            routine = null;
            ReleaseControl(false);
        }

        static readonly float[] AwakeningPitches = { 1f, 1.122f, 1.26f, 1.498f, 1.682f };
        static float AwakeningPitch(int order) => AwakeningPitches[Mathf.Clamp(order, 0, AwakeningPitches.Length - 1)];

        float Duration(SpellTraceEvent e) =>
            e.Kind == SpellTraceKind.Call ? callStep : e.Kind == SpellTraceKind.BaseCase ? baseCasePause : e.Kind == SpellTraceKind.Return ? returnStep : awakenStep;

        IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds;) { if (!Paused) t += Time.unscaledDeltaTime; yield return null; }
        }

        void Complete()
        {
            bool ok = Playback.Stack.Count == 0 && Playback.Awakened.Count == Ruin03TracePlayback.CrystalCount;
            if (!ok) return;
            if (phaseText != null) phaseText.text = Ruin03TracePlayback.PhaseLabel(SimulationPhase.Complete);
            if (phaseAccent != null) phaseAccent.color = BaseAccent;
            if (actionText != null) actionText.text = "Call stack empty  |  5 of 5 crystals awake";
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.CrystalEnergy);   // collective release
            if (completionCard != null) completionCard.SetActive(true);
            if (completionText != null) completionText.text = "The ancient crystals are awake!\n<size=80%>Every call returned in order, and the call stack is empty.</size>";
            if (pauseButton != null) pauseButton.interactable = false;
            if (footerText != null) footerText.text = "Esc skip";
            if (effects != null)
            {
                foreach (var c in crystals) if (c != null) effects.Emit(Centre(c), awakenedColor, 18, 1.4f, .4f);
                if (platformCentre != null) effects.Emit(platformCentre.position + Vector3.up * .6f, awakenedColor, 70, 2.6f, 1.2f);
            }
            if (!Completed)
            {
                Completed = true;
                try { SimulationCompleted?.Invoke(); } catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        // ------------------------------------------------------------------ presentation
        void ResetOverlay()
        {
            if (overlay != null) overlay.SetActive(true);
            if (completionCard != null) completionCard.SetActive(false);
            if (pauseButton != null) pauseButton.interactable = true;
            if (pauseLabel != null) pauseLabel.text = "Pause [P]";
            if (footerText != null) footerText.text = "P pause  |  Esc stop";
            if (phaseText != null) phaseText.text = Ruin03TracePlayback.PhaseLabel(SimulationPhase.Ready);
            if (phaseAccent != null) phaseAccent.color = BaseAccent;
            if (actionText != null) actionText.text = "awakenMagic(5)";
            RefreshStack(); RefreshCounter();
        }

        void Present(SpellTraceEvent e)
        {
            var phase = Playback.Phase;
            if (phaseText != null) phaseText.text = Ruin03TracePlayback.PhaseLabel(phase);
            if (phaseAccent != null) phaseAccent.color = phase == SimulationPhase.Calling ? CallingAccent : phase == SimulationPhase.Returning ? ReturnAccent : BaseAccent;
            if (actionText != null) actionText.text = Ruin03TracePlayback.Describe(e);
            RefreshStack(); RefreshCounter();
        }

        void RefreshStack()
        {
            var stack = Playback != null ? Playback.Stack : (IReadOnlyList<int>)Array.Empty<int>();
            int slots = stackFrames != null ? stackFrames.Length : 0;
            int first = Mathf.Max(0, stack.Count - slots);   // if ever deeper than the slots, show the top frames
            for (int s = 0; s < slots; s++)
            {
                int i = first + s; bool used = i < stack.Count, top = used && i == stack.Count - 1;
                if (stackFrames[s] != null) { stackFrames[s].gameObject.SetActive(used); stackFrames[s].color = top ? new Color(1f, .91f, .66f) : Color.white; }
                if (stackLabels != null && s < stackLabels.Length && stackLabels[s] != null) { stackLabels[s].text = used ? $"awakenMagic({stack[i]})" : ""; stackLabels[s].fontStyle = top ? FontStyles.Bold : FontStyles.Normal; }
                if (topTags != null && s < topTags.Length && topTags[s] != null) topTags[s].SetActive(top);
            }
            if (stackEmptyText != null) stackEmptyText.gameObject.SetActive(stack.Count == 0);
        }

        void RefreshCounter()
        {
            int n = Playback != null ? Playback.Awakened.Count : 0;
            if (counterText != null) counterText.text = $"{n} / {Ruin03TracePlayback.CrystalCount}";
            if (crystalPips != null)
                for (int i = 0; i < crystalPips.Length; i++)
                    if (crystalPips[i] != null) crystalPips[i].color = Playback != null && Playback.IsAwake(i + 1) ? awakenedColor : dormantPip;
        }

        void Burst(int i) { if (effects != null && i >= 0 && i < crystals.Length && crystals[i] != null) effects.Emit(Centre(crystals[i]), awakenedColor, awakenParticles, 2.2f, .35f); }

        static Vector3 Centre(Transform t) { var r = t.GetComponentInChildren<Renderer>(); return r != null ? r.bounds.center : t.position; }

        // ------------------------------------------------------------------ crystal look (runtime material copies only)
        void CacheLooks()
        {
            if (looks != null && looks.Length == crystals.Length) return;
            looks = new CrystalLook[crystals.Length];
            for (int i = 0; i < crystals.Length; i++)
            {
                var l = new CrystalLook();
                l.renderers = crystals[i] != null ? crystals[i].GetComponentsInChildren<Renderer>(true) : new Renderer[0];
                l.shared = new Material[l.renderers.Length][]; l.runtime = new Material[l.renderers.Length][]; l.baseColors = new Color[l.renderers.Length][];
                for (int r = 0; r < l.renderers.Length; r++) l.shared[r] = l.renderers[r].sharedMaterials;
                l.pop = l.renderers.Length > 0 ? l.renderers[0].transform : null;
                if (l.pop != null) l.popScale = l.pop.localScale;
                looks[i] = l;
            }
        }

        void SetGlow(int i, float g)
        {
            if (looks == null || i < 0 || i >= looks.Length) return;
            var l = looks[i]; l.glow = g;
            if (g <= 0f) { ReleaseRuntime(l); return; }
            for (int r = 0; r < l.renderers.Length; r++)
            {
                if (l.renderers[r] == null) continue;
                if (l.runtime[r] == null)
                {
                    var src = l.shared[r]; var copies = new Material[src.Length]; l.baseColors[r] = new Color[src.Length];
                    for (int m = 0; m < src.Length; m++)
                    {
                        copies[m] = src[m] != null ? new Material(src[m]) { name = src[m].name + " (R3 awakened)" } : null;
                        l.baseColors[r][m] = copies[m] != null && copies[m].HasProperty("_BaseColor") ? copies[m].GetColor("_BaseColor") : Color.white;
                        if (copies[m] != null) copies[m].EnableKeyword("_EMISSION");
                    }
                    l.runtime[r] = copies; l.renderers[r].sharedMaterials = copies;
                }
                for (int m = 0; m < l.runtime[r].Length; m++)
                {
                    var mat = l.runtime[r][m]; if (mat == null) continue;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.Lerp(l.baseColors[r][m], awakenedColor, g));
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", awakenedColor * (emissionIntensity * g));
                }
            }
        }

        void ReleaseRuntime(CrystalLook l)
        {
            for (int r = 0; r < l.renderers.Length; r++)
            {
                if (l.runtime[r] == null) continue;
                if (l.renderers[r] != null) l.renderers[r].sharedMaterials = l.shared[r];
                foreach (var m in l.runtime[r]) if (m != null) Destroy(m);
                l.runtime[r] = null;
            }
            if (l.pop != null) l.pop.localScale = l.popScale;
        }

        void Pop(int i, float t)
        {
            var l = looks[i]; if (l.pop == null) return;
            l.pop.localScale = l.popScale * (1f + .14f * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI));
        }

        // ------------------------------------------------------------------ control hand-off
        void TakeControl()
        {
            moveBefore = movement != null && movement.enabled;
            followBefore = follow != null && follow.enabled;
            allowBefore = CursorManager.allowCursorLock; visibleBefore = Cursor.visible; lockBefore = Cursor.lockState;
            if (movement != null) movement.enabled = false;
            if (follow != null) follow.enabled = false;
            if (cam != null) { camPos = cam.transform.position; camRot = cam.transform.rotation; camFov = cam.fieldOfView; }
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            hiddenPlayer.Clear();
            if (player != null) foreach (var r in player.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hiddenPlayer.Add(r); }
        }

        void ReleaseControl(bool snapCamera)
        {
            // A completed awakening always leaves the library restored, even when its cinematic was skipped or cut short.
            if (Completed && restoration != null) restoration.CompleteImmediately();
            IsPlaying = false; Paused = false;
            if (overlay != null) overlay.SetActive(false);
            if (cam != null && snapCamera) { cam.transform.SetPositionAndRotation(camPos, camRot); }
            if (cam != null) cam.fieldOfView = camFov;
            foreach (var r in hiddenPlayer) if (r != null) r.enabled = true;
            hiddenPlayer.Clear();
            if (follow != null) { follow.enabled = followBefore; if (follow.enabled) follow.SnapToTarget(); }
            if (movement != null) movement.enabled = moveBefore;
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            CursorManager.allowCursorLock = allowBefore;
            Cursor.visible = visibleBefore; Cursor.lockState = lockBefore;
        }

        IEnumerator Blend(Vector3 position, Quaternion rotation, float fov, float seconds)
        {
            if (cam == null) yield break;
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; float f0 = cam.fieldOfView;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(.01f, seconds))
            {
                float e = t * t * (3f - 2f * t);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, position, e), Quaternion.Slerp(r0, rotation, e));
                cam.fieldOfView = Mathf.Lerp(f0, fov, e);
                yield return null;
            }
            cam.transform.SetPositionAndRotation(position, rotation); cam.fieldOfView = fov;
        }

        void Update()
        {
            if (!IsPlaying) return;
            var kb = Keyboard.current; if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                // After completion, Esc skips the hold / restoration cinematic (the library lands restored); otherwise it stops.
                if (Playback != null && Playback.Phase == SimulationPhase.Complete) { if (routine != null) StopCoroutine(routine); routine = null; ReleaseControl(true); }
                else Stop();
                return;
            }
            if (kb.pKey.wasPressedThisFrame) TogglePause();
        }

#if UNITY_EDITOR
        /// <summary>Editor test helper: applies every remaining trace event instantly (same playback model), completes, then plays
        /// the closing hold and Library Restoration before restoring control. Returns false if not playing.</summary>
        public bool DeveloperFastForward()
        {
            if (!IsPlaying) return false;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            while (!Playback.Finished) { var e = Playback.Step(); Present(e); if (e.Kind == SpellTraceKind.Awaken) SetGlow(e.Crystal - 1, 1f); }
            if (!Playback.Consistent) { ReleaseControl(true); return false; }
            Complete();
            routine = StartCoroutine(Closing());   // still plays the hold and the Library Restoration cinematic
            return true;
        }

        /// <summary>Editor preview helper: jumps the camera to the simulation view and applies the first `events` events,
        /// then pauses (used for framing screenshots).</summary>
        public void DeveloperSeek(int events)
        {
            if (!IsPlaying) return;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            if (cam != null && simulationCamera != null) cam.transform.SetPositionAndRotation(simulationCamera.position, simulationCamera.rotation);
            while (!Playback.Finished && Playback.Index < events) { var e = Playback.Step(); Present(e); if (e.Kind == SpellTraceKind.Awaken) SetGlow(e.Crystal - 1, 1f); }
            Paused = true;
            if (pauseLabel != null) pauseLabel.text = "Resume [P]";
            routine = StartCoroutine(ResumeFromSeek());
        }

        IEnumerator ResumeFromSeek()
        {
            while (!Playback.Finished) { var e = Playback.Step(); Present(e); if (e.Kind == SpellTraceKind.Awaken) { Burst(e.Crystal - 1); SetGlow(e.Crystal - 1, 1f); } yield return Wait(Duration(e)); }
            Complete(); yield return Closing();
        }
#endif
    }
}
