using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Fyp.Development.EnvironmentV2.Production;

namespace Fyp.Development.Recursion
{
    /// <summary>Ruin III Phase 2: the Library Restoration cinematic, played by Ruin03CrystalSimulation after a completed
    /// awakening while it still holds the camera and controls. Golden wave -> rune rings and rune elements ignite ->
    /// scattered books rise, swirl above the platform and fly back to reserved shelf slots -> the floating books settle
    /// into a slowly turning ring. Everything is a pure function of time (Apply), so a skip lands on the exact final
    /// state. Once per playthrough (Restored); the restored look stays; ResetToDormant() restores the scattered library.
    /// Visual only: never touches fragments, progression, the validator or the crystal simulation's state.</summary>
    public sealed class Ruin03LibraryRestoration : MonoBehaviour
    {
        [Serializable]
        public sealed class LooseBook
        {
            public Transform book;
            [Tooltip("Reserved shelf position (front of the shelf = slot's local -Z).")] public Transform slot;
            public Vector3 scatterPosition;
            public Quaternion scatterRotation = Quaternion.identity;
        }

        [Serializable]
        public sealed class Shot
        {
            public Transform pose;
            [Tooltip("Seconds from the start at which the camera reaches this pose.")] [Min(0f)] public float at;
        }

        [Header("Scene")]
        public Camera cam;
        public Transform platformCentre;
        public MagicMomentEffects effects;
        [Tooltip("Departure order: books listed first leave the swirl first.")] public LooseBook[] books;
        [Tooltip("Existing floating open books (R3_Magic). Taken from the AmbientMotionGroup while they move.")] public Transform[] floatingBooks;
        public AmbientMotionGroup ambient;
        [Tooltip("Centre of the floating-book formation; turns slowly once restored.")] public Transform formationPivot;
        [Tooltip("Inner ring first, then the outer ring.")] public Renderer[] ringRenderers;
        [Tooltip("Pillar rune bands, monolith, floating shards, plinth.")] public Renderer[] runeRenderers;
        [Tooltip("Line/trail material for the golden wave and book trails (shared asset, never modified).")] public Material waveMaterial;
        public Shot[] shots;

        [Header("Look")]
        public Color gold = new Color(1f, .56f, .12f, 1f);   // saturated: brighter values bloom to white
        [Range(0f, 4f)] public float ringEmission = 1f;
        [Range(0f, 4f)] public float runeEmission = .8f;
        [Tooltip("Books grow while airborne so the flight reads in wide shots, and shrink back into the shelf slot.")]
        [Range(1f, 2.5f)] public float airborneScale = 1.5f;
        [Range(1f, 4f)] public float violetBoost = 2.4f;
        [Range(2f, 10f)] public float formationRadius = 4.6f;
        [Range(-40f, 40f)] public float formationTilt = 18f;
        [Range(0f, 20f)] public float formationSpin = 5f;
        [Tooltip("The floating books grow into the formation so the restored ring reads from across the library.")]
        [Range(1f, 3f)] public float formationScale = 1.7f;
        [Range(0f, 12f)] public float dormantSway = 9f;
        [Range(0f, 12f)] public float restoredSway = 2.5f;
        [Range(5f, 40f)] public float waveRadius = 22f;

        [Header("Timing (seconds from the start)")]
        public float waveAt = .4f;
        public float ringsAt = .6f;
        public float runesAt = 1.6f;
        public float booksLiftAt = 3.4f;
        public float liftSeconds = 1.4f;
        public float firstDepartAt = 7.4f;
        public float lateDepartAt = 9.2f;
        [Tooltip("Books from this index on depart at lateDepartAt (the shelves framed by the close shot).")] public int lateGroupStart = 6;
        public float flightSeconds = 1.8f;
        public float formationAt = 12.4f;
        public float formationSeconds = 2.6f;
        public float duration = 17f;

        public bool IsPlaying { get; private set; }
        public bool Restored { get; private set; }
        /// <summary>Raised once when the library becomes restored (played or skipped).</summary>
        public event Action RestorationCompleted;

