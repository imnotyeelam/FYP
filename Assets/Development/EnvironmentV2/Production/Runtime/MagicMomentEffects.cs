using Fyp.Development.Progress;
using Fyp.Development.Recursion;
using UnityEngine;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>Visual Polish V3: short reward moments, all emitted from ONE shared particle system (cheap EmitParams)
    /// plus a brief atmosphere surge. Listens to existing events only; never grants, gates or changes progression.</summary>
    public sealed class MagicMomentEffects : MonoBehaviour
    {
        [Header("Sources (read only)")]
        public FragmentProgressTracker progress;
        public FinalPortalSequence finalPortal;
        public Ruin02FarmSimulation farm;
        public WorldMagicVisualController atmosphere;

        [Header("Emitter")]
        [Tooltip("Shared non-looping particle system used for every burst.")]
        public ParticleSystem burst;

        [Header("Fragments")]
        public Transform callingFragment;
        public Transform returningFragment;
        public Color callingColor = new Color(1f, .78f, .3f, 1f);
        public Color returningColor = new Color(.45f, .7f, 1f, 1f);
        [Range(0, 200)] public int fragmentParticles = 70;
        [Range(0f, .5f)] public float fragmentSurgeExposure = .12f;
        [Range(0f, .6f)] public float fragmentSurgeBloom = .15f;

        [Header("Final Portal")]
        [Range(0, 300)] public int portalParticlesPerColour = 110;
        [Range(0f, .5f)] public float portalSurgeExposure = .25f;
        [Range(0f, .6f)] public float portalSurgeBloom = .35f;
        [Range(.5f, 6f)] public float portalSurgeSeconds = 3f;

        [Header("Magic Farm")]
        public Color carrotColor = new Color(1f, .85f, .45f, 1f);
        [Range(0, 40)] public int carrotParticles = 12;
        [Range(0, 200)] public int farmCompleteParticles = 90;

        void OnEnable()
        {
            if (progress != null) progress.FragmentCollected += OnFragmentCollected;
            if (finalPortal != null) finalPortal.portalRestored += OnPortalRestored;
            if (farm != null) { farm.StepPresented += OnHarvestStep; farm.Completed += OnFarmCompleted; }
        }

        void OnDisable()
        {
            if (progress != null) progress.FragmentCollected -= OnFragmentCollected;
            if (finalPortal != null) finalPortal.portalRestored -= OnPortalRestored;
            if (farm != null) { farm.StepPresented -= OnHarvestStep; farm.Completed -= OnFarmCompleted; }
        }

        void OnFragmentCollected(string id)
        {
            bool calling = id == FragmentProgressTracker.Ruin01;
            if (!calling && id != FragmentProgressTracker.Ruin02) return;
            var at = calling ? callingFragment : returningFragment;
            if (at != null) Emit(at.position, calling ? callingColor : returningColor, fragmentParticles, 3.2f, .5f);
            if (atmosphere != null) atmosphere.Surge(fragmentSurgeExposure, fragmentSurgeBloom, 1.6f);
        }

        void OnPortalRestored(Vector3 focus)
        {
            Emit(focus, callingColor, portalParticlesPerColour, 6f, 1.6f);
            Emit(focus, returningColor, portalParticlesPerColour, 6f, 1.6f);
            if (atmosphere != null) atmosphere.Surge(portalSurgeExposure, portalSurgeBloom, portalSurgeSeconds);
        }

        void OnHarvestStep(HarvestStep step)
        {
            if (step == null || step.Phase != HarvestPhase.Return || !step.HasCrop || farm == null) return;
            var plot = farm.transform.Find($"Row{step.Row:00}/Plot{step.N:00}");
            if (plot != null) Emit(plot.position + Vector3.up * .35f, carrotColor, carrotParticles, 1.2f, .25f);
        }

        void OnFarmCompleted()
        {
            if (farm == null) return;
            var row = farm.transform.Find("Row02/Plot05");
            Emit((row != null ? row.position : farm.transform.position) + Vector3.up * .8f, carrotColor, farmCompleteParticles, 3.5f, 2.5f);
            if (atmosphere != null) atmosphere.Surge(fragmentSurgeExposure * .6f, fragmentSurgeBloom * .6f, 1.4f);
        }

        /// <summary>Spherical burst of soft motes that drift upward and fade (colour preserved per moment).</summary>
        public void Emit(Vector3 position, Color colour, int count, float speed, float radius)
        {
            if (burst == null || count <= 0) return;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, startColor = colour };
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere; dir.y = Mathf.Abs(dir.y) * .8f + .2f;
                p.position = position + dir * Random.Range(0f, radius);
                p.velocity = dir.normalized * speed * Random.Range(.35f, 1f);
                p.startSize = Random.Range(.08f, .18f);
                p.startLifetime = Random.Range(1.2f, 2.4f);
                burst.Emit(p, 1);
            }
        }
    }
}
