using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Fyp.Development.Progress
{
    /// <summary>
    /// Final Portal restoration cinematic and ending story (presentation and completion state only).
    ///
    /// Starts only through FinalPortalInteraction when the tracker holds Ruin01 AND Ruin02. It locks
    /// player control, keeps shared prompts hidden (the overlay is a registered modal panel), shows the
    /// gold Fragment of Calling and the blue Fragment of Returning flying into the portal, calls the
    /// existing PortalRestorationController.RestoreMagic() (once-only arch swap and ruin glow), narrates,
    /// then shows the ending panel and marks the main story completed. Ruin03 is never required.
    /// "Continue Exploring" restores control in the Main Hub; the portal stays restored.
    /// If presentation references are missing, restoration and completion still happen.
    /// </summary>
    public sealed class FinalPortalSequence : MonoBehaviour
    {
        public enum State { Idle, Playing, Ending, Completed }

        [Header("Existing systems")]
        public PortalRestorationController restoration;
        public Transform player;
        public MonoBehaviour playerMovement;
        public MonoBehaviour cameraFollow;
        public Camera sequenceCamera;
        [Tooltip("Centre of the portal arch (fragments fly here; the camera looks here).")]
        public Transform portalFocus;

        [Header("Fragments (shown only during the sequence)")]
        public Mesh fragmentMesh;
        public Material callingMaterial, returningMaterial;
        public Color callingLight = new Color(1f, .72f, .25f), returningLight = new Color(.3f, .6f, 1f);
        public GameObject callingTrail, returningTrail, callingImpact, returningImpact, restoredAura;

        [Header("V03 reconstruction (optional)")]
        [Tooltip("Floating stones of the V03 Broken Portal. When set, they rebuild the arch (lower stones with Calling, " +
                 "upper stones with Returning, then the keystone and crown) and the controller's model swap waits for it.")]
        public PortalReconstruction reconstruction;
        [Min(.2f)] public float stoneSeconds = 1.8f;
        [Min(0f)] public float stoneStagger = .35f;
        [Min(.2f)] public float crownSeconds = 1.6f;
        [Min(0f)] public float crownStagger = .45f;
        [Range(0f, 1f)] public float stoneImpactVolume = .35f;
        [Range(.05f, 1f)] public float stoneImpactScale = .5f;
        [Tooltip("Camera margin around the floating stones (1 = tight).")]
        [Min(1f)] public float framingMargin = 1.12f;

        [Header("Audio (optional)")]
        public AudioSource audioSource;
        public AudioClip arrivalClip, endingMusic;
        [Range(0f, 1f)] public float musicVolume = .45f;
        [Tooltip("Audio Phase 2: the unified FypAudioManager plays BGM_Ruin2_Tidewell for the reconstruction and ending. " +
                 "Enable only to restore the legacy endingMusic (Guitar-Gentle) playback; the asset stays assigned.")]
        public bool playLegacyEndingMusic;

        [Header("UI")]
        [Tooltip("Root overlay; registered in InteractionHintManager.modalPanels so prompts stay hidden.")]
        public GameObject overlay;
        public CanvasGroup narrationGroup;
        public TMP_Text narrationText;
        public CanvasGroup endingGroup;
        public TMP_Text endingTitle, endingBody, endingFooter;
        public Button continueButton;

        [Header("Story text")]
        public string callingLine = "<color=#FFC44D>Calling</color> restored.";
        public string returningLine = "<color=#7FB2FF>Returning</color> restored.";
        public string flowLine = "Recursive Magic flows once more.";
        public string title = "Recursive Magic Restored";
        [TextArea(6, 12)]
        public string story =
            "By restoring the <b>Fragment of Calling</b> and the <b>Fragment of Returning</b>, you have repaired the flow of Recursive Magic.\n\n" +
            "Every spell in this world can once again begin, continue, and return as it was meant to.\n\n" +
            "The Broken Portal is no longer a ruin. It is the heart of a restored world.\n\n" +
            "Your journey was never only about fixing magic. It was about understanding how each recursive step connects to the next, and why every call must eventually return.\n\n" +
            "Balance has been restored. The world is whole again.";
        public string footer = "Main story complete. The world is yours to explore.";

        public State Current { get; private set; } = State.Idle;
        public bool IsBusy => Current == State.Playing || Current == State.Ending;
        public bool HasCompleted => restoration != null && restoration.fragmentProgress != null && restoration.fragmentProgress.IsMainStoryCompleted;
        public float LastSequenceSeconds { get; private set; }
        public event Action Finished;
        /// <summary>Optional hook run after the restoration and before the completion screen (main storyline).</summary>
        [NonSerialized] public Func<IEnumerator> beforeEnding;
        /// <summary>Presentation hook (Visual Polish V3): raised once at the restored-portal moment, with the portal focus.</summary>
        [NonSerialized] public Action<Vector3> portalRestored;

        readonly List<Behaviour> suspended = new List<Behaviour>();
        readonly List<GameObject> spawned = new List<GameObject>();
        bool movementBefore, cameraFollowBefore, controlLocked, uiOpen;
        Vector3 cameraPosition; Quaternion cameraRotation; float cameraFov;
        Coroutine routine;

        void Awake()
        {
            if (overlay != null) overlay.SetActive(false);
            if (continueButton != null) continueButton.onClick.AddListener(Continue);
        }

        void OnDestroy() { if (continueButton != null) continueButton.onClick.RemoveListener(Continue); }

        /// <summary>Plays the restoration once. Returns false if it cannot start (missing fragments, already done).</summary>
        public bool Begin()
        {
            var progress = restoration != null ? restoration.fragmentProgress : null;
            if (IsBusy || progress == null || !progress.HasFinalPortalFragments || restoration.HasStartedRestoration) return false;
            routine = StartCoroutine(Play());
            return true;
        }

        /// <summary>After completion: show the ending story again without replaying the restoration.</summary>
        public bool Revisit()
        {
            if (IsBusy || !HasCompleted) return false;
            LockControl();
            ShowOverlay();
            routine = StartCoroutine(ShowEnding(false));
            return true;
        }

        IEnumerator Play()
        {
            Current = State.Playing;
            float started = Time.unscaledTime;
            LockControl();
            ShowOverlay();
            // The dormant levitation slows to a stop; each stone keeps its current animated pose.
            if (reconstruction != null) reconstruction.BeginSettle(.6f);

            Vector3 focus = portalFocus != null ? portalFocus.position : restoration.transform.position + Vector3.up * 6f;
            // Fixed cinematic shot from the portal's front (the Main Hub side: RestorationFocus faces into the arch,
            // so its back vector points out of the front), independent of where the player stands or looks.
            Vector3 toViewer = portalFocus != null ? -portalFocus.forward : player != null ? player.position - focus : -Vector3.forward;
            toViewer.y = 0f;
            toViewer = toViewer.sqrMagnitude < .01f ? Vector3.back : toViewer.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, toViewer).normalized;
            Vector3 shotPosition = focus + toViewer * 16f + Vector3.up * 1.5f;
            Quaternion shotRotation = Quaternion.LookRotation(focus + Vector3.down * .5f - shotPosition);
            // V03: the floating stones reach higher and wider than the arch, so frame all of them.
            if (reconstruction != null) FrameReconstruction(toViewer, side, out shotPosition, out shotRotation);

            // 0-1.6 s: glide to the portal shot while both fragments rise from the player.
            // Fragments rise from the player, or from the front of the arch when the player stands behind it (stays in shot).
            bool playerInFront = player != null && Vector3.Dot(player.position - focus, toViewer) > 0f;
            Vector3 origin = (playerInFront ? player.position : focus + toViewer * 6f) + Vector3.up * 1.6f;
            Vector3 callingHover = focus + toViewer * 6f + side * 3.2f + Vector3.down * 2f;
            Vector3 returningHover = focus + toViewer * 6f - side * 3.2f + Vector3.down * 2f;
            var calling = SpawnFragment("CallingFragment", callingMaterial, callingLight, callingTrail, origin);
            var returning = SpawnFragment("ReturningFragment", returningMaterial, returningLight, returningTrail, origin);
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.CrystalEnergy);   // fragment energy gathering
            yield return Animate(1.6f, t =>
            {
                MoveCamera(shotPosition, shotRotation, Smooth(t));
                float e = Smooth(t);
                if (calling != null) { calling.transform.position = Vector3.Lerp(origin, callingHover, e); calling.transform.localScale = Vector3.one * Mathf.Lerp(.1f, 1f, e); }
                if (returning != null) { returning.transform.position = Vector3.Lerp(origin, returningHover, e); returning.transform.localScale = Vector3.one * Mathf.Lerp(.1f, 1f, e); }
            });

            // ~1.6-3.5 s: Calling (gold) enters the portal while its line is shown.
            StartNarration(callingLine);
            // V03: as Calling activates, the lower arch stones begin to return.
            if (reconstruction != null) Track(reconstruction.ReconstructPhase(0, stoneSeconds, stoneStagger, StoneArrived));
            yield return Fly(calling, callingHover, focus, 1.6f, side);
            Arrive(calling, callingImpact, focus);
            yield return Wait(.3f);

            // ~3.5-5.7 s: Returning (blue) enters the portal. The existing controller starts the ruin glow
            // now and performs its once-only broken -> complete arch swap about 2.2 s later (V03: deferred
            // until the reconstruction below has finished).
            StartNarration(returningLine);
            restoration.RestoreMagic(reconstruction != null);
            if (reconstruction != null) Track(reconstruction.ReconstructPhase(1, stoneSeconds, stoneStagger, StoneArrived));
            yield return Fly(returning, returningHover, focus, 1.6f, -side);
            Arrive(returning, returningImpact, focus);

            if (reconstruction != null)
            {
                // The keystone and crown complete the arch while the small debris dissolves into it.
                yield return Wait(.3f);
                Track(reconstruction.DissolveDebris(2.2f));
                yield return reconstruction.ReconstructPhase(2, crownSeconds, crownStagger, StoneArrived);
                float giveUp = Time.unscaledTime + 6f;
                while (!reconstruction.AllRestored && Time.unscaledTime < giveUp) yield return null;
                if (!reconstruction.AllRestored) reconstruction.SnapRestored();
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.CrystalEnergy);   // portal activation
                yield return reconstruction.AwakenRunes(.8f);
                // Same root transform as the Restored Portal: the swap has no position jump or overlap.
                restoration.CompletePortalSwap();
            }

            float waitUntil = Time.unscaledTime + 4f;
            while (restoration.completePortal != null && !restoration.completePortal.activeInHierarchy && Time.unscaledTime < waitUntil)
                yield return null;

            // ~5.7-9 s: the restored portal; Recursive Magic is whole again. The gold and blue streams keep
            // circling inside the arch afterwards as the lasting "restored" state.
            portalRestored?.Invoke(focus);
            if (restoredAura != null) Keep(Instantiate(restoredAura, focus, Quaternion.identity));
            StartFlow(focus, side);
            if (callingImpact != null) Keep(Instantiate(callingImpact, focus + side * 1.2f, Quaternion.identity));
            if (returningImpact != null) Keep(Instantiate(returningImpact, focus - side * 1.2f, Quaternion.identity));
            Keep(MakeLight("RestoredPortalLight", focus, new Color(.75f, .8f, 1f), 6f, 16f));
            if (playLegacyEndingMusic && audioSource != null && endingMusic != null) { audioSource.clip = endingMusic; audioSource.loop = true; audioSource.volume = 0f; audioSource.Play(); }
            StartNarration(flowLine);
            yield return Animate(3f, t => { if (audioSource != null && audioSource.clip == endingMusic) audioSource.volume = musicVolume * .6f * t; });

            LastSequenceSeconds = Time.unscaledTime - started;
            // Optional story interlude (StoryDirector): reveal shot and the guardian's final dialogue.
            if (beforeEnding != null) { var interlude = beforeEnding(); if (interlude != null) yield return interlude; }
            yield return ShowEnding(true);
        }

        IEnumerator ShowEnding(bool completeStory)
        {
            Current = State.Ending;
            if (completeStory && restoration.fragmentProgress != null) restoration.fragmentProgress.MarkMainStoryCompleted();
            if (narrationGroup != null) narrationGroup.alpha = 0f;
            if (endingTitle != null) endingTitle.text = title;
            if (endingBody != null) endingBody.text = story;
            if (endingFooter != null) endingFooter.text = footer;
            if (endingGroup != null)
            {
                endingGroup.gameObject.SetActive(true);
                endingGroup.interactable = false; endingGroup.blocksRaycasts = true;
            }
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            uiOpen = true;
            if (playLegacyEndingMusic && audioSource != null && endingMusic != null && !audioSource.isPlaying) { audioSource.clip = endingMusic; audioSource.loop = true; audioSource.volume = 0f; audioSource.Play(); }
            yield return Animate(.8f, t =>
            {
                if (endingGroup != null) endingGroup.alpha = Smooth(t);
                if (audioSource != null && audioSource.clip == endingMusic) audioSource.volume = musicVolume * t;
            });
            if (endingGroup != null) endingGroup.interactable = true;
            if (continueButton != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(continueButton.gameObject);
            routine = null;
        }

        // -- lasting restored-portal flow --------------------------------------------------
        [Header("Restored portal flow")]
        [Min(.5f)] public float flowRadius = 2.3f;
        public float flowDegreesPerSecond = 70f;
        GameObject flow;
        Transform flowCalling, flowReturning;
        Vector3 flowSide;
        float flowAngle;
        public bool FlowActive => flow != null;

        void StartFlow(Vector3 centre, Vector3 side)
        {
            if (flow != null) return;
            flow = new GameObject("RecursiveMagicFlow");
            flow.transform.position = centre;
            flowSide = side;
            flowCalling = MakeStream("CallingStream", callingTrail, callingLight).transform;
            flowReturning = MakeStream("ReturningStream", returningTrail, returningLight).transform;
            PlaceFlow();
        }

        GameObject MakeStream(string name, GameObject trail, Color light)
        {
            var go = new GameObject(name);
            go.transform.SetParent(flow.transform, false);
            MakeLight("Glow", Vector3.zero, light, 2.5f, 6f).transform.SetParent(go.transform, false);
            if (trail != null)
            {
                var vfx = Instantiate(trail, go.transform);
                vfx.transform.localPosition = Vector3.zero;
                vfx.transform.localScale = Vector3.one * .8f;
                foreach (var mb in vfx.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
                foreach (var rb in vfx.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; }
                foreach (var c in vfx.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            }
            return go;
        }

        void PlaceFlow()
        {
            // Two streams half a turn apart, circling in the arch plane (one calls down while the other returns).
            float a = flowAngle * Mathf.Deg2Rad;
            Vector3 offset = (flowSide * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a) * 1.35f) * flowRadius;
            if (flowCalling != null) flowCalling.position = flow.transform.position + offset;
            if (flowReturning != null) flowReturning.position = flow.transform.position - offset;
        }

        void Update()
        {
            if (flow != null) { flowAngle += flowDegreesPerSecond * Time.deltaTime; PlaceFlow(); }
            if (Current != State.Ending || routine != null || Keyboard.current == null) return;
            if (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame ||
                Keyboard.current.numpadEnterKey.wasPressedThisFrame) Continue();
        }

        /// <summary>Closes the ending and returns control in the Main Hub. The portal stays restored.</summary>
        public void Continue()
        {
            if (Current != State.Ending || routine != null) return;
            routine = StartCoroutine(Close());
        }

        IEnumerator Close()
        {
            float volume = audioSource != null ? audioSource.volume : 0f;
            yield return Animate(.5f, t =>
            {
                if (endingGroup != null) endingGroup.alpha = 1f - t;
                if (audioSource != null) audioSource.volume = volume * (1f - t);
            });
            Finish();
            Finished?.Invoke();
        }

        void Finish()
        {
            StopTracked();
            if (audioSource != null) audioSource.Stop();
            foreach (var go in spawned) if (go != null) Destroy(go);
            spawned.Clear();
            if (endingGroup != null) { endingGroup.alpha = 0f; endingGroup.gameObject.SetActive(false); }
            if (narrationGroup != null) narrationGroup.alpha = 0f;
            if (overlay != null) overlay.SetActive(false);
            if (uiOpen)
            {
                uiOpen = false;
                if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
                else { CursorManager.allowCursorLock = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            }
            RestoreControl();
            Current = HasCompleted ? State.Completed : State.Idle;
            routine = null;
        }

        // -- control --------------------------------------------------------------------

        void LockControl()
        {
            if (controlLocked) return;
            controlLocked = true;
            InteractionHintManager.Instance?.HideAll();
            if (playerMovement != null) { movementBefore = playerMovement.enabled; playerMovement.enabled = false; }
            if (cameraFollow != null) { cameraFollowBefore = cameraFollow.enabled; cameraFollow.enabled = false; }
            if (sequenceCamera != null)
            {
                cameraPosition = sequenceCamera.transform.position;
                cameraRotation = sequenceCamera.transform.rotation;
                cameraFov = sequenceCamera.fieldOfView;
            }
            // Legacy behaviours poll E directly; suspend them like the other modal challenges do.
            suspended.Clear();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (b != null && b.enabled && (b is RuinEntrance || b is PortalInteraction || b is KnowledgeInteractable))
                    { suspended.Add(b); b.enabled = false; }
        }

        void RestoreControl()
        {
            if (!controlLocked) return;
            controlLocked = false;
            foreach (var b in suspended) if (b != null) b.enabled = true;
            suspended.Clear();
            if (sequenceCamera != null)
            {
                sequenceCamera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
                sequenceCamera.fieldOfView = cameraFov;
            }
            if (cameraFollow != null) cameraFollow.enabled = cameraFollowBefore;
            if (playerMovement != null) playerMovement.enabled = movementBefore;
        }

        void ShowOverlay()
        {
            if (overlay != null) overlay.SetActive(true);
            if (narrationText != null) narrationText.text = "";
            if (narrationGroup != null) { narrationGroup.alpha = 0f; narrationGroup.gameObject.SetActive(true); }
            if (endingGroup != null) { endingGroup.alpha = 0f; endingGroup.gameObject.SetActive(false); }
        }

        void MoveCamera(Vector3 position, Quaternion rotation, float t)
        {
            if (sequenceCamera == null) return;
            sequenceCamera.transform.SetPositionAndRotation(Vector3.Lerp(cameraPosition, position, t), Quaternion.Slerp(cameraRotation, rotation, t));
        }

        // -- presentation helpers --------------------------------------------------------

        GameObject SpawnFragment(string name, Material material, Color light, GameObject trail, Vector3 at)
        {
            if (fragmentMesh == null || material == null) return null;
            var go = new GameObject(name);
            go.transform.position = at;
            var holder = new GameObject("Gem");
            holder.transform.SetParent(go.transform, false);
            holder.transform.localScale = Vector3.one * .55f;
            holder.AddComponent<MeshFilter>().sharedMesh = fragmentMesh;
            holder.AddComponent<MeshRenderer>().sharedMaterial = material;
            MakeLight("Glow", Vector3.zero, light, 3f, 7f).transform.SetParent(go.transform, false);
            if (trail != null)
            {
                var vfx = Instantiate(trail, go.transform);
                vfx.transform.localPosition = Vector3.zero;
                foreach (var mb in vfx.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);   // vendor movement script
                foreach (var rb in vfx.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; }
                foreach (var c in vfx.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            }
            return Keep(go);
        }

        IEnumerator Fly(GameObject fragment, Vector3 from, Vector3 to, float seconds, Vector3 bend)
        {
            if (fragment == null) { yield return Wait(seconds); yield break; }
            Vector3 control = (from + to) * .5f + Vector3.up * 2.5f + bend * 1.5f;
            yield return Animate(seconds, t =>
            {
                float e = Smooth(t);
                Vector3 a = Vector3.Lerp(from, control, e), b = Vector3.Lerp(control, to, e);
                fragment.transform.position = Vector3.Lerp(a, b, e);
                fragment.transform.localScale = Vector3.one * Mathf.Lerp(1f, .35f, e * e);
                fragment.transform.Rotate(Vector3.up, 360f * Time.unscaledDeltaTime, Space.World);
            });
        }

        void Arrive(GameObject fragment, GameObject impact, Vector3 at)
        {
            if (fragment != null) { spawned.Remove(fragment); Destroy(fragment); }
            if (impact != null) Keep(Instantiate(impact, at, Quaternion.identity));
            if (audioSource != null && arrivalClip != null) audioSource.PlayOneShot(arrivalClip, .9f);
        }

        Coroutine narration;

        // Non-blocking: cross-fades the narration strip to a new line while the sequence continues.
        void StartNarration(string line)
        {
            if (narration != null) StopCoroutine(narration);
            narration = StartCoroutine(Narrate(line));
        }

        IEnumerator Narrate(string line)
        {
            if (narrationGroup != null && narrationGroup.alpha > 0f)
            {
                float from = narrationGroup.alpha;
                yield return Animate(.25f, t => narrationGroup.alpha = from * (1f - t));
            }
            if (narrationText != null) narrationText.text = line;
            yield return Animate(.4f, t => { if (narrationGroup != null) narrationGroup.alpha = t; });
            narration = null;
        }

        GameObject MakeLight(string name, Vector3 at, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            return go;
        }

        GameObject Keep(GameObject go) { if (go != null) spawned.Add(go); return go; }

        // -- V03 reconstruction helpers -------------------------------------------------------

        readonly List<Coroutine> tracked = new List<Coroutine>();

        void Track(IEnumerator work) { if (work != null) tracked.Add(StartCoroutine(work)); }

        void StopTracked()
        {
            foreach (var c in tracked) if (c != null) StopCoroutine(c);
            tracked.Clear();
        }

        // Small existing impact and a soft Coin Pop as each stone locks into place.
        void StoneArrived(Vector3 at, int phase)
        {
            GameObject impact = phase == 0 ? callingImpact : phase == 1 ? returningImpact : (callingImpact != null ? callingImpact : returningImpact);
            if (impact != null)
            {
                var fx = Keep(Instantiate(impact, at, Quaternion.identity));
                fx.transform.localScale = Vector3.one * stoneImpactScale;
            }
            if (audioSource != null && arrivalClip != null) audioSource.PlayOneShot(arrivalClip, stoneImpactVolume);
        }

        // Fits the whole disassembled portal (highest and widest floating stones) in the camera view.
        void FrameReconstruction(Vector3 toViewer, Vector3 side, out Vector3 position, out Quaternion rotation)
        {
            Bounds b = reconstruction.WorldBounds();
            Vector3 e = b.extents;
            float halfWidth = Mathf.Abs(side.x) * e.x + Mathf.Abs(side.z) * e.z;
            float halfDepth = Mathf.Abs(toViewer.x) * e.x + Mathf.Abs(toViewer.z) * e.z;
            float vTan = Mathf.Tan((sequenceCamera != null ? sequenceCamera.fieldOfView : 60f) * .5f * Mathf.Deg2Rad);
            float hTan = vTan * (sequenceCamera != null ? sequenceCamera.aspect : 16f / 9f);
            float distance = Mathf.Max(e.y / vTan, halfWidth / hTan) * framingMargin + halfDepth;
            Vector3 lookAt = b.center;
            position = lookAt + toViewer * distance + Vector3.up * (e.y * .1f);
            rotation = Quaternion.LookRotation(lookAt - position);
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        static IEnumerator Wait(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end) yield return null;
        }

        static IEnumerator Animate(float seconds, Action<float> step)
        {
            float start = Time.unscaledTime;
            while (true)
            {
                float t = seconds <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / seconds);
                step(t);
                if (t >= 1f) yield break;
                yield return null;
            }
        }

        // Leaving Play Mode mid-sequence: never leave controls or the cursor stuck.
        void OnDisable()
        {
            if (routine != null) { StopCoroutine(routine); routine = null; }
            StopTracked();
            if (Current == State.Playing || Current == State.Ending)
            {
                foreach (var go in spawned) if (go != null) Destroy(go);
                spawned.Clear();
                if (uiOpen) { uiOpen = false; if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false); }
                RestoreControl();
            }
        }
    }
}
