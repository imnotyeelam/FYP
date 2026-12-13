using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fyp.Development.UI;

namespace Fyp.Development.Story
{
    /// <summary>Full-screen opening storybook played as a short cinematic: large illustrations at their own aspect
    /// ratio, edges feathered into the matching paper colour, slow drift, crossfades and narration near the bottom.
    /// Narration is typed out (StoryTypewriter); Space or a click reveals it, then turns the page. Nothing advances by itself.</summary>
    public sealed class StorybookView : MonoBehaviour
    {
        public TMP_FontAsset font;
        public Color background = new Color(.957f, .918f, .835f, 1f);
        [Range(0f, .1f)] public float driftZoom = .03f;
        [Tooltip("Typewriter speed.")] [Min(5f)] public float charactersPerSecond = 40f;
        [Min(4f)] public float driftSeconds = 18f;
        [Range(.02f, .25f)] public float featherX = .075f, featherY = .11f;

        [Header("Built")]
        public CanvasGroup group;
        public Image backgroundImage;
        public RawImage imageA, imageB, feather;
        public TMP_Text narrationText;
        [UnityEngine.Serialization.FormerlySerializedAs("skipPrompt")] public TMP_Text prompt;

        public bool IsShowing { get; private set; }
        public bool Skipped { get; private set; }

        RawImage current;
        float pageStarted;
        Texture2D featherTexture;

        void Awake()
        {
            if (group == null) Build();
            EnsureFeather();
            if (!IsShowing) gameObject.SetActive(false);
        }

        void OnDestroy() { if (featherTexture != null) Destroy(featherTexture); }

        public void Build()
        {
            var root = (RectTransform)transform;
            group = StoryUi.Get<CanvasGroup>(gameObject);
            backgroundImage = StoryUi.Image("Background", root, Vector2.zero, Vector2.one, null, background);
            backgroundImage.raycastTarget = true;
            var frame = StoryUi.Rect("IllustrationArea", root, new Vector2(.012f, .125f), new Vector2(.988f, .995f));
            imageA = Illustration("IllustrationA", frame);
            imageB = Illustration("IllustrationB", frame);
            feather = Illustration("FeatherEdge", frame); // above both illustrations, tinted with the paper colour
            feather.rectTransform.localScale = Vector3.one * 1.04f; // covers the slow zoom as well
            narrationText = StoryUi.Text("Narration", root, new Vector2(.12f, .03f), new Vector2(.88f, .125f), font, 34, FypUiTheme.Ink, TextAlignmentOptions.Center);
            narrationText.enableAutoSizing = true; narrationText.fontSizeMin = 24; narrationText.fontSizeMax = 34;
            prompt = StoryUi.Text("ContinuePrompt", root, new Vector2(.80f, .012f), new Vector2(.985f, .045f), font, 18, new Color(.36f, .29f, .23f, .55f), TextAlignmentOptions.BottomRight);
            prompt.text = StoryTypewriter.RevealPrompt;
            prompt.textWrappingMode = TextWrappingModes.NoWrap;
        }

        static RawImage Illustration(string name, RectTransform frame)
        {
            var rt = StoryUi.Rect(name, frame, Vector2.zero, Vector2.one);
            var img = StoryUi.Get<RawImage>(rt.gameObject);
            img.raycastTarget = false;
            var fit = StoryUi.Get<AspectRatioFitter>(rt.gameObject);
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            return img;
        }

        // Runtime-generated feather mask: transparent centre, paper colour toward the edges (no asset changes).
        void EnsureFeather()
        {
            if (feather == null || featherTexture != null) return;
            const int w = 320, h = 180;
            featherTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "StorybookFeather" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + .5f) / w, v = (y + .5f) / h;
                    float dx = Mathf.Min(u, 1f - u) / featherX, dy = Mathf.Min(v, 1f - v) / featherY;
                    // Soft rounded falloff: combine both axes so the corners dissolve too.
                    float inside = Mathf.Clamp01(Mathf.Min(dx, dy)) * Mathf.Clamp01(Mathf.Sqrt(Mathf.Clamp01(dx) * Mathf.Clamp01(dy)) * 1.15f);
                    float a = 1f - StoryUi.Smooth(inside);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            featherTexture.SetPixels32(px);
            featherTexture.Apply(false, true);
            feather.texture = featherTexture;
            SetPaper(background);
        }

