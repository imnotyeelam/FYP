// Ruin III Phase B: targeted tests for the restricted spell parser / interpreter (pure model; no scene, assets or AI touched).
// Run: Tools/FYP/Ruin III/Run Spell Validator Tests  (or call Ruin03SpellValidatorTests.Run()).
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Fyp.Development.Recursion.EditorTools
{
    public static class Ruin03SpellValidatorTests
    {
        static readonly (string name, string code, SpellVerdict expect)[] Cases =
        {
            // ---------- correct, including reasonable alternatives
            ("reference", "void awakenMagic(int n) {\n    if (n == 0) {\n        return;\n    }\n\n    awakenMagic(n - 1);\n    awakenCrystal(n);\n}", SpellVerdict.Correct),
            ("no braces, one line", "void awakenMagic(int n){if(n==0)return;awakenMagic(n-1);awakenCrystal(n);}", SpellVerdict.Correct),
            ("n <= 0 base", "void awakenMagic(int n) { if (n <= 0) return; awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.Correct),
            ("n < 1 base", "void awakenMagic(int n) { if (n < 1) { return; } awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.Correct),
            ("guarded n > 0", "void awakenMagic(int n) {\n  if (n > 0) {\n    awakenMagic(n - 1);\n    awakenCrystal(n);\n  }\n}", SpellVerdict.Correct),
            ("if-else", "void awakenMagic(int n) { if (n == 0) { return; } else { awakenMagic(n - 1); awakenCrystal(n); } }", SpellVerdict.Correct),
            ("!n truthiness", "void awakenMagic(int n) { if (!n) return; awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.Correct),
            ("0 == n, other param name", "void awakenMagic(int count) { if (0 == count) return; awakenMagic(count - 1); awakenCrystal(count); }", SpellVerdict.Correct),
            ("comments + blank lines", "// awaken all\nvoid awakenMagic(int n)\n{\n    /* base case */\n    if (n == 0)\n        return;\n\n    awakenMagic(n - 1); // smaller problem first\n    awakenCrystal(n);\n}", SpellVerdict.Correct),
            ("extra base n == 1 (literal allowed when correct)", "void awakenMagic(int n) { if (n == 0) return; if (n == 1) { awakenCrystal(1); return; } awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.Correct),
            ("tabs and CRLF", "void awakenMagic(int n)\r\n{\r\n\tif (n == 0)\r\n\t\treturn;\r\n\tawakenMagic(n - 1);\r\n\tawakenCrystal(n);\r\n}\r\n", SpellVerdict.Correct),

            // ---------- incorrect ordering
            ("pre-order (descending)", "void awakenMagic(int n) { if (n == 0) return; awakenCrystal(n); awakenMagic(n - 1); }", SpellVerdict.DescendingOrder),

            // ---------- missing / wrong base case, infinite recursion
            ("missing base case", "void awakenMagic(int n) { awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.MissingBaseCase),
            ("base case never reached (n == 1)", "void awakenMagic(int n) { if (n == 1) { awakenCrystal(n); return; } awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.InfiniteRecursion),
            ("same argument", "void awakenMagic(int n) { if (n == 0) return; awakenMagic(n); awakenCrystal(n); }", SpellVerdict.InfiniteRecursion),
            ("growing argument", "void awakenMagic(int n) { if (n == 0) return; awakenMagic(n + 1); awakenCrystal(n); }", SpellVerdict.InfiniteRecursion),
            ("base case awakens", "void awakenMagic(int n) { if (n == 0) { awakenCrystal(n); return; } awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.BaseCaseAwakens),
            ("off by one (n - 2)", "void awakenMagic(int n) { if (n <= 0) return; awakenMagic(n - 2); awakenCrystal(n); }", SpellVerdict.WrongCrystals),

            // ---------- hard-coded / loops / no recursion
            ("hard-coded sequence", "void awakenMagic(int n) { awakenCrystal(1); awakenCrystal(2); awakenCrystal(3); awakenCrystal(4); awakenCrystal(5); }", SpellVerdict.NoRecursion),
            ("hard-coded with dummy recursion", "void awakenMagic(int n) { if (n == 0) return; if (n == 5) { awakenCrystal(1); awakenCrystal(2); awakenCrystal(3); awakenCrystal(4); awakenCrystal(5); return; } awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.HardCoded),
            ("for loop", "void awakenMagic(int n) { for (int i = 1; i <= n; i++) awakenCrystal(i); }", SpellVerdict.LoopNotAllowed),
            ("while loop", "void awakenMagic(int n) { while (n > 0) { awakenCrystal(n); } }", SpellVerdict.LoopNotAllowed),
            ("never awakens", "void awakenMagic(int n) { if (n == 0) return; awakenMagic(n - 1); }", SpellVerdict.WrongCrystals),

            // ---------- malformed syntax / unsupported
            ("empty", "   \n  ", SpellVerdict.Empty),
            ("missing semicolon", "void awakenMagic(int n) { if (n == 0) return; awakenMagic(n - 1) awakenCrystal(n); }", SpellVerdict.SyntaxError),
            ("unclosed brace", "void awakenMagic(int n) { if (n == 0) { return; awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.SyntaxError),
            ("assignment in condition", "void awakenMagic(int n) { if (n = 0) return; awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.SyntaxError),
            ("wrong name", "void awaken(int n) { if (n == 0) return; awaken(n - 1); awakenCrystal(n); }", SpellVerdict.WrongSignature),
            ("wrong case helper", "void awakenMagic(int n) { if (n == 0) return; awakenMagic(n - 1); AwakenCrystal(n); }", SpellVerdict.UnsupportedFeature),
            ("decrement operator", "void awakenMagic(int n) { if (n == 0) return; awakenMagic(--n); awakenCrystal(n); }", SpellVerdict.UnsupportedFeature),
            ("extra variable", "void awakenMagic(int n) { int k = n; if (k == 0) return; awakenMagic(k - 1); awakenCrystal(k); }", SpellVerdict.UnsupportedFeature),
            ("include line", "#include <iostream>\nvoid awakenMagic(int n) { if (n == 0) return; awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.UnsupportedFeature),
            ("stray ; after if", "void awakenMagic(int n) { if (n == 0); return; awakenMagic(n - 1); awakenCrystal(n); }", SpellVerdict.SyntaxError),
        };

        [MenuItem("Tools/FYP/Ruin III/Run Spell Validator Tests")]
        public static string Run()
        {
            var sb = new StringBuilder(); int pass = 0, fail = 0;
            foreach (var (name, code, expect) in Cases)
            {
                var r = Ruin03SpellLanguage.Validate(code);
                bool ok = r.Verdict == expect;
                if (ok) pass++; else fail++;
                sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  {name}: {r.Verdict}{(ok ? "" : " (expected " + expect + ")")}  | {r.Message}");
            }
            // limits: never freeze or overflow the stack
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var deep = Ruin03SpellLanguage.Validate("void awakenMagic(int n) { if (" + new string('(', 3000) + "n" + new string(')', 3000) + " == 0) return; awakenMagic(n - 1); awakenCrystal(n); }");
            Check(sb, ref pass, ref fail, "deep nesting rejected", deep.Verdict == SpellVerdict.TooLong || deep.Verdict == SpellVerdict.SyntaxError, deep.Verdict.ToString());
            var big = Ruin03SpellLanguage.Validate(new string(' ', 5000) + "void awakenMagic(int n) {}");
            Check(sb, ref pass, ref fail, "input length limit", big.Verdict == SpellVerdict.TooLong, big.Verdict.ToString());
            var nested = Ruin03SpellLanguage.Validate("void awakenMagic(int n) { " + Repeat("if (n >= 0) { ", 60) + "awakenCrystal(n);" + new string('}', 60) + " }");
            Check(sb, ref pass, ref fail, "deep block nesting rejected", nested.Verdict == SpellVerdict.SyntaxError, nested.Verdict.ToString());
            var inf = Ruin03SpellLanguage.Validate("void awakenMagic(int n) { awakenMagic(n); awakenCrystal(n); }");
            Check(sb, ref pass, ref fail, "infinite recursion stops at depth limit", inf.Verdict == SpellVerdict.MissingBaseCase && inf.Trace.Count < 200, inf.Verdict + " trace=" + inf.Trace.Count);
            var fan = Ruin03SpellLanguage.Validate("void awakenMagic(int n) { if (n == 0) return; awakenMagic(n - 1); awakenMagic(n - 1); awakenMagic(n - 1); awakenCrystal(n); }");
            Check(sb, ref pass, ref fail, "exponential fan-out bounded", fan.Verdict != SpellVerdict.Correct, fan.Verdict.ToString());
            Check(sb, ref pass, ref fail, "all limit cases < 1 s", sw.ElapsedMilliseconds < 1000, sw.ElapsedMilliseconds + " ms");

            // trace for Phase C (reference, n = 5): calls 5..0, one base case, awaken 1..5 during returns
            var ok5 = Ruin03SpellLanguage.Validate(Cases[0].code);
            var calls = new List<int>(); var awaken = new List<int>(); int bases = 0, returns = 0; bool awakenAfterBase = true, seenBase = false;
            foreach (var e in ok5.Trace)
            {
                if (e.Kind == SpellTraceKind.Call) calls.Add(e.N);
                if (e.Kind == SpellTraceKind.BaseCase) { bases++; seenBase = true; }
                if (e.Kind == SpellTraceKind.Awaken) { awaken.Add(e.Crystal); if (!seenBase) awakenAfterBase = false; }
                if (e.Kind == SpellTraceKind.Return) returns++;
            }
            Check(sb, ref pass, ref fail, "trace n=5: calls 5..0", string.Join(",", calls) == "5,4,3,2,1,0", string.Join(",", calls));
            Check(sb, ref pass, ref fail, "trace n=5: one base case, 6 returns", bases == 1 && returns == 6, $"bases={bases} returns={returns}");
            Check(sb, ref pass, ref fail, "trace n=5: awaken 1..5 after the base case", string.Join(",", awaken) == "1,2,3,4,5" && awakenAfterBase, string.Join(",", awaken));

            string summary = $"Ruin III spell validator: {pass} passed, {fail} failed";
            sb.Insert(0, summary + "\n");
            if (fail == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
            return sb.ToString();
        }

        static string Repeat(string s, int n) { var b = new StringBuilder(); for (int i = 0; i < n; i++) b.Append(s); return b.ToString(); }
        static void Check(StringBuilder sb, ref int pass, ref int fail, string name, bool ok, string detail)
        { if (ok) pass++; else fail++; sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})"); }
    }
}
