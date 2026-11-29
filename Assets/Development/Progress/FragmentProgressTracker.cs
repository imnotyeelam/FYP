using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fyp.Development.Progress
{
    /// <summary>Scene-session fragment state. Other ruins can use the same explicit instance.</summary>
    public sealed class FragmentProgressTracker : MonoBehaviour
    {
        public const string Ruin01 = "Ruin01";
        public const string Ruin02 = "Ruin02";
        public const string Ruin03 = "Ruin03";

        readonly HashSet<string> collected = new HashSet<string>(StringComparer.Ordinal);
        public event Action<string> FragmentCollected;
        public event Action AllFragmentsCollected;
        /// <summary>Raised once when the Final Portal restoration ending has been reached (Ruin01 + Ruin02 only).</summary>
        public event Action MainStoryCompleted;

        /// <summary>Main story = both Final Portal fragments restored and the ending shown. Ruin03 is optional and never required.</summary>
        public bool IsMainStoryCompleted { get; private set; }

        public bool MarkMainStoryCompleted()
        {
            if (IsMainStoryCompleted || !HasFinalPortalFragments) return false;
            IsMainStoryCompleted = true;
            MainStoryCompleted?.Invoke();
            return true;
        }

        public int CollectedCount => collected.Count;
        public bool AllThreeCollected => collected.Count == 3;
        public bool HasFinalPortalFragments => HasFragment(Ruin01) && HasFragment(Ruin02);
        public string FinalPortalProgress =>
            ((HasFragment(Ruin01) ? 1 : 0) + (HasFragment(Ruin02) ? 1 : 0)) + "/2";
        public bool HasFragment(string id) => id != null && collected.Contains(id);
        public static bool IsKnownFragment(string id) => id == Ruin01 || id == Ruin02 || id == Ruin03;

        public bool TryCollect(string id)
        {
            if (!IsKnownFragment(id) || !collected.Add(id)) return false;
            FragmentCollected?.Invoke(id);
            if (collected.Count == 3) AllFragmentsCollected?.Invoke();
            return true;
        }
    }
}
