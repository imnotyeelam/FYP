using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fyp.Development.EnvironmentV2.Production;
using Fyp.Development.UI;

namespace Fyp.Development.Story
{
    /// <summary>Short story camera moves on the shared Main Camera. Takes it from the third-person follow camera,
    /// blends between anchors or turns in place, then hands it back. Also owns the full-screen fade and the
    /// cinematic Skip prompt.</summary>
    public sealed class StoryCamera : MonoBehaviour
    {
        public Camera cam;
        public CwpThirdPersonCamera follow;
        public Transform player;
        public TMP_FontAsset font;

        [Header("Built")]
        public Image fade;
        public TMP_Text skipPrompt;

        public bool HasCamera { get; private set; }
        public bool SkipRequested { get; set; }

        Vector3 savedPosition; Quaternion savedRotation; float savedFov; bool followWasEnabled;

        void Awake()
        {
            if (fade == null || skipPrompt == null) Build();
            // A scene that opens with the storybook starts fully black from its first rendered frame, so the world
            // is never seen before the first page (the director reveals it once the page is composed).
            var director = FindFirstObjectByType<StoryDirector>();
            SetFade(director != null && director.playOpeningOnStart ? 1f : 0f);
            ShowSkip(false);
        }

        public void Build()
        {
            var root = (RectTransform)transform;
            fade = StoryUi.Image("Fade", root, Vector2.zero, Vector2.one, null, new Color(0f, 0f, 0f, 0f));
            skipPrompt = StoryUi.Text("SkipPrompt", root, new Vector2(.78f, .015f), new Vector2(.985f, .055f), font, 19, new Color(1f, .97f, .9f, .6f), TextAlignmentOptions.BottomRight);
            skipPrompt.text = "Press [Space] or click to skip";
            skipPrompt.textWrappingMode = TextWrappingModes.NoWrap;
            skipPrompt.outlineWidth = .15f; skipPrompt.outlineColor = new Color32(40, 30, 20, 140);
        }

        public void SetFade(float a)
        {
            if (fade == null) return;
            fade.color = new Color(0f, 0f, 0f, a);
            fade.raycastTarget = a > .01f;
            fade.gameObject.SetActive(a > .001f);
        }

        public void ShowSkip(bool show) { if (skipPrompt != null) skipPrompt.gameObject.SetActive(show); if (show) SkipRequested = false; }

        public IEnumerator Fade(float to, float seconds)
        {
            float from = fade != null ? fade.color.a : 0f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(.01f, seconds)) { SetFade(Mathf.Lerp(from, to, StoryUi.Smooth(t))); yield return null; }
            SetFade(to);
        }

        /// <summary>Stops the follow camera and remembers the gameplay view.</summary>
        public void Take()
        {
            if (HasCamera || cam == null) return;
            HasCamera = true;
            savedPosition = cam.transform.position; savedRotation = cam.transform.rotation; savedFov = cam.fieldOfView;
            followWasEnabled = follow != null && follow.enabled;
            if (follow != null) follow.enabled = false;
        }

        /// <summary>Gives the camera back to the follow camera. behindPlayer resets it behind the player (opening).</summary>
        public IEnumerator Release(float seconds, bool behindPlayer)
        {
            if (!HasCamera) yield break;
            Vector3 toPos = savedPosition; Quaternion toRot = savedRotation;
            if (behindPlayer && follow != null && player != null)
            {
                follow.SetOrientation(player.eulerAngles.y, follow.defaultPitch);
                toPos = follow.EvaluatePose(player.position, player.eulerAngles.y, follow.defaultPitch, out _);
                toRot = Quaternion.LookRotation(player.position + Vector3.up * follow.height - toPos);
            }
            if (seconds > 0f) yield return Blend(toPos, toRot, savedFov, seconds);
            Restore(behindPlayer);
        }

        /// <summary>Gives the camera back behind the player, turned toward <paramref name="target"/> (the player is not rotated).</summary>
        public IEnumerator ReleaseFacing(Vector3 target, float seconds)
        {
            if (!HasCamera) yield break;
            if (follow == null || player == null) { yield return Release(seconds, false); yield break; }
            Vector3 d = target - player.position; d.y = 0f;
            float yaw = d.sqrMagnitude > .01f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : player.eulerAngles.y;
            follow.SetOrientation(yaw, follow.defaultPitch);
            Vector3 toPos = follow.EvaluatePose(player.position, yaw, follow.defaultPitch, out _);
            Quaternion toRot = Quaternion.LookRotation(player.position + Vector3.up * follow.height - toPos);
            if (seconds > 0f) yield return Blend(toPos, toRot, savedFov, seconds);
            Restore(false);
        }

        /// <summary>Immediate hand-back (skip / abort).</summary>
        public void Restore(bool behindPlayer)
        {
            if (!HasCamera) return;
            HasCamera = false;
            cam.fieldOfView = savedFov;
            if (follow != null)
            {
                if (behindPlayer && player != null) follow.SetOrientation(player.eulerAngles.y, follow.defaultPitch);
                follow.enabled = followWasEnabled || behindPlayer;
                follow.SnapToTarget();
            }
            if (!behindPlayer && follow == null) cam.transform.SetPositionAndRotation(savedPosition, savedRotation);
        }

        public void Place(Transform anchor)
        {
            if (anchor == null || cam == null) return;
            cam.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
        }

        /// <summary>Smooth move from the current pose. Stops early when SkipRequested and skippable.</summary>
        public IEnumerator Blend(Vector3 position, Quaternion rotation, float fov, float seconds, bool skippable = false, float easing = 1f)
        {
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; float f0 = cam.fieldOfView;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(.01f, seconds))
            {
                if (skippable && SkipRequested) yield break;
                // easing 1 = full ease in/out; lower values keep the camera moving at the ends (cinematic drifts).
                float e = Mathf.Lerp(t, StoryUi.Smooth(t), easing);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, position, e), Quaternion.Slerp(r0, rotation, e));
                cam.fieldOfView = Mathf.Lerp(f0, fov, e);
                yield return null;
            }
            cam.transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = fov;
        }

        public IEnumerator BlendTo(Transform anchor, float seconds, bool skippable = false)
        {
            if (anchor == null) yield break;
            yield return Blend(anchor.position, anchor.rotation, cam.fieldOfView, seconds, skippable);
        }

        /// <summary>Slow drift from one anchor to another with gentle easing that never comes to a stop.</summary>
        public IEnumerator Drift(Transform from, Transform to, float seconds, bool skippable)
        {
            if (from == null || to == null) yield break;
            Place(from);
            yield return Blend(to.position, to.rotation, cam.fieldOfView, seconds, skippable, .35f);
        }

        /// <summary>Turns from the current camera position toward a point (slight lift, optional zoom in degrees).</summary>
        public IEnumerator LookAt(Transform target, float seconds, float zoomDegrees, float lift = .8f)
        {
            if (target == null || cam == null) yield break;
            Vector3 position = cam.transform.position + Vector3.up * lift;
            Vector3 aim = target.position - position;
            if (aim.sqrMagnitude < .01f) yield break;
            yield return Blend(position, Quaternion.LookRotation(aim), Mathf.Max(20f, savedFov - zoomDegrees), seconds);
        }

        public static IEnumerator Wait(float seconds, Func<bool> stop = null)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end && (stop == null || !stop())) yield return null;
        }
    }
}
