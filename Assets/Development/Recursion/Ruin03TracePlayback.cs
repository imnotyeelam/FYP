using System.Collections.Generic;

namespace Fyp.Development.Recursion
{
    public enum SimulationPhase { Ready, Calling, BaseCase, Returning, Complete }

    /// <summary>Ruin III Phase C: pure, step-by-step playback of a validated awakenMagic trace (no Unity, no timing).
    /// Owns the call stack, the awakened crystals and the phase; the Unity simulation only presents what this reports.
    /// Any inconsistency (a return that does not match the top frame, an awakening with no frame, a crystal outside 1..5
    /// or awakened twice) marks the playback inconsistent instead of throwing.</summary>
    public sealed class Ruin03TracePlayback
    {
        public const int CrystalCount = 5;

        readonly IList<SpellTraceEvent> trace;
        readonly List<int> stack = new List<int>();          // stack[Count - 1] is TOP
        readonly List<int> awakened = new List<int>();
        readonly List<bool> calledSelf = new List<bool>();   // per frame: has this frame already made a recursive call?
        bool baseCaseSeen;

        public int Index { get; private set; }               // next event to apply
        public SimulationPhase Phase { get; private set; } = SimulationPhase.Ready;
        public bool Consistent { get; private set; } = true;
        public string Problem { get; private set; } = "";
        public IReadOnlyList<int> Stack => stack;
        public IReadOnlyList<int> Awakened => awakened;
        public bool IsAwake(int crystal) => awakened.Contains(crystal);
        public int Count => trace?.Count ?? 0;
        public bool Finished => Index >= Count;
        public int Top => stack.Count > 0 ? stack[stack.Count - 1] : -1;

        public Ruin03TracePlayback(IList<SpellTraceEvent> trace)
        {
            this.trace = trace;
            if (trace == null || trace.Count == 0) Fail("empty trace");
        }

        /// <summary>Applies the next event and returns it. After the last event the phase becomes Complete
        /// (only when the stack is empty and crystals 1..5 are awake; otherwise the playback is inconsistent).</summary>
        public SpellTraceEvent Step()
        {
            var e = trace[Index++];
            switch (e.Kind)
            {
                case SpellTraceKind.Call:
                    if (baseCaseSeen) Fail("a call after the base case");   // accepted spells recurse linearly
                    if (calledSelf.Count > 0) calledSelf[calledSelf.Count - 1] = true;
                    stack.Add(e.N); calledSelf.Add(false);
                    Phase = SimulationPhase.Calling;
                    break;
                case SpellTraceKind.BaseCase:
                    if (Top != e.N) Fail($"base case for {e.N} while the top frame is {Top}");
                    baseCaseSeen = true; Phase = SimulationPhase.BaseCase;
                    break;
                case SpellTraceKind.Awaken:
                    if (stack.Count == 0 || Top != e.N) Fail($"crystal {e.Crystal} awakened outside its frame");
                    if (e.Crystal < 1 || e.Crystal > CrystalCount) Fail($"crystal {e.Crystal} does not exist");
                    else if (awakened.Contains(e.Crystal)) Fail($"crystal {e.Crystal} awakened twice");
                    awakened.Add(e.Crystal);
                    // A frame that never recursed is a base case (e.g. an extra n == 1 base case); otherwise this is the return phase.
                    Phase = calledSelf.Count > 0 && !calledSelf[calledSelf.Count - 1] ? SimulationPhase.BaseCase : SimulationPhase.Returning;
                    break;
                case SpellTraceKind.Return:
                    if (Top != e.N) Fail($"return from {e.N} while the top frame is {Top}");
                    if (stack.Count > 0) { stack.RemoveAt(stack.Count - 1); calledSelf.RemoveAt(calledSelf.Count - 1); }
                    Phase = SimulationPhase.Returning;
                    break;
            }
            if (Finished)
            {
                if (stack.Count != 0) Fail("frames left on the call stack");
                for (int k = 1; k <= CrystalCount; k++) if (awakened.Count != CrystalCount || awakened[k - 1] != k) { Fail("crystals not awakened 1..5 in order"); break; }
                if (Consistent) Phase = SimulationPhase.Complete;
            }
            return e;
        }

        void Fail(string why) { if (Consistent) { Consistent = false; Problem = why; } }

        public static string PhaseLabel(SimulationPhase p)
        {
            switch (p)
            {
                case SimulationPhase.Calling: return "Calling Phase";
                case SimulationPhase.BaseCase: return "Base Case";
                case SimulationPhase.Returning: return "Return Phase";
                case SimulationPhase.Complete: return "Complete";
                default: return "Preparing the spell";
            }
        }

        /// <summary>Player-facing description of an event (code in Cascadia Mono is applied by the view).</summary>
        public static string Describe(SpellTraceEvent e)
        {
            switch (e.Kind)
            {
                case SpellTraceKind.Call: return $"Calling awakenMagic({e.N})";
                case SpellTraceKind.BaseCase: return $"awakenMagic({e.N}) reaches the base case and stops calling";
                case SpellTraceKind.Awaken: return $"awakenMagic({e.N}) calls awakenCrystal({e.Crystal})";
                case SpellTraceKind.Return: return $"awakenMagic({e.N}) returns";
            }
            return "";
        }
    }
}