        // ------------------------------------------------------------------ runtime state
        sealed class Glow { public Renderer renderer; public Material[] shared; public Material[] runtime; public Color[] from, to; public bool ring; public int ringIndex; }
        readonly List<Glow> glows = new List<Glow>();
        readonly List<AmbientMotionGroup.Item> heldItems = new List<AmbientMotionGroup.Item>();
        Transform[] floatParent; Vector3[] floatLocalPos; Quaternion[] floatLocalRot; Vector3[] floatLocalScale;
        Vector3[] floatStartPos; Quaternion[] floatStartRot; Vector3[] floatStartScale;
        LineRenderer[] waves; Light flash; TrailRenderer[] trails;
        bool[] arrived; float[] lastDust;
        Vector3 camStartPos; Quaternion camStartRot;

        void Awake()
        {
            int n = floatingBooks != null ? floatingBooks.Length : 0;
            floatParent = new Transform[n]; floatLocalPos = new Vector3[n]; floatLocalRot = new Quaternion[n]; floatLocalScale = new Vector3[n];
            for (int i = 0; i < n; i++)
                if (floatingBooks[i] != null) { floatParent[i] = floatingBooks[i].parent; floatLocalPos[i] = floatingBooks[i].localPosition; floatLocalRot[i] = floatingBooks[i].localRotation; floatLocalScale[i] = floatingBooks[i].localScale; }
        }

        void Start() { SetFloatingSway(dormantSway); }

        void Update()
        {
            if (Restored && formationPivot != null && formationSpin > 0f) formationPivot.Rotate(0f, formationSpin * Time.deltaTime, 0f, Space.World);
        }

        void OnDestroy() { ReleaseGlows(); DestroyEffects(); }

        // ------------------------------------------------------------------ public API
        public bool CanPlay => !Restored && !IsPlaying && isActiveAndEnabled;

        /// <summary>The cinematic. The caller owns control and returns the camera afterwards.</summary>
        public IEnumerator Play()
        {
            if (!CanPlay) yield break;
            Begin();
            float t = 0f, prev = -1f;
            while (t < duration && IsPlaying)
            {
                Apply(t, prev, true);
                prev = t;
                yield return null;
                t += Time.unscaledDeltaTime;
            }
            if (IsPlaying) Finish();
        }

        /// <summary>Lands on the restored state at once (skip, interrupted cinematic, or a completed awakening whose
        /// cinematic never ran). Idempotent.</summary>
        public void CompleteImmediately()
        {
            if (Restored) return;
            if (!IsPlaying) Begin();
            Finish();
        }

        /// <summary>New playthrough: scattered books, dormant floating books and runes. The crystal simulation's own state is separate.</summary>
        public void ResetToDormant()
        {
            if (IsPlaying) { IsPlaying = false; DestroyEffects(); Fyp.Development.Audio.FypSfx.Stop(Fyp.Development.Audio.SfxId.BookFly, .3f); }
            if (books != null) foreach (var b in books) if (b != null && b.book != null) { b.book.SetPositionAndRotation(b.scatterPosition, b.scatterRotation); b.book.localScale = Vector3.one; }
            TakeFloatingFromAmbient();
            for (int i = 0; floatingBooks != null && i < floatingBooks.Length; i++)
            {
                var f = floatingBooks[i]; if (f == null) continue;
                f.SetParent(floatParent[i], false);
                f.localPosition = floatLocalPos[i]; f.localRotation = floatLocalRot[i]; f.localScale = floatLocalScale[i];
            }
            GiveFloatingToAmbient(dormantSway);
            if (formationPivot != null) formationPivot.localRotation = Quaternion.identity;
            ReleaseGlows();
            Restored = false;
        }

        // ------------------------------------------------------------------ sequence
        void Begin()
        {
            IsPlaying = true;
            if (cam != null) { camStartPos = cam.transform.position; camStartRot = cam.transform.rotation; }
            if (formationPivot != null) formationPivot.localRotation = Quaternion.identity;
            TakeFloatingFromAmbient();
            int n = floatingBooks != null ? floatingBooks.Length : 0;
            floatStartPos = new Vector3[n]; floatStartRot = new Quaternion[n]; floatStartScale = new Vector3[n];
            for (int i = 0; i < n; i++) if (floatingBooks[i] != null) { floatStartPos[i] = floatingBooks[i].position; floatStartRot[i] = floatingBooks[i].rotation; floatStartScale[i] = floatingBooks[i].localScale; }
            int count = books != null ? books.Length : 0;
            arrived = new bool[count]; lastDust = new float[count];
            BuildGlows();
            BuildEffects();
        }

