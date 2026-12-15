using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Fyp.Development.Progress;
using Fyp.Development.Recursion;

namespace Fyp.Development.Story
{
    /// <summary>Main storyline for the production scene. It reads the existing gameplay state (fragment tracker,
    /// challenge controllers, player region) and never changes it: events only present dialogue, camera moves and
    /// objectives. Each event plays once per playthrough (scene session); an event whose condition is met while
    /// a challenge, teleport or modal UI is active simply waits until it is safe.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class StoryDirector : MonoBehaviour
    {
        public enum Region { Unknown, Hub, Ruin1, Ruin2, Farm, Ruin3 }

        [Header("Story content (edit freely)")]
        public StoryPage[] pages = StoryScript.DefaultPages();
        public StoryEvent[] events = StoryScript.DefaultEvents();

        [Header("Flow")]
        [Tooltip("Plays the storybook and opening cinematic on Play. A future Main Menu can turn this off and call BeginNewPlaythrough().")]
        public bool playOpeningOnStart = true;
        [Tooltip("Opening cinematic shots as start/end anchor pairs (0-1, 2-3, ...).")]
        public Transform[] openingShots;
        public float[] openingShotSeconds = { 3.4f, 3.2f, 2.6f };
        public Transform endingPose;
        public Transform sanctuaryCentre;
        [Min(4f)] public float sanctuaryRadius = 19f;
        [Min(0f)] public float arrivalSettleSeconds = 1.2f;
        [Tooltip("Screen messages that share the HUD's corner (e.g. the red blocking toast). The HUD fades out while any is visible.")]
        public GameObject[] hudBlockers;

        [Header("Views")]
        public StorybookView storybook;
        public StoryDialogueView dialogue;
        public StoryObjectiveHud hud;
        public StoryCamera storyCamera;
        [Tooltip("One-time controls card, shown when the player first gains control after the opening (once per adventure).")]
        public ControlsTutorialView controlsTutorial;

        [Header("Existing gameplay state (read only)")]
        public FragmentProgressTracker progress;
        public Transform player;
        public FinalPortalSequence finalPortal;
        public InteractionHintManager interactionManager;
        public AncientSpellbookUI ruin1Book;
        public BridgePracticeController bridge;
        public Ruin01MagicJumpController jump;
        public Ruin02SpellbookUI ruin2Book;
        public Ruin02PracticeController staffPractice;
        public Ruin02AirRestoration staffRestoration;
        public Ruin02HarvestConsole harvest;
        [Tooltip("Ruin III optional trial (read only). The Magic Book reading is presented through this director.")]
        public Ruin03SpellConsole ruin3Console;
        public Ruin03CrystalSimulation ruin3Simulation;
        [Tooltip("Ruin III Library Restoration (Phase 2). The completion dialogue waits until it has finished.")]
        public Ruin03LibraryRestoration ruin3Restoration;
        [Tooltip("Blessing of the Ancient Tree (Phase 4, presentation only).")]
        public AncientTreeBlessing blessing;
        [Min(4f)] public float blessingRadius = 24f;

        readonly HashSet<string> done = new HashSet<string>();
        bool busy, ruin1BookSeen, ruin2StudySeen, bridgeCrossed, harvestConsoleUsed, ruin3BookRead, ruin3TrialGuided;
        Region region = Region.Unknown;
        float regionSince;
        Region quietRegion = Region.Unknown;   // emergency recovery visit: no arrival beat until the player leaves
        CharacterController playerController;

        public bool IsBusy => busy;
        public Region CurrentRegion => region;
        public bool HasPlayed(string id) => done.Contains(id);

        /// <summary>Developer &amp; Recovery panel: the player is being moved into <paramref name="r"/> by emergency respawn,
        /// not by travel their progress allows. Its arrival beat is skipped for this visit and NOT marked as played, so it
        /// still plays on the first legitimate arrival. Cleared when the player leaves the region. Presentation only.</summary>
        public void SuppressArrivalBeat(Region r) { quietRegion = r; }

        StoryEvent Arrival(string id) => region == quietRegion ? null : Find(id);
        public string CurrentObjective { get; private set; }

        // ---- Navigation trail (presentation only; read by Wayfinding/ObjectiveTrail, never affects progression) ----
        /// <summary>Trail destination key for the current objective in the current region, or null (none / free exploration).</summary>
        public string TrailDestination { get; private set; }
        /// <summary>Current region name (StoryDirector.Region), matched against TrailNavRegion.regionId.</summary>
        public string TrailRegion => region.ToString();
        /// <summary>Same rule as the objective HUD: hidden during dialogue, cinematics, challenges, simulations and modal UI.</summary>
        public bool TrailVisible { get; private set; }

        void Awake()
        {
            if (player != null) playerController = player.GetComponent<CharacterController>();
            if (finalPortal != null) { finalPortal.beforeEnding = EndingInterlude; finalPortal.Finished += OnEndingClosed; }
        }

        void OnDestroy()
        {
            if (finalPortal != null) { if (finalPortal.beforeEnding == (System.Func<IEnumerator>)EndingInterlude) finalPortal.beforeEnding = null; finalPortal.Finished -= OnEndingClosed; }
        }

        void Start()
        {
            if (playOpeningOnStart) BeginNewPlaythrough();
            else done.Add(StoryScript.Opening);
        }

        /// <summary>Extension point for the Main Menu: clears narrative state (not gameplay) and plays the opening.</summary>
        public void BeginNewPlaythrough()
        {
            StopAllCoroutines();
            done.Clear(); ruin1BookSeen = ruin2StudySeen = bridgeCrossed = harvestConsoleUsed = ruin3BookRead = ruin3TrialGuided = false; busy = false;
            if (blessing != null) blessing.ResetToDormant();
            StartCoroutine(RunOpening());
        }

        StoryEvent Find(string id)
        {
            if (events != null) foreach (var e in events) if (e != null && e.id == id) return e;
            return null;
        }

        // ---------------------------------------------------------------- state reading

        bool Has(string fragment) => progress != null && progress.HasFragment(fragment);
        bool BridgeComplete => bridge != null && bridge.IsComplete;
        bool JumpComplete => jump != null && jump.JumpChallengeCompleted;
        bool BridgeGuideDone => bridge != null && bridge.GuidedLessonCompleted;
        bool JumpGuideDone => jump != null && jump.jumpGuide != null && jump.jumpGuide.IsCompleted;
        bool StaffGuideDone => staffPractice != null && staffPractice.GuidedLessonCompleted;
        bool HarvestGuideDone => harvest == null || harvest.guide == null || harvest.guide.GuidedLessonCompleted;
        bool StaffComplete => staffPractice != null && staffPractice.IsSolved && staffRestoration != null &&
                              staffRestoration.RestoredCount == 4 && !staffRestoration.IsPlaying;
        bool FarmComplete => harvest != null && harvest.simulation != null && harvest.simulation.IsComplete;
        bool PortalStarted => finalPortal != null && (finalPortal.IsBusy || finalPortal.HasCompleted ||
                              (finalPortal.restoration != null && finalPortal.restoration.HasStartedRestoration));
        bool StoryComplete => progress != null && progress.IsMainStoryCompleted;
        // Ruin III (optional): an accepted spell, then the completed awakening and its Library Restoration.
        bool Ruin3SpellAccepted => ruin3Console != null && ruin3Console.Solved;
        bool Ruin3Restored => ruin3Restoration != null ? ruin3Restoration.Restored : ruin3Simulation != null && ruin3Simulation.Completed;
        bool Ruin3Busy => (ruin3Console != null && ruin3Console.IsOpen) || (ruin3Simulation != null && ruin3Simulation.IsPlaying) ||
                          (ruin3Restoration != null && ruin3Restoration.IsPlaying);

        /// <summary>Region of a world position (same thresholds the objective and trail use).</summary>
        public static Region RegionOf(Vector3 p)
        {
            if (p.x < -750f) return Region.Ruin1;
            if (p.x > 750f) return p.z > 750f ? Region.Farm : Region.Ruin2;
            if (Mathf.Abs(p.z) < 750f) return Region.Hub;
            if (p.z < -750f) return Region.Ruin3;
            return Region.Unknown;
        }

        bool Blessed => blessing != null && blessing.Blessed;
        bool NearAncientTree
        {
            get
            {
                if (player == null || blessing == null) return false;
                Vector3 d = player.position - blessing.TreePosition; d.y = 0f;
                return d.sqrMagnitude <= blessingRadius * blessingRadius;
            }
        }

        bool InSanctuary
        {
            get
            {
                if (player == null) return false;
                Vector3 c = sanctuaryCentre != null ? sanctuaryCentre.position : Vector3.zero;
                Vector3 d = player.position - c; d.y = 0f;
                return d.sqrMagnitude <= sanctuaryRadius * sanctuaryRadius;
            }
        }

        /// <summary>True when no challenge, simulation, modal panel, teleport or other sequence is active.</summary>
        bool SafeToPresent() => NothingOwnsPlayer(true);

        /// <summary>Read-only: true when no story event, Final Portal sequence, challenge/guide panel, cinematic or restoration
        /// owns the player. The Developer &amp; Recovery panel uses it (with its own panel open) before relocating the player.</summary>
        public bool NoSequenceOwnsPlayer => NothingOwnsPlayer(false);

        bool NothingOwnsPlayer(bool forStoryEvent)
        {
            if (busy || player == null) return false;
            if (forStoryEvent && !CursorManager.allowCursorLock) return false;
            if (playerController != null && !playerController.enabled) return false;
            if (forStoryEvent && Time.unscaledTime - regionSince < arrivalSettleSeconds) return false;
            if (finalPortal != null && finalPortal.IsBusy) return false;
            if (interactionManager != null && interactionManager.modalPanels != null)
                foreach (var panel in interactionManager.modalPanels) if (panel != null && panel.activeInHierarchy) return false;
            if (bridge != null && (bridge.IsOpen || bridge.ClosePending)) return false;
            if (jump != null && (jump.IsOpen || jump.IsPlaying)) return false;
            if (ruin1Book != null && ruin1Book.IsBookOpen) return false;
            if (ruin2Book != null && ruin2Book.IsBookOpen) return false;
            if (staffPractice != null && (staffPractice.IsOpen || staffPractice.IsCinematicActive)) return false;
            if (staffRestoration != null && staffRestoration.IsPlaying) return false;
            if (harvest != null && (harvest.IsOpen || (harvest.simulation != null && harvest.simulation.IsRunning))) return false;
            if (Ruin3Busy) return false;
            return true;
        }

        // ---------------------------------------------------------------- objectives

        string ComputeObjective()
        {
            if (region == Region.Ruin3) return Ruin3Objective();
            if (StoryComplete)
            {
                // Optional Ruin III follow-up only after the main adventure; it never replaces main-story objectives.
                if (Blessed) return StoryScript.Objectives.Explore;
                if (Ruin3Restored && done.Contains(StoryScript.J_Ruin3Complete))
                    return region == Region.Hub && (InSanctuary || NearAncientTree) ? StoryScript.Objectives.ReceiveBlessing : StoryScript.Objectives.ReturnTree;
                // Not yet restored (never visited, or left before solving): a gentle pointer back, never a gate.
                if (!Ruin3Restored) return StoryScript.Objectives.VisitRuin3;
                return StoryScript.Objectives.Explore;
            }
            bool r1 = Has(FragmentProgressTracker.Ruin01), r2 = Has(FragmentProgressTracker.Ruin02);
            switch (region)
            {
                // Most advanced reliable milestone first, so out-of-order progress always shows the right next step.
                case Region.Ruin1:
                    if (r1) return StoryScript.Objectives.ReturnHub;
                    if (JumpComplete) return StoryScript.Objectives.CollectCalling;
                    if (JumpGuideDone) return StoryScript.Objectives.CastJump;
                    if (bridgeCrossed) return StoryScript.Objectives.LearnJump;
                    if (BridgeComplete) return StoryScript.Objectives.CrossBridge;
                    if (BridgeGuideDone) return StoryScript.Objectives.CastBridge;
                    if (ruin1BookSeen) return StoryScript.Objectives.LearnBridge;
                    return StoryScript.Objectives.ReadSpellbook;
                case Region.Ruin2:
                    if (r2) return StoryScript.Objectives.ReturnHub;
                    if (FarmComplete) return StoryScript.Objectives.CollectReturning;
                    if (StaffComplete) return StoryScript.Objectives.EnterFarm;
                    if (StaffGuideDone) return StoryScript.Objectives.RestoreStaffs;
                    if (ruin2StudySeen) return StoryScript.Objectives.LearnReturning;
                    return StoryScript.Objectives.InspectMagicBook;
                case Region.Farm:
                    if (FarmComplete) return StoryScript.Objectives.ReturnChamber;
                    int rows = harvest != null && harvest.simulation != null ? harvest.simulation.CompletedRows : 0;
                    if (rows >= 2) return StoryScript.Objectives.HarvestRow3;
                    if (rows == 1) return StoryScript.Objectives.HarvestRow2;
                    if (harvestConsoleUsed || HarvestGuideDone) return StoryScript.Objectives.UseConsole;
                    return StoryScript.Objectives.LearnHarvest;
                default:
                    if (r1 && r2) return done.Contains(StoryScript.G_FinalPortal) ? StoryScript.Objectives.RestorePortal : StoryScript.Objectives.ReturnSanctuary;
                    if (r1) return StoryScript.Objectives.TravelTidewell;
                    if (!r2 && !done.Contains(StoryScript.A_Sanctuary)) return StoryScript.Objectives.FindSanctuary;
                    return StoryScript.Objectives.TravelSkyward;
            }
        }

        /// <summary>Hub trail destination for the current objective (keys match the hub TrailNavRegion destinations).
        /// Only objectives with a hub location are mapped; free exploration and in-ruin objectives return null. The
        /// optional Ruin III stone is offered only while its optional objective is active; the region's gate check
        /// additionally hides it while the stone is sealed.</summary>
        string ComputeTrailDestination()
        {
            if (region != Region.Hub) return null;
            switch (CurrentObjective)
            {
                case StoryScript.Objectives.FindSanctuary:
                case StoryScript.Objectives.ReturnSanctuary:
                case StoryScript.Objectives.RestorePortal: return "Portal";
                case StoryScript.Objectives.TravelSkyward: return "Ruin1";
                case StoryScript.Objectives.TravelTidewell: return "Ruin2";
                case StoryScript.Objectives.ReturnTree:
                case StoryScript.Objectives.ReceiveBlessing: return "AncientTree";
                case StoryScript.Objectives.VisitRuin3: return "Ruin3";
                default: return null;
            }
        }

        /// <summary>Ruin III objectives from actual state. Reading the Magic Book is guidance, never a gate:
        /// opening the Spell Console also moves the objective on.</summary>
        string Ruin3Objective()
        {
            if (Ruin3Restored) return StoryScript.Objectives.ReturnTree;
            if (Ruin3SpellAccepted) return StoryScript.Objectives.RestoreLibrary;
            if (ruin3BookRead) return StoryScript.Objectives.WriteAwakeningSpell;
            return StoryScript.Objectives.InspectMagicBook;
        }

        /// <summary>True when the Ruin III Magic Book may present its reading now.</summary>
        public bool CanReadRuin3Book => !busy && done.Contains(StoryScript.Opening) && region == Region.Ruin3 && SafeToPresent() &&
                                        Find(StoryScript.I_Ruin3MagicBook) != null;

        /// <summary>Presents the Ruin III Magic Book (replayable). Narrative only: it never unlocks or gates anything.</summary>
        public bool ReadRuin3Book()
        {
            if (!CanReadRuin3Book) return false;
            ruin3BookRead = true;
            // Playtest feedback: after the first full reading, guide the camera once to the (optional) Guardian's Trial console.
            bool guide = !ruin3TrialGuided && ruin3Console != null && !ruin3Console.Solved;
            StartCoroutine(RunEvent(Find(StoryScript.I_Ruin3MagicBook), false, guide ? ruin3Console.transform : null));
            return true;
        }

        // ---------------------------------------------------------------- update

        void Update()
        {
            if (player == null) return;
            var now = RegionOf(player.position);
            if (now != region) { region = now; regionSince = Time.unscaledTime; if (now != quietRegion) quietRegion = Region.Unknown; }

            if (ruin1Book != null && (ruin1Book.IsBookOpen || ruin1Book.GuidedLessonCompleted)) ruin1BookSeen = true;
            if (bridge != null && (bridge.IsOpen || bridge.IsComplete)) ruin1BookSeen = true;
            if (ruin2Book != null && ruin2Book.IsBookOpen) ruin2StudySeen = true;
            // Ruin II guidance: the Magic Book comes first; only a solved staff (out-of-order progress) also counts.
            if (staffPractice != null && staffPractice.IsSolved) ruin2StudySeen = true;
            // Bridge crossed: the bridge is restored and the player has reached the Magic Leap plateau.
            if (!bridgeCrossed && BridgeComplete && region == Region.Ruin1 && jump != null && jump.jumpStartPoint != null)
            {
                Vector3 toJump = player.position - jump.jumpStartPoint.position; toJump.y = 0f;
                if (toJump.sqrMagnitude < 40f * 40f || JumpGuideDone || JumpComplete) bridgeCrossed = true;
            }
            if (harvest != null && (harvest.IsOpen || (harvest.simulation != null && (harvest.simulation.IsRunning || harvest.simulation.CompletedRows > 0))))
                harvestConsoleUsed = true;
            if (ruin3Console != null && (ruin3Console.IsOpen || ruin3Console.Attempts > 0 || ruin3Console.Solved)) ruin3BookRead = true;

            CurrentObjective = ComputeObjective();
            if (hud != null)
            {
                hud.Set(CurrentObjective, "Fragments collected: " + (progress != null ? progress.FinalPortalProgress : "0/2"));
                hud.Visible = done.Contains(StoryScript.Opening) && !busy && SafeToShowHud();
            }
            TrailVisible = done.Contains(StoryScript.Opening) && !busy && SafeToShowHud();
            TrailDestination = ComputeTrailDestination();

            if (!busy && done.Contains(StoryScript.Opening) && SafeToPresent())
            {
                if (BlessingReady) { StartCoroutine(RunBlessing()); return; }
                var next = NextEvent();
                if (next != null) StartCoroutine(RunEvent(next));
            }
        }

        bool SafeToShowHud()
        {
            if (!CursorManager.allowCursorLock) return false;
            if (finalPortal != null && finalPortal.IsBusy) return false;
            if (hudBlockers != null)
                foreach (var b in hudBlockers) if (b != null && b.activeInHierarchy) return false;
            if (interactionManager != null && interactionManager.modalPanels != null)
                foreach (var panel in interactionManager.modalPanels) if (panel != null && panel.activeInHierarchy) return false;
            return true;
        }

        /// <summary>Picks the next eligible event. Out-of-order progress (Developer Mode) completes stale events silently.</summary>
        StoryEvent NextEvent()
        {
            bool r1 = Has(FragmentProgressTracker.Ruin01), r2 = Has(FragmentProgressTracker.Ruin02);
            switch (region)
            {
                case Region.Hub:
                    if (!done.Contains(StoryScript.A_Sanctuary) && (r1 || r2)) done.Add(StoryScript.A_Sanctuary);
                    if (!done.Contains(StoryScript.A_Sanctuary) && InSanctuary) return Find(StoryScript.A_Sanctuary);
                    if (r1 && r2 && !done.Contains(StoryScript.C_Ruin1Complete)) done.Add(StoryScript.C_Ruin1Complete);
                    if (r1 && !r2 && !done.Contains(StoryScript.C_Ruin1Complete)) return Find(StoryScript.C_Ruin1Complete);
                    if (r1 && r2)
                    {
                        if (PortalStarted || StoryComplete) { done.Add(StoryScript.F_Ruin2Complete); done.Add(StoryScript.G_FinalPortal); return null; }
                        if (!done.Contains(StoryScript.F_Ruin2Complete)) return Find(StoryScript.F_Ruin2Complete);
                        if (!done.Contains(StoryScript.G_FinalPortal) && InSanctuary) return Find(StoryScript.G_FinalPortal);
                    }
                    return null;
                case Region.Ruin1:
                    if (done.Contains(StoryScript.B_Ruin1Arrival)) return null;
                    if (r1) { done.Add(StoryScript.B_Ruin1Arrival); return null; }
                    return Arrival(StoryScript.B_Ruin1Arrival);
                case Region.Ruin2:
                    if (done.Contains(StoryScript.D_Ruin2Arrival)) return null;
                    if (r2) { done.Add(StoryScript.D_Ruin2Arrival); return null; }
                    return Arrival(StoryScript.D_Ruin2Arrival);
                case Region.Farm:
                    if (done.Contains(StoryScript.E_FarmArrival)) return null;
                    if (FarmComplete) { done.Add(StoryScript.E_FarmArrival); return null; }
                    return Arrival(StoryScript.E_FarmArrival);
                case Region.Ruin3:
                    if (!done.Contains(StoryScript.I_Ruin3Arrival))
                    {
                        if (Ruin3SpellAccepted || Ruin3Restored) done.Add(StoryScript.I_Ruin3Arrival);
                        else return Arrival(StoryScript.I_Ruin3Arrival);
                    }
                    if (Ruin3Restored && !done.Contains(StoryScript.J_Ruin3Complete)) return Find(StoryScript.J_Ruin3Complete);
                    return null;
            }
            return null;
        }

        // ---------------------------------------------------------------- control

        void Lock()
        {
            InteractionHintManager.Instance?.HideAll();
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        void Unlock()
        {
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            else { CursorManager.allowCursorLock = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        }

        // ---------------------------------------------------------------- sequences

        IEnumerator RunEvent(StoryEvent e) => RunEvent(e, true);

        IEnumerator RunEvent(StoryEvent e, bool once, Transform guideAfter = null)
        {
            busy = true;
            if (once) done.Add(e.id); // completed even when skipped; never replays
            Lock();
            bool cameraMoves = storyCamera != null && (e.poseDuring != null || e.lookDuring != null || e.lookAfter != null || guideAfter != null);
            if (cameraMoves) storyCamera.Take();
            if (cameraMoves && e.poseDuring != null) yield return storyCamera.BlendTo(e.poseDuring, 1.6f);
            else if (cameraMoves && e.lookDuring != null) yield return storyCamera.LookAt(e.lookDuring, 1.4f, 0f);

            if (dialogue != null) yield return dialogue.Play(e.speaker, e.lines);
            bool skipped = dialogue != null && dialogue.Skipped;

            if (cameraMoves)
            {
                if (!skipped && e.lookAfter != null)
                {
                    yield return storyCamera.LookAt(e.lookAfter, 1.7f, 9f, 0f);
                    yield return StoryCamera.Wait(1.1f);
                }
                if (!skipped && guideAfter != null)
                {
                    ruin3TrialGuided = true;   // once per adventure (scene state; Replay / Main Menu reload resets it)
                    yield return storyCamera.Blend(GuidePosition(guideAfter), GuideRotation(guideAfter), storyCamera.cam.fieldOfView, 1.6f);
                    yield return StoryCamera.Wait(2.5f);
                    yield return storyCamera.ReleaseFacing(guideAfter.position, 1.3f);
                }
                else if (!skipped && e.faceLookAfter && e.lookAfter != null) yield return storyCamera.ReleaseFacing(e.lookAfter.position, 1.1f);
                else yield return storyCamera.Release(skipped ? .45f : 1.1f, false);
            }
            Unlock();
            busy = false;
        }

        /// <summary>Framing shot for camera guidance: 5 m from the target on the camera's side, slightly raised, pulled in before any blocker.</summary>
        Vector3 GuidePosition(Transform target)
        {
            Vector3 dir = storyCamera.cam.transform.position - target.position; dir.y = 0f;
            dir = dir.sqrMagnitude > .01f ? dir.normalized : target.forward;
            Vector3 offset = dir * 5f + Vector3.up * 1.6f;
            Vector3 from = target.position + Vector3.up * .3f;
            if (Physics.Raycast(from, offset.normalized, out var hit, offset.magnitude, ~0, QueryTriggerInteraction.Ignore))
                offset = offset.normalized * Mathf.Max(2.5f, hit.distance - .4f);
            return target.position + offset;
        }

        Quaternion GuideRotation(Transform target) => Quaternion.LookRotation(target.position + Vector3.up * .1f - GuidePosition(target));

        IEnumerator RunOpening()
        {
            busy = true;
            if (storyCamera != null && storybook != null) storyCamera.SetFade(1f);   // never show the world before the book
            yield return null; // after CursorManager.Start has locked the cursor
            Lock();
            if (storybook != null)
            {
                // The first page is composed under the black cover (StoryCamera starts opaque), then revealed.
                var book = storybook.Run(pages);
                if (storyCamera != null) StartCoroutine(RevealStorybook());
                yield return book;
            }
            else if (storyCamera != null) storyCamera.SetFade(0f);

            // Storybook -> black -> the real Woodland.
            if (storyCamera != null) yield return storyCamera.Fade(1f, .8f);
            if (storybook != null) storybook.Close();

            if (storyCamera != null && openingShots != null && openingShots.Length >= 2)
            {
                storyCamera.Take();
                storyCamera.ShowSkip(true);
                cinematicSkipArmedAt = Time.unscaledTime + .4f;
                for (int s = 0; s + 1 < openingShots.Length; s += 2)
                {
                    float seconds = openingShotSeconds != null && s / 2 < openingShotSeconds.Length ? openingShotSeconds[s / 2] : 3f;
                    float fadeIn = s == 0 ? .9f : .6f, fadeOut = .6f;
                    // The drift starts as the screen fades in and is still moving while it fades out (no holds).
                    var drift = storyCamera.Drift(openingShots[s], openingShots[s + 1], seconds + .15f, true);
                    StartCoroutine(drift); // places the camera on the start anchor immediately
                    yield return storyCamera.Fade(0f, fadeIn);
                    yield return StoryCamera.Wait(Mathf.Max(.3f, seconds - fadeIn - fadeOut), SkipPressed);
                    // Soft dip to black between shots while moving; the next shot is placed while fully black.
                    if (!SkipPressed()) yield return storyCamera.Fade(1f, fadeOut);
                    StopCoroutine(drift);
                    if (SkipPressed()) break;
                }
                storyCamera.ShowSkip(false);
                if (storyCamera.fade != null && storyCamera.fade.color.a < .99f) yield return storyCamera.Fade(1f, .25f);
                // Back behind the player in the normal third-person view, then fade in.
                storyCamera.Restore(true);
                yield return null; // one frame for the follow camera to settle behind the player
                yield return storyCamera.Fade(0f, .8f);
            }
            else if (storyCamera != null) yield return storyCamera.Fade(0f, .6f);

            done.Add(StoryScript.Opening);
            // One-time controls card at the moment control would be handed over. The story lock stays active, so the
            // cursor is free and movement / mouse look are paused until "Got it!". RunOpening runs once per scene load,
            // so it appears once per adventure (regional travel never reloads the scene; Replay and Start Adventure do).
            if (controlsTutorial != null) yield return controlsTutorial.Run();
            regionSince = Time.unscaledTime;
            Unlock();
            busy = false;
        }

        IEnumerator RevealStorybook()
        {
            yield return null;   // the book's iterator starts when RunOpening yields it (same frame)
            while (storybook.IsShowing && !storybook.PageVisible) yield return null;
            if (storybook.IsShowing) yield return storyCamera.Fade(0f, .8f);
        }

        float cinematicSkipArmedAt;

        // Space or a left click skips only the environment cinematic (never narration). Each press is consumed once
        // (StoryTypewriter.ConsumeAdvance, shared with narration), so the press that finished the storybook cannot carry over.
        bool SkipPressed()
        {
            if (storyCamera == null) return false;
            if (!storyCamera.SkipRequested && Time.unscaledTime >= cinematicSkipArmedAt && StoryTypewriter.ConsumeAdvance())
                storyCamera.SkipRequested = true;
            return storyCamera.SkipRequested;
        }

        /// <summary>Called by FinalPortalSequence after the restoration and before its completion screen.
        /// The sequence still owns the camera and controls; this only adds the reveal shot and the final dialogue.</summary>
        IEnumerator EndingInterlude()
        {
            busy = true;
            done.Add(StoryScript.G_FinalPortal);
            done.Add(StoryScript.H_Ending);
            if (finalPortal != null && finalPortal.narrationGroup != null)
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .4f) { finalPortal.narrationGroup.alpha = Mathf.Min(finalPortal.narrationGroup.alpha, 1f - t); yield return null; }
            if (finalPortal != null && finalPortal.narrationGroup != null) finalPortal.narrationGroup.alpha = 0f;
            if (storyCamera != null && endingPose != null) yield return storyCamera.BlendTo(endingPose, 3.2f);
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            var e = Find(StoryScript.H_Ending);
            if (dialogue != null && e != null) yield return dialogue.Play(e.speaker, e.lines);
            busy = false;
        }

        // ---------------------------------------------------------------- Blessing of the Ancient Tree (Phase 4)

        /// <summary>Once per playthrough: main story complete, Ruin III library restored and its completion dialogue
        /// heard, player back in the hub at the sanctuary or the Ancient Tree. Presentation only.</summary>
        bool BlessingReady => blessing != null && !Blessed && !done.Contains(StoryScript.K_Blessing) && StoryComplete && Ruin3Restored &&
                              done.Contains(StoryScript.J_Ruin3Complete) && region == Region.Hub && (InSanctuary || NearAncientTree);

        IEnumerator RunBlessing()
        {
            busy = true;
            done.Add(StoryScript.K_Blessing); done.Add(StoryScript.K_BlessingGranted);
            Lock();
            if (storyCamera != null)
            {
                storyCamera.Take();
                if (blessing.shotWide != null) yield return storyCamera.BlendTo(blessing.shotWide, 2.4f);
            }
            var before = Find(StoryScript.K_Blessing);
            if (dialogue != null && before != null) yield return dialogue.Play(before.speaker, before.lines);

            // Golden energy rises from the roots, then the camera cranes up the trunk while the foliage turns gold
            // and the sky and woodland sink into dusk, so the golden tree stands out.
            if (storyCamera != null && blessing.shotRoots != null) yield return storyCamera.BlendTo(blessing.shotRoots, 1.8f);
            blessing.BeginRootEnergy();
            StartCoroutine(blessing.Dusk(blessing.duskSeconds));
            yield return StoryCamera.Wait(1.4f);
            if (storyCamera != null && blessing.shotCanopy != null)
                StartCoroutine(storyCamera.Blend(blessing.shotCanopy.position, blessing.shotCanopy.rotation, storyCamera.cam.fieldOfView, blessing.transformSeconds + .6f, false, .6f));
            yield return blessing.Transform();
            if (storyCamera != null && blessing.shotFinal != null) yield return storyCamera.BlendTo(blessing.shotFinal, 2.6f);
            blessing.SetDusk(1f);
            yield return StoryCamera.Wait(2.6f);   // hold the golden-tree reveal

            var after = Find(StoryScript.K_BlessingGranted);
            if (dialogue != null && after != null) yield return dialogue.Play(after.speaker, after.lines);
            blessing.ApplyBlessed();
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.FragmentCollected);   // the Guardian's Blessing reward (presentation only)
            yield return StoryCamera.Wait(1.2f);

            // Fade to black, then the final ending (Replay / Main Menu) is revealed on black.
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            bool underFade = storyCamera != null && storyCamera.fade != null;
            if (underFade) yield return storyCamera.Fade(1f, 2.2f);
            blessing.OpenEnding(underFade);
            if (underFade) { yield return StoryCamera.Wait(.6f); yield return storyCamera.Fade(0f, 1.6f); }
            yield return blessing.AwaitChoice();
            if (storyCamera != null) yield return storyCamera.Fade(1f, .6f);   // leave on black; the next scene starts black
            bool left = blessing.Choice == AncientTreeBlessing.EndingChoice.MainMenu ? GameFlow.ReturnToMainMenu() : GameFlow.Replay();
            if (left) yield break;   // a new scene loads: a genuinely new game, daylight included
            if (storyCamera != null) storyCamera.SetFade(0f);

            // Neither could load (e.g. a build without this scene listed): never strand the player.
            yield return blessing.CloseEnding();
            blessing.RestoreDaylight();
            if (storyCamera != null) yield return storyCamera.Release(1.2f, true);
            Unlock();
            regionSince = Time.unscaledTime;
            busy = false;
        }

        void OnEndingClosed() { regionSince = Time.unscaledTime; }
    }
}