        void SetPaper(Color c)
        {
            if (backgroundImage != null) backgroundImage.color = c;
            if (feather != null) feather.color = new Color(c.r, c.g, c.b, 1f);
        }

        /// <summary>Shows every page: crossfade, then the narration is typed out. Space or a click reveals the narration, then
        /// turns to the next illustration. Nothing advances by itself and the book cannot be skipped.</summary>
        public IEnumerator Run(StoryPage[] pages)
        {
            Skipped = false;
            if (pages == null || pages.Length == 0) yield break;
            IsShowing = true;
            gameObject.SetActive(true);
            EnsureFeather();
            group.alpha = 0f; group.interactable = false; group.blocksRaycasts = true;
            imageA.color = imageB.color = new Color(1f, 1f, 1f, 0f);
            narrationText.text = "";
            prompt.text = "";
            current = imageB;
            for (int page = 0; page < pages.Length; page++)
            {
                var turn = Turn(pages, page, page == 0);
                while (turn.MoveNext()) { Drift(); yield return turn.Current; }
                yield return StoryTypewriter.Present(narrationText, pages[page].narration, prompt, charactersPerSecond, Drift);
            }
        }

        /// <summary>True once the current page is fully opaque (the first page has finished fading in).</summary>
        public bool PageVisible => IsShowing && group != null && group.alpha >= .999f;

        /// <summary>Hides the book (the director fades to black first).</summary>
        public void Close()
        {
            IsShowing = false;
            group.alpha = 0f; group.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        IEnumerator Turn(StoryPage[] pages, int page, bool first)
        {
            var p = pages[page];
            var outgoing = current;
            var incoming = current == imageA ? imageB : imageA;
            incoming.texture = p.image;
            float aspect = p.image != null ? (float)p.image.width / p.image.height : 16f / 9f;
            incoming.GetComponent<AspectRatioFitter>().aspectRatio = aspect;
            var featherFit = feather != null ? feather.GetComponent<AspectRatioFitter>() : null;
            if (featherFit != null) featherFit.aspectRatio = aspect;
            incoming.rectTransform.localScale = Vector3.one;
            incoming.rectTransform.anchoredPosition = Vector2.zero;
            incoming.transform.SetSiblingIndex(1); // incoming above outgoing, both below the feather
            current = incoming;
            pageStarted = Time.unscaledTime;
            Color paperFrom = backgroundImage != null ? backgroundImage.color : background;
            Color paperTo = p.paper.a > 0f ? p.paper : background;
            float seconds = first ? 1.2f : 1.1f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                float e = StoryUi.Smooth(t);
                if (first) group.alpha = e;
                incoming.color = new Color(1f, 1f, 1f, e);
                if (!first) outgoing.color = new Color(1f, 1f, 1f, 1f - e);
                SetPaper(Color.Lerp(paperFrom, paperTo, e));
                // The previous narration fades out with its illustration; the typewriter writes the new one.
                narrationText.alpha = first ? 0f : Mathf.Clamp01(1f - t * 2f);
                if (prompt != null) prompt.alpha = narrationText.alpha;
                yield return null;
            }
            group.alpha = 1f;
            incoming.color = Color.white;
            outgoing.color = new Color(1f, 1f, 1f, 0f);
            SetPaper(paperTo);
            narrationText.text = "";
            narrationText.alpha = 1f;
            if (prompt != null) prompt.alpha = 1f;
        }

        // Slow zoom and a few pixels of drift, kept inside the feathered edge.
        void Drift()
        {
            if (current == null) return;
            float t = Mathf.Clamp01((Time.unscaledTime - pageStarted) / driftSeconds);
            float e = Mathf.Lerp(t, StoryUi.Smooth(t), .5f);
            current.rectTransform.localScale = Vector3.one * (1f + driftZoom * e);
            current.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(t * Mathf.PI) * 6f, e * 4f);
        }
    }
}