        void Finish()
        {
            Apply(duration, duration, false);
            DestroyEffects();
            // Hand the floating books back to the ambient driver, now orbiting the slowly turning formation pivot.
            for (int i = 0; floatingBooks != null && i < floatingBooks.Length; i++)
                if (floatingBooks[i] != null && formationPivot != null) floatingBooks[i].SetParent(formationPivot, true);
            GiveFloatingToAmbient(restoredSway);
            IsPlaying = false;
            Restored = true;
            Fyp.Development.Audio.FypSfx.Stop(Fyp.Development.Audio.SfxId.BookFly, .3f);   // a skip mid-flight ends it
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.RuinComplete);   // Ruin III complete
            try { RestorationCompleted?.Invoke(); } catch (Exception ex) { Debug.LogException(ex); }
        }

        /// <summary>Whole cinematic as a function of time. prev = previous sample (for one-off bursts); camera only while playing.</summary>
        void Apply(float t, float prev, bool withCamera)
        {
            if (withCamera) ApplyCamera(t);
            ApplyGlows(t);
            ApplyWave(t, prev);
            ApplyBooks(t, prev);
            // Audio (presentation only): once, as the first loose book lifts; real playback only (a skip lands via
            // Finish with prev == t, so it never fires there).
            if (withCamera && books != null && books.Length > 0 && Crossed(prev, t, booksLiftAt)) Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.BookFly);
            ApplyFormation(t);
            if (Crossed(prev, t, formationAt + formationSeconds) && effects != null && formationPivot != null)
                effects.Emit(formationPivot.position, gold, 60, 2.2f, formationRadius * .8f);
        }

        static bool Crossed(float prev, float t, float at) => prev < at && t >= at;
        static float S(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float Bump(float t, float a, float b) { if (t <= a || t >= b) return 0f; return Mathf.Sin((t - a) / (b - a) * Mathf.PI); }
        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
        { float v = 1f - u; return v * v * v * a + 3f * v * v * u * b + 3f * v * u * u * c + u * u * u * d; }

        // ---- camera: smooth path through the shot poses
        void ApplyCamera(float t)
        {
            if (cam == null || shots == null || shots.Length == 0) return;
            Vector3 p0 = camStartPos; Quaternion r0 = camStartRot; float t0 = 0f;
            for (int i = 0; i < shots.Length; i++)
            {
                var s = shots[i]; if (s == null || s.pose == null) continue;
                if (t <= s.at)
                {
                    float u = S((t - t0) / Mathf.Max(.01f, s.at - t0));
                    cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, s.pose.position, u), Quaternion.Slerp(r0, s.pose.rotation, u));
                    return;
                }
                p0 = s.pose.position; r0 = s.pose.rotation; t0 = s.at;
            }
            cam.transform.SetPositionAndRotation(p0, r0);
        }

        // ---- rune glow (per-renderer material copies; shared materials untouched)
        void BuildGlows()
        {
            if (glows.Count > 0) return;
            AddGlows(ringRenderers, true);
            AddGlows(runeRenderers, false);
        }

        void AddGlows(Renderer[] list, bool ring)
        {
            if (list == null) return;
            for (int k = 0; k < list.Length; k++)
            {
                var r = list[k]; if (r == null) continue;
                var shared = r.sharedMaterials; var runtime = new Material[shared.Length];
                var from = new Color[shared.Length]; var to = new Color[shared.Length];
                bool any = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    var m = shared[i];
                    if (m == null || !m.HasProperty("_EmissionColor") || !(m.name.Contains("Rune") || m.name.Contains("Magic"))) { runtime[i] = m; continue; }
                    var copy = new Material(m) { name = m.name + " (Ruin III restored)" };
                    copy.EnableKeyword("_EMISSION");
                    copy.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    from[i] = m.IsKeywordEnabled("_EMISSION") ? m.GetColor("_EmissionColor") : Color.black;
                    to[i] = m.name.Contains("Violet") ? from[i] * violetBoost : gold * (ring ? ringEmission : runeEmission);
                    runtime[i] = copy; any = true;
                }
                if (!any) continue;
                r.materials = runtime;
                glows.Add(new Glow { renderer = r, shared = shared, runtime = runtime, from = from, to = to, ring = ring, ringIndex = k });
            }
        }

        void ApplyGlows(float t)
        {
            foreach (var g in glows)
            {
                float level;
                if (g.ring)
                {
                    float start = ringsAt + g.ringIndex * .45f;
                    level = S((t - start) / 1.1f) * (1f + .6f * Bump(t, start + .8f, start + 3.2f));
                }
                else level = S((t - runesAt) / 1.6f) * (1f + .35f * Bump(t, runesAt + 1.2f, runesAt + 3.4f));
                for (int i = 0; i < g.runtime.Length; i++)
                    if (g.runtime[i] != null && g.runtime[i] != g.shared[i]) g.runtime[i].SetColor("_EmissionColor", Color.LerpUnclamped(g.from[i], g.to[i], level));
            }
        }

        void ReleaseGlows()
        {
            foreach (var g in glows)
            {
                if (g.renderer != null) g.renderer.sharedMaterials = g.shared;
                for (int i = 0; i < g.runtime.Length; i++) if (g.runtime[i] != null && g.runtime[i] != g.shared[i]) Destroy(g.runtime[i]);
            }
            glows.Clear();
        }

        // ---- golden wave, flash and bursts
        void BuildEffects()
        {
            DestroyEffects();
            waves = new LineRenderer[2];
            for (int i = 0; i < waves.Length; i++)
            {
                var go = new GameObject("RestorationWave_" + (i + 1));
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true; lr.loop = true; lr.positionCount = 72;
                lr.sharedMaterial = waveMaterial; lr.textureMode = LineTextureMode.Tile;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.alignment = LineAlignment.TransformZ;
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // flat on the ground
                lr.enabled = false;
                waves[i] = lr;
            }
            var lightGo = new GameObject("RestorationFlash");
            lightGo.transform.SetParent(transform, false);
            if (platformCentre != null) lightGo.transform.position = platformCentre.position + Vector3.up * 3f;
            flash = lightGo.AddComponent<Light>();
            flash.type = LightType.Point; flash.color = gold; flash.range = 26f; flash.intensity = 0f; flash.shadows = LightShadows.None;

            int count = books != null ? books.Length : 0;
            trails = new TrailRenderer[count];
            for (int i = 0; i < count; i++)
            {
                if (books[i] == null || books[i].book == null || waveMaterial == null) continue;
                // Kept on the book between runs (a destroyed component lingers until the end of the frame).
                var tr = books[i].book.GetComponent<TrailRenderer>();
                if (tr == null) tr = books[i].book.gameObject.AddComponent<TrailRenderer>();
                tr.enabled = true;
                tr.sharedMaterial = waveMaterial; tr.time = .55f; tr.minVertexDistance = .05f;
                tr.widthMultiplier = .16f; tr.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(gold, 0f), new GradientColorKey(gold, 1f) }, new[] { new GradientAlphaKey(.85f, 0f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = grad;
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tr.receiveShadows = false;
                tr.emitting = false;
                trails[i] = tr;
            }
        }

        void DestroyEffects()
        {
            if (waves != null) foreach (var w in waves) if (w != null) Destroy(w.gameObject);
            waves = null;
            if (flash != null) Destroy(flash.gameObject);
            flash = null;
            if (trails != null) foreach (var tr in trails) if (tr != null) { tr.emitting = false; tr.Clear(); tr.enabled = false; }
            trails = null;
        }

        void ApplyWave(float t, float prev)
        {
            Vector3 c = platformCentre != null ? platformCentre.position : transform.position;
            if (waves != null)
                for (int i = 0; i < waves.Length; i++)
                {
                    var lr = waves[i]; if (lr == null) continue;
                    float u = (t - waveAt - i * .45f) / 2.4f;
                    bool on = u > 0f && u < 1f;
                    lr.enabled = on;
                    if (!on) continue;
                    float e = 1f - (1f - u) * (1f - u);
                    float r = Mathf.Lerp(.6f, waveRadius, e);
                    float a = (1f - u) * (i == 0 ? 1f : .7f);
                    lr.widthMultiplier = Mathf.Lerp(1.1f, .25f, u);
                    var col = gold; col.a = a; lr.startColor = col; lr.endColor = col;
                    for (int k = 0; k < lr.positionCount; k++)
                    {
                        float ang = k / (float)lr.positionCount * Mathf.PI * 2f;
                        lr.SetPosition(k, c + new Vector3(Mathf.Cos(ang) * r, .25f, Mathf.Sin(ang) * r));
                    }
                }
            if (flash != null) flash.intensity = 7f * Bump(t, waveAt, waveAt + 2.6f) + 2.5f * Bump(t, formationAt + formationSeconds - .6f, formationAt + formationSeconds + 1.6f);
            if (Crossed(prev, t, waveAt))
            {
                if (effects != null)
                {
                    effects.Emit(c + Vector3.up * .5f, gold, 110, 3.4f, 1.2f);
                    RadialBurst(c + Vector3.up * .35f, 120, 8.5f);
                    RadialBurst(c + Vector3.up * .6f, 80, 5.5f);
                    if (effects.atmosphere != null) effects.atmosphere.Surge(.18f, .3f, 2.8f);
                }
            }
            if (Crossed(prev, t, runesAt + .6f) && effects != null)
                foreach (var g in glows) if (!g.ring && g.renderer != null) effects.Emit(g.renderer.bounds.center, gold, 10, 1.2f, .3f);
        }

        /// <summary>Flat expanding ring of motes (the visible "wave" on the ground).</summary>
        void RadialBurst(Vector3 centre, int count, float speed)
        {
            if (effects == null || effects.burst == null) return;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, startColor = gold };
            for (int i = 0; i < count; i++)
            {
                float ang = i / (float)count * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                p.position = centre + dir * .4f;
                p.velocity = dir * speed * UnityEngine.Random.Range(.85f, 1.05f) + Vector3.up * UnityEngine.Random.Range(.1f, .6f);
                p.startSize = UnityEngine.Random.Range(.14f, .26f);
                p.startLifetime = UnityEngine.Random.Range(1.4f, 2.2f);
                effects.burst.Emit(p, 1);
            }
        }

        // ---- loose books: rise, swirl above the platform, fly to the reserved slots
        float LiftAt(int i) => booksLiftAt + .09f * i;
        float DepartAt(int i) => i < lateGroupStart ? firstDepartAt + .24f * i : lateDepartAt + .3f * (i - lateGroupStart);

        Vector3 OrbitPos(int i, float t)
        {
            Vector3 c = platformCentre != null ? platformCentre.position : transform.position;
            int n = Mathf.Max(1, books.Length);
            float radius = 2.2f + (i % 3) * .7f;
            float height = 2.2f + (i % 4) * .4f + Mathf.Sin(t * 1.7f + i) * .18f;
            float ang = (i / (float)n * 360f + t * 75f) * Mathf.Deg2Rad;
            return c + new Vector3(Mathf.Cos(ang) * radius, height, Mathf.Sin(ang) * radius);
        }

        static Quaternion OrbitRot(int i, float t) => Quaternion.Euler(t * 95f + i * 37f, t * 150f + i * 53f, t * 55f + i * 11f);

        void ApplyBooks(float t, float prev)
        {
            if (books == null) return;
            for (int i = 0; i < books.Length; i++)
            {
                var b = books[i]; if (b == null || b.book == null || b.slot == null) continue;
                float lift = LiftAt(i), orbit = lift + liftSeconds, depart = DepartAt(i), land = depart + flightSeconds;
                Vector3 pos; Quaternion rot; bool flying = t >= lift && t < land;
                if (t < lift) { pos = b.scatterPosition; rot = b.scatterRotation; }
                else if (t < orbit)
                {
                    float u = S((t - lift) / liftSeconds);
                    Vector3 target = OrbitPos(i, orbit);
                    pos = Bezier(b.scatterPosition, b.scatterPosition + Vector3.up * 1.8f, target + Vector3.up * .8f, target, u);
                    rot = Quaternion.Slerp(b.scatterRotation, OrbitRot(i, t), u);
                }
                else if (t < depart) { pos = OrbitPos(i, t); rot = OrbitRot(i, t); }
                else if (t < land)
                {
                    float v = (t - depart) / flightSeconds, u = S(v);
                    Vector3 start = OrbitPos(i, depart), end = b.slot.position, front = b.slot.rotation * Vector3.back;
                    pos = Bezier(start, start + Vector3.up * 1.4f, end + front * 1.8f + Vector3.up * .5f, end, u);
                    rot = Quaternion.Slerp(OrbitRot(i, t), b.slot.rotation, S(v * 1.35f - .25f));
                }
                else { pos = b.slot.position; rot = b.slot.rotation; }
                b.book.SetPositionAndRotation(pos, rot);
                float pop = t >= land ? Bump(t, land, land + .35f) : 0f;
                float air = t < lift || t >= land ? 0f : Mathf.Min(S((t - lift) / .6f), 1f - S((t - depart) / flightSeconds * 1.6f - .6f));
                b.book.localScale = Vector3.one * ((1f + (airborneScale - 1f) * air) * (1f + .18f * pop));

                if (trails != null && i < trails.Length && trails[i] != null) trails[i].emitting = flying && t > lift + .15f;
                if (effects != null && flying && t - lastDust[i] > .16f) { lastDust[i] = t; effects.Emit(pos, gold, 1, .25f, .05f); }
                if (Crossed(prev, t, lift) && effects != null) effects.Emit(b.scatterPosition, gold, 12, 1.4f, .25f);
                if (!arrived[i] && t >= land) { arrived[i] = true; if (prev >= 0f && prev < land && effects != null) effects.Emit(b.slot.position, gold, 16, 1.1f, .2f); }
            }
        }

        // ---- existing floating books -> calm ring above the platform
        Vector3 FormationLocalPos(int k, int n)
        {
            float a = (k + .5f) / n * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(a) * formationRadius, Mathf.Sin(a * 2f) * .25f, Mathf.Sin(a) * formationRadius);
        }

        Quaternion FormationLocalRot(int k, int n)
        {
            Vector3 p = FormationLocalPos(k, n); p.y = 0f;
            return Quaternion.LookRotation(-p.normalized, Vector3.up) * Quaternion.Euler(-formationTilt, 0f, 0f);
        }

        void ApplyFormation(float t)
        {
            if (floatingBooks == null || formationPivot == null || floatStartPos == null) return;
            int n = floatingBooks.Length;
            for (int k = 0; k < n; k++)
            {
                var f = floatingBooks[k]; if (f == null) continue;
                float u = S((t - formationAt - .16f * k) / formationSeconds);
                Vector3 target = formationPivot.TransformPoint(FormationLocalPos(k, n));
                Quaternion targetRot = formationPivot.rotation * FormationLocalRot(k, n);
                Vector3 pos = Vector3.Lerp(floatStartPos[k], target, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 1.1f;
                f.SetPositionAndRotation(pos, Quaternion.Slerp(floatStartRot[k], targetRot, u));
                f.localScale = floatStartScale[k] * Mathf.Lerp(1f, formationScale, u);
            }
        }

        // ---- ambient driver hand-over (no frame where both write the same transform)
        void TakeFloatingFromAmbient()
        {
            if (ambient == null || floatingBooks == null) return;
            var set = new HashSet<Transform>(floatingBooks);
            for (int i = ambient.items.Count - 1; i >= 0; i--)
            {
                var item = ambient.items[i];
                if (item == null || item.target == null || !set.Contains(item.target)) continue;
                if (!heldItems.Contains(item)) heldItems.Add(item);
                ambient.items.RemoveAt(i);
            }
        }

        void GiveFloatingToAmbient(float sway)
        {
            if (ambient == null) return;
            foreach (var item in heldItems)
            {
                if (item == null || item.target == null) continue;
                item.basePosition = item.target.localPosition;
                item.baseRotation = item.target.localRotation;
                item.swayDegrees = sway;
                if (!ambient.items.Contains(item)) ambient.items.Add(item);
            }
            heldItems.Clear();
        }

        void SetFloatingSway(float sway)
        {
            if (ambient == null || floatingBooks == null) return;
            var set = new HashSet<Transform>(floatingBooks);
            foreach (var item in ambient.items) if (item != null && item.target != null && set.Contains(item.target)) item.swayDegrees = sway;
        }

#if UNITY_EDITOR
        /// <summary>Editor framing helper: shows the cinematic frozen at time t (camera included). End with ResetToDormant().</summary>
        public void DeveloperPreview(float t)
        {
            if (!Application.isPlaying || Restored) return;
            if (!IsPlaying) Begin();
            Apply(t, t, true);
        }
#endif
    }
}
