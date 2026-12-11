using System;
using System.Collections.Generic;
using System.Text;

namespace Fyp.Development.Recursion
{
    // Ruin III "The Guardian's Trial": a restricted C++-style teaching language for one recursive function.
    // Pure model (no Unity, no AI). Player text is parsed into a small syntax tree and interpreted under strict limits;
    // it is never compiled or executed natively.
    //
    // Supported subset:
    //   void awakenMagic(int <param>) { <statements> }        exactly one function, any parameter name
    //   { ... }  if (cond) stmt [else stmt]  return;  ;  awakenMagic(expr);  awakenCrystal(expr);
    //   expressions: integer literals, the parameter, + - * / %, ( ), == != < <= > >=, && || !, integer truthiness
    //   // and /* */ comments; any formatting.
    //   Rejected: loops, goto, variables/assignment, other functions or calls, preprocessor lines.

    public enum SpellTraceKind { Call, BaseCase, Awaken, Return }

    /// <summary>One step of an execution, for the Phase C crystal simulation.</summary>
    public readonly struct SpellTraceEvent
    {
        public readonly SpellTraceKind Kind;
        public readonly int N, Depth, Crystal;
        public SpellTraceEvent(SpellTraceKind kind, int n, int depth, int crystal = 0) { Kind = kind; N = n; Depth = depth; Crystal = crystal; }
        public override string ToString() => Kind == SpellTraceKind.Awaken ? $"{new string(' ', Depth * 2)}awakenCrystal({Crystal})" :
            Kind == SpellTraceKind.Call ? $"{new string(' ', Depth * 2)}awakenMagic({N})" :
            Kind == SpellTraceKind.BaseCase ? $"{new string(' ', Depth * 2)}base case (n = {N})" : $"{new string(' ', Depth * 2)}return from awakenMagic({N})";
    }

    public enum SpellVerdict
    {
        Correct, Empty, TooLong, SyntaxError, WrongSignature, LoopNotAllowed, UnsupportedFeature, HardCoded,
        NoRecursion, InfiniteRecursion, TooManyOperations, RuntimeError, MissingBaseCase, WrongCrystals, DescendingOrder,
        AwakenBeforeReturn, WrongOrder, BaseCaseAwakens
    }

    public sealed class SpellResult
    {
        public SpellVerdict Verdict;
        public string Message = "";        // player-facing, guiding (never the solution)
        public int Line;                    // 1-based source line for syntax errors, 0 if none
        public int FailingN = -1;           // the test input that exposed the problem
        public List<int> Awakened = new List<int>();
        public List<SpellTraceEvent> Trace = new List<SpellTraceEvent>();   // trace for n = 5 when correct (Phase C), else the failing run
        public bool IsCorrect => Verdict == SpellVerdict.Correct;
    }

    public static class Ruin03SpellLanguage
    {
        public const string FunctionName = "awakenMagic", HelperName = "awakenCrystal";
        public const int MaxSourceLength = 4000, MaxDepth = 40, MaxOperations = 5000, SimulationN = 5;
        public static readonly int[] TestInputs = { 0, 1, 2, 3, 4, 5, 7 };   // 7 is a hidden check against sequences hard-coded up to 5

        // ------------------------------------------------------------------ lexer
        enum T { Ident, Number, Sym, End }
        struct Tok { public T Type; public string Text; public int Line; public override string ToString() => Type == T.End ? "end of code" : $"'{Text}'"; }

        sealed class SpellError : Exception
        {
            public readonly SpellVerdict Verdict; public readonly int Line;
            public SpellError(SpellVerdict v, int line, string msg) : base(msg) { Verdict = v; Line = line; }
        }

        static readonly string[] Symbols = { "&&", "||", "==", "!=", "<=", ">=", "++", "--", "+=", "-=", "<<", ">>", "->", "::",
            "{", "}", "(", ")", ";", ",", "+", "-", "*", "/", "%", "<", ">", "=", "!", "[", "]", ".", "&", "|", "#", "?", ":", "\"", "'" };

        static List<Tok> Lex(string src)
        {
            var toks = new List<Tok>(); int i = 0, line = 1;
            while (i < src.Length)
            {
                char c = src[i];
                if (c == '\n') { line++; i++; continue; }
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '/') { while (i < src.Length && src[i] != '\n') i++; continue; }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '*')
                {
                    int start = line; i += 2;
                    while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/')) { if (src[i] == '\n') line++; i++; }
                    if (i + 1 >= src.Length) throw new SpellError(SpellVerdict.SyntaxError, start, "A /* comment */ is never closed with */.");
                    i += 2; continue;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int s = i; while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) i++;
                    toks.Add(new Tok { Type = T.Ident, Text = src.Substring(s, i - s), Line = line }); continue;
                }
                if (char.IsDigit(c))
                {
                    int s = i; while (i < src.Length && char.IsDigit(src[i])) i++;
                    if (i < src.Length && (char.IsLetter(src[i]) || src[i] == '.')) throw new SpellError(SpellVerdict.SyntaxError, line, "Only whole numbers such as 0 or 1 can be used here.");
                    if (i - s > 6) throw new SpellError(SpellVerdict.SyntaxError, line, "That number is far too large for this spell.");
                    toks.Add(new Tok { Type = T.Number, Text = src.Substring(s, i - s), Line = line }); continue;
                }
                string sym = null;
                foreach (var s in Symbols) if (string.CompareOrdinal(src, i, s, 0, s.Length) == 0) { sym = s; break; }
                if (sym == null) throw new SpellError(SpellVerdict.SyntaxError, line, $"The character '{c}' is not part of the spell language.");
                if (sym == "#") throw new SpellError(SpellVerdict.UnsupportedFeature, line, "#include and other # lines are not needed: write only the function.");
                if (sym == "\"" || sym == "'") throw new SpellError(SpellVerdict.UnsupportedFeature, line, "Text and characters are not used in this spell: only whole numbers.");
                toks.Add(new Tok { Type = T.Sym, Text = sym, Line = line }); i += sym.Length;
            }
            toks.Add(new Tok { Type = T.End, Text = "", Line = line });
            return toks;
        }

        // ------------------------------------------------------------------ syntax tree
        abstract class Expr { public int Line; }
        sealed class Num : Expr { public int Value; }
        sealed class Param : Expr { }
        sealed class Unary : Expr { public string Op; public Expr A; }
        sealed class Binary : Expr { public string Op; public Expr A, Bx; }

        abstract class Stmt { public int Line; }
        sealed class Block : Stmt { public List<Stmt> Body = new List<Stmt>(); }
        sealed class If : Stmt { public Expr Cond; public Stmt Then, Else; }
        sealed class Return : Stmt { }
        sealed class Empty : Stmt { }
        sealed class Call : Stmt { public bool Recursive; public Expr Arg; }

        sealed class Program { public string ParamName; public Block Body; }

        // ------------------------------------------------------------------ parser (recursive descent)
        sealed class Parser
        {
            readonly List<Tok> t; int p; string param; int nest;
            const int MaxNesting = 48;   // guards the C# stack against inputs such as ((((((...
            void Enter(int line) { if (++nest > MaxNesting) throw new SpellError(SpellVerdict.SyntaxError, line, "The spell is nested far too deeply. Simplify the brackets and blocks."); }
            public Parser(List<Tok> toks) { t = toks; }
            Tok Peek => t[p];
            Tok Next() => t[p++];
            bool IsSym(string s) => Peek.Type == T.Sym && Peek.Text == s;
            bool IsWord(string s) => Peek.Type == T.Ident && Peek.Text == s;
            void Expect(string s, string what)
            {
                if (!IsSym(s)) throw new SpellError(SpellVerdict.SyntaxError, Peek.Line, $"Expected {what} but found {Peek}.");
                p++;
            }

            public Program ParseProgram()
            {
                if (Peek.Type == T.End) throw new SpellError(SpellVerdict.Empty, 1, "Write the complete awakenMagic function.");
                if (!IsWord("void")) throw new SpellError(SpellVerdict.WrongSignature, Peek.Line,
                    "Start with the function header: return type void, the name awakenMagic and one int parameter.");
                p++;
                if (Peek.Type != T.Ident) throw new SpellError(SpellVerdict.WrongSignature, Peek.Line, "The function needs a name after void.");
                var name = Next();
                if (name.Text != FunctionName) throw new SpellError(SpellVerdict.WrongSignature, name.Line,
                    $"The Guardian only answers to a function named {FunctionName} (found '{name.Text}'). Names are case-sensitive.");
                Expect("(", "'(' after the function name");
                if (!IsWord("int")) throw new SpellError(SpellVerdict.WrongSignature, Peek.Line, "The function takes exactly one parameter of type int, for example (int n).");
                p++;
                if (Peek.Type != T.Ident || IsKeyword(Peek.Text)) throw new SpellError(SpellVerdict.WrongSignature, Peek.Line, "Give the int parameter a name, for example n.");
                param = Next().Text;
                if (IsSym(",")) throw new SpellError(SpellVerdict.WrongSignature, Peek.Line, "This spell needs only one parameter.");
                Expect(")", "')' to close the parameter list");
                if (!IsSym("{")) throw new SpellError(SpellVerdict.SyntaxError, Peek.Line, "The function body must start with '{'.");
                var body = (Block)ParseBlock();
                if (Peek.Type != T.End)
                {
                    if (IsWord("void") || IsWord("int")) throw new SpellError(SpellVerdict.UnsupportedFeature, Peek.Line, "Write only one function: awakenCrystal is already provided by the Guardian.");
                    throw new SpellError(SpellVerdict.SyntaxError, Peek.Line, $"Unexpected {Peek} after the end of the function. Check your braces.");
                }
                return new Program { ParamName = param, Body = body };
            }

            static bool IsKeyword(string s) => s == "if" || s == "else" || s == "return" || s == "int" || s == "void" || s == "for" || s == "while" || s == "do";

            Stmt ParseBlock()
            {
                int line = Peek.Line; Expect("{", "'{'"); var b = new Block { Line = line };
                while (!IsSym("}"))
                {
                    if (Peek.Type == T.End) throw new SpellError(SpellVerdict.SyntaxError, line, "A '{' opened here is never closed with '}'.");
                    b.Body.Add(ParseStatement());
                }
                p++; return b;
            }

            Stmt ParseStatement()
            {
                var tok = Peek; Enter(tok.Line);
                try { return ParseStatementCore(tok); } finally { nest--; }
            }

            Stmt ParseStatementCore(Tok tok)
            {
                if (IsSym("{")) return ParseBlock();
                if (IsSym(";")) { p++; return new Empty { Line = tok.Line }; }
                if (tok.Type == T.Ident)
                {
                    switch (tok.Text)
                    {
                        case "for": case "while": case "do":
                            throw new SpellError(SpellVerdict.LoopNotAllowed, tok.Line, "Loops are not allowed in this trial: let the function call itself instead.");
                        case "goto": case "switch": case "case": case "break": case "continue":
                            throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, $"'{tok.Text}' is not part of this spell. Use if, return and calls.");
                        case "int": case "auto": case "long": case "bool": case "const": case "static": case "unsigned":
                            throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, "Extra variables are not needed: use only the parameter.");
                        case "void":
                            throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, "Write only one function. Check that every '{' has a matching '}'.");
                        case "else":
                            throw new SpellError(SpellVerdict.SyntaxError, tok.Line, "This else has no matching if just before it.");
                        case "return":
                            p++;
                            if (!IsSym(";")) throw new SpellError(SpellVerdict.SyntaxError, Peek.Line, "A void function returns nothing: write return; on its own.");
                            p++; return new Return { Line = tok.Line };
                        case "if":
                            p++; Expect("(", "'(' after if");
                            var cond = ParseExpr(); Expect(")", "')' to close the if condition");
                            if (IsSym(";")) throw new SpellError(SpellVerdict.SyntaxError, Peek.Line, "Remove the ';' straight after if (...): it ends the if before its statement.");
                            var then = ParseStatement(); Stmt els = null;
                            if (IsWord("else")) { p++; els = ParseStatement(); }
                            return new If { Line = tok.Line, Cond = cond, Then = then, Else = els };
                    }
                    if (tok.Text == param)
                        throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, $"Do not change {param} directly: pass a new value in the recursive call instead.");
                    p++;
                    if (!IsSym("(")) throw new SpellError(SpellVerdict.SyntaxError, tok.Line, $"'{tok.Text}' is not something this spell knows. Did you mean a function call?");
                    bool recursive = tok.Text == FunctionName;
                    if (!recursive && tok.Text != HelperName)
                    {
                        string hint = tok.Text.Equals(FunctionName, StringComparison.OrdinalIgnoreCase) || tok.Text.Equals(HelperName, StringComparison.OrdinalIgnoreCase)
                            ? " Names are case-sensitive." : "";
                        throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, $"Only {FunctionName}(...) and {HelperName}(...) can be called (found '{tok.Text}').{hint}");
                    }
                    p++;
                    if (IsSym(")")) throw new SpellError(SpellVerdict.SyntaxError, tok.Line, $"{tok.Text} needs one whole-number argument inside the brackets.");
                    var arg = ParseExpr();
                    if (IsSym(",")) throw new SpellError(SpellVerdict.SyntaxError, tok.Line, $"{tok.Text} takes exactly one argument.");
                    Expect(")", $"')' to close the call to {tok.Text}");
                    if (!IsSym(";")) throw new SpellError(SpellVerdict.SyntaxError, tok.Line, "Each call statement must end with ';'.");
                    p++;
                    return new Call { Line = tok.Line, Recursive = recursive, Arg = arg };
                }
                throw new SpellError(SpellVerdict.SyntaxError, tok.Line, $"Unexpected {tok}. A statement here should be if, return or a call.");
            }

            // precedence: || < && < equality < relational < additive < multiplicative < unary
            Expr ParseExpr() => ParseOr();
            Expr ParseOr() { var a = ParseAnd(); while (IsSym("||")) { var l = Next().Line; a = new Binary { Op = "||", A = a, Bx = ParseAnd(), Line = l }; } return a; }
            Expr ParseAnd() { var a = ParseEq(); while (IsSym("&&")) { var l = Next().Line; a = new Binary { Op = "&&", A = a, Bx = ParseEq(), Line = l }; } return a; }
            Expr ParseEq()
            {
                var a = ParseRel();
                while (IsSym("==") || IsSym("!=")) { var o = Next(); a = new Binary { Op = o.Text, A = a, Bx = ParseRel(), Line = o.Line }; }
                if (IsSym("=")) throw new SpellError(SpellVerdict.SyntaxError, Peek.Line, "A single '=' assigns a value. To compare two values, use '=='.");
                return a;
            }
            Expr ParseRel()
            {
                var a = ParseAdd();
                while (IsSym("<") || IsSym("<=") || IsSym(">") || IsSym(">=")) { var o = Next(); a = new Binary { Op = o.Text, A = a, Bx = ParseAdd(), Line = o.Line }; }
                return a;
            }
            Expr ParseAdd()
            {
                var a = ParseMul();
                while (IsSym("+") || IsSym("-")) { var o = Next(); a = new Binary { Op = o.Text, A = a, Bx = ParseMul(), Line = o.Line }; }
                return a;
            }
            Expr ParseMul()
            {
                var a = ParseUnary();
                while (IsSym("*") || IsSym("/") || IsSym("%")) { var o = Next(); a = new Binary { Op = o.Text, A = a, Bx = ParseUnary(), Line = o.Line }; }
                return a;
            }
            Expr ParseUnary()
            {
                Enter(Peek.Line);
                try { return ParseUnaryCore(); } finally { nest--; }
            }

            Expr ParseUnaryCore()
            {
                if (IsSym("!") || IsSym("-") || IsSym("+")) { var o = Next(); return new Unary { Op = o.Text, A = ParseUnary(), Line = o.Line }; }
                if (IsSym("++") || IsSym("--")) throw new SpellError(SpellVerdict.UnsupportedFeature, Peek.Line, "++ and -- change the parameter itself. Pass a new, smaller value as the argument instead.");
                return ParsePrimary();
            }
            Expr ParsePrimary()
            {
                var tok = Peek;
                if (IsSym("(")) { p++; var e = ParseExpr(); Expect(")", "')' to close the bracket"); return e; }
                if (tok.Type == T.Number) { p++; return new Num { Value = int.Parse(tok.Text), Line = tok.Line }; }
                if (tok.Type == T.Ident)
                {
                    if (tok.Text == param)
                    {
                        p++;
                        if (IsSym("++") || IsSym("--") || IsSym("+=") || IsSym("-="))
                            throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, $"Do not change {param} directly: pass a new value such as {param} - 1 in the recursive call.");
                        return new Param { Line = tok.Line };
                    }
                    if (tok.Text == "true" || tok.Text == "false") { p++; return new Num { Value = tok.Text == "true" ? 1 : 0, Line = tok.Line }; }
                    if (tok.Text == FunctionName || tok.Text == HelperName)
                        throw new SpellError(SpellVerdict.UnsupportedFeature, tok.Line, $"{tok.Text} returns nothing (void), so it cannot be used inside a condition or argument.");
                    throw new SpellError(SpellVerdict.SyntaxError, tok.Line, $"'{tok.Text}' is unknown here. The only value you can use is the parameter {param} (and whole numbers).");
                }
                if (tok.Type == T.End) throw new SpellError(SpellVerdict.SyntaxError, tok.Line, "The code ends in the middle of an expression.");
                throw new SpellError(SpellVerdict.SyntaxError, tok.Line, $"Unexpected {tok} in an expression.");
            }
        }

        // ------------------------------------------------------------------ interpreter
        sealed class Budget : Exception { public readonly SpellVerdict Verdict; public Budget(SpellVerdict v) { Verdict = v; } }
        sealed class ReturnSignal : Exception { public static readonly ReturnSignal Instance = new ReturnSignal(); }

        sealed class Run
        {
            public readonly List<SpellTraceEvent> Trace = new List<SpellTraceEvent>();
            public readonly List<int> Awakened = new List<int>();
            public int Ops, MaxDepthSeen, Calls;
            public bool AwakenBeforeChildReturn, AwakenOtherCrystal, BaseCaseAwakens, AwakenNotOwnN;
            public readonly List<int> ArgsSeen = new List<int>();
        }

        static int Eval(Expr e, int n, Run r)
        {
            if (++r.Ops > MaxOperations) throw new Budget(SpellVerdict.TooManyOperations);
            switch (e)
            {
                case Num x: return x.Value;
                case Param _: return n;
                case Unary u:
                    int v = Eval(u.A, n, r);
                    return u.Op == "!" ? (v == 0 ? 1 : 0) : u.Op == "-" ? -v : v;
                case Binary b:
                    if (b.Op == "&&") return Eval(b.A, n, r) != 0 && Eval(b.Bx, n, r) != 0 ? 1 : 0;
                    if (b.Op == "||") return Eval(b.A, n, r) != 0 || Eval(b.Bx, n, r) != 0 ? 1 : 0;
                    int a = Eval(b.A, n, r), c = Eval(b.Bx, n, r);
                    switch (b.Op)
                    {
                        case "+": return a + c;
                        case "-": return a - c;
                        case "*": return a * c;
                        case "/": if (c == 0) throw new SpellError(SpellVerdict.RuntimeError, b.Line, "Dividing by zero breaks the spell."); return a / c;
                        case "%": if (c == 0) throw new SpellError(SpellVerdict.RuntimeError, b.Line, "Using % with zero breaks the spell."); return a % c;
                        case "==": return a == c ? 1 : 0;
                        case "!=": return a != c ? 1 : 0;
                        case "<": return a < c ? 1 : 0;
                        case "<=": return a <= c ? 1 : 0;
                        case ">": return a > c ? 1 : 0;
                        case ">=": return a >= c ? 1 : 0;
                    }
                    break;
            }
            throw new InvalidOperationException("unknown expression");
        }

        sealed class Frame { public int N, Depth; public bool CalledSelf, ChildReturned, Awakened; }

        static void Invoke(Program prog, int n, int depth, Run r)
        {
            if (depth > MaxDepth) throw new Budget(SpellVerdict.InfiniteRecursion);
            r.Calls++; r.MaxDepthSeen = Math.Max(r.MaxDepthSeen, depth);
            r.Trace.Add(new SpellTraceEvent(SpellTraceKind.Call, n, depth));
            var f = new Frame { N = n, Depth = depth };
            try { Exec(prog, prog.Body, f, r); }
            catch (ReturnSignal) { }
            if (!f.CalledSelf) r.Trace.Add(new SpellTraceEvent(SpellTraceKind.BaseCase, n, depth));
            r.Trace.Add(new SpellTraceEvent(SpellTraceKind.Return, n, depth));
        }

        static void Exec(Program prog, Stmt s, Frame f, Run r)
        {
            if (++r.Ops > MaxOperations) throw new Budget(SpellVerdict.TooManyOperations);
            switch (s)
            {
                case Block b: foreach (var x in b.Body) Exec(prog, x, f, r); return;
                case Empty _: return;
                case Return _: throw ReturnSignal.Instance;
                case If i:
                    if (Eval(i.Cond, f.N, r) != 0) Exec(prog, i.Then, f, r);
                    else if (i.Else != null) Exec(prog, i.Else, f, r);
                    return;
                case Call c:
                    int arg = Eval(c.Arg, f.N, r);
                    if (c.Recursive)
                    {
                        if (f.Awakened) r.AwakenBeforeChildReturn = true;   // this frame awakened before recursing (pre-order)
                        f.CalledSelf = true; r.ArgsSeen.Add(arg - f.N);
                        Invoke(prog, arg, f.Depth + 1, r);
                        f.ChildReturned = true;
                    }
                    else
                    {
                        if (r.Awakened.Count >= 64) throw new Budget(SpellVerdict.TooManyOperations);
                        r.Awakened.Add(arg);
                        r.Trace.Add(new SpellTraceEvent(SpellTraceKind.Awaken, f.N, f.Depth, arg));
                        if (arg != f.N) r.AwakenNotOwnN = true;
                        f.Awakened = true;
                    }
                    return;
            }
        }

        // A stopping path exists if some branch returns, or the recursive call only happens under a condition.
        static bool HasStoppingPath(Stmt s, bool insideIf)
        {
            switch (s)
            {
                case Block b: foreach (var x in b.Body) if (HasStoppingPath(x, insideIf)) return true; return false;
                case If i: return HasStoppingPath(i.Then, true) || (i.Else != null && HasStoppingPath(i.Else, true));
                case Return _: return insideIf;
                case Call c: return c.Recursive && insideIf;
            }
            return false;
        }

        static bool ArgDependsOnParam(Expr e) => e is Param || (e is Unary u && ArgDependsOnParam(u.A)) || (e is Binary b && (ArgDependsOnParam(b.A) || ArgDependsOnParam(b.Bx)));
        static void CollectCalls(Stmt s, List<Call> calls)
        {
            switch (s)
            {
                case Block b: foreach (var x in b.Body) CollectCalls(x, calls); break;
                case If i: CollectCalls(i.Then, calls); if (i.Else != null) CollectCalls(i.Else, calls); break;
                case Call c: calls.Add(c); break;
            }
        }

        // ------------------------------------------------------------------ validation
        /// <summary>Parses and runs the player's function for n = 0..5. Local and deterministic; never throws.</summary>
        public static SpellResult Validate(string source)
        {
            var res = new SpellResult();
            try
            {
                if (source == null || source.Trim().Length == 0) return Fail(res, SpellVerdict.Empty, "Write the complete awakenMagic function in the spell book.");
                if (source.Length > MaxSourceLength) return Fail(res, SpellVerdict.TooLong, $"The spell is too long (over {MaxSourceLength} characters). A few lines are enough.");
                var prog = new Parser(Lex(source)).ParseProgram();

                var calls = new List<Call>(); CollectCalls(prog.Body, calls);
                bool anyRecursive = calls.Exists(c => c.Recursive), anyAwaken = calls.Exists(c => !c.Recursive);
                if (!anyAwaken) return Fail(res, SpellVerdict.WrongCrystals, $"Your function never calls {HelperName}, so no crystal can awaken.");
                if (!anyRecursive) return Fail(res, SpellVerdict.NoRecursion, $"The function never calls itself. The trial requires recursion: {FunctionName} must call {FunctionName}.");
                var literal = calls.Find(c => !c.Recursive && !ArgDependsOnParam(c.Arg));
                bool stops = HasStoppingPath(prog.Body, false);
                var outcome = RunTests(prog, stops, res);
                if (outcome.IsCorrect || literal == null) return outcome;
                // A failing spell with fixed crystal numbers: point at the hard-coding first (it is the root cause).
                return Fail(res, SpellVerdict.HardCoded, $"Line {literal.Line}: {HelperName} is given a fixed number. Each call should awaken the crystal that matches the current value of {prog.ParamName}.", literal.Line);
            }
            catch (SpellError e) { res.Verdict = e.Verdict; res.Line = e.Line; res.Message = e.Verdict == SpellVerdict.Empty || e.Line <= 0 ? e.Message : $"Line {e.Line}: {e.Message}"; return res; }
            catch (Exception e) { res.Verdict = SpellVerdict.RuntimeError; res.Message = "The spell could not be read. (" + e.GetType().Name + ")"; return res; }
        }

        static SpellResult RunTests(Program prog, bool stops, SpellResult res)
        {
            try
            {
                Run five = null, early = null; int earlyN = -1;
                foreach (int n in TestInputs)
                {
                    var r = new Run();
                    try { Invoke(prog, n, 0, r); }
                    catch (Budget b)
                    {
                        res.FailingN = n; res.Trace = r.Trace; res.Awakened = r.Awakened;
                        if (b.Verdict == SpellVerdict.InfiniteRecursion)
                        {
                            bool grows = r.ArgsSeen.Count > 0 && r.ArgsSeen.TrueForAll(d => d >= 0);
                            string why = r.ArgsSeen.Count > 0 && r.ArgsSeen.TrueForAll(d => d == 0) ? $"The recursive call passes the same value of {prog.ParamName}, so it never gets closer to stopping." :
                                grows ? $"The recursive call makes {prog.ParamName} bigger, moving away from the stopping point." :
                                $"The calls never reach a stopping point. Check your base case: what should happen when {prog.ParamName} reaches 0?";
                            if (!stops)
                                return Fail(res, SpellVerdict.MissingBaseCase, $"With {prog.ParamName} = {n} the spell never stops (more than {MaxDepth} calls deep). Your function has no base case: nothing tells it when to stop calling itself.");
                            return Fail(res, SpellVerdict.InfiniteRecursion, $"With {prog.ParamName} = {n} the spell never stops (more than {MaxDepth} calls deep). {why}");
                        }
                        return Fail(res, SpellVerdict.TooManyOperations, $"With {prog.ParamName} = {n} the spell takes far too many steps. Make sure each call does a small amount of work and moves toward the base case.");
                    }
                    var expected = new List<int>(); for (int k = 1; k <= n; k++) expected.Add(k);
                    if (!Same(r.Awakened, expected))
                    {
                        res.FailingN = n; res.Trace = r.Trace; res.Awakened = r.Awakened;
                        string got = r.Awakened.Count == 0 ? "no crystals" : "crystals " + string.Join(", ", r.Awakened);
                        if (n == 0 && r.Awakened.Count > 0)
                            return Fail(res, SpellVerdict.BaseCaseAwakens, $"With {prog.ParamName} = 0 there are no crystals, but your spell awakened {got}. The base case should stop without awakening anything.");
                        if (r.Calls == 1 && n > 0)
                            return Fail(res, SpellVerdict.NoRecursion, $"With {prog.ParamName} = {n} the function stopped without calling itself. Check when your base case applies.");
                        var desc = new List<int>(expected); desc.Reverse();
                        if (Same(r.Awakened, desc) && n > 1)
                            return Fail(res, SpellVerdict.DescendingOrder, $"With {prog.ParamName} = {n} the crystals awakened in descending order ({string.Join(", ", r.Awakened)}). The Guardian wants them in ascending order: think about when each crystal is awakened, before or after the recursive call returns.");
                        var sorted = new List<int>(r.Awakened); sorted.Sort();
                        if (Same(sorted, expected))
                            return Fail(res, SpellVerdict.WrongOrder, $"With {prog.ParamName} = {n} the right crystals awakened but in the wrong order ({string.Join(", ", r.Awakened)}).");
                        if (r.AwakenNotOwnN)
                            return Fail(res, SpellVerdict.WrongCrystals, $"With {prog.ParamName} = {n} you awakened {got}, expected 1 to {n}. Each call should awaken the crystal numbered by its own {prog.ParamName}.");
                        return Fail(res, SpellVerdict.WrongCrystals, $"With {prog.ParamName} = {n} you awakened {got}, but crystals 1 to {n} should each awaken exactly once. Check your base case and your recursive call.");
                    }
                    if (n >= 2 && r.Calls < n)
                    {
                        res.FailingN = n; res.Trace = r.Trace;
                        return Fail(res, SpellVerdict.NoRecursion, "The crystals must be awakened by the recursion itself, one per call.");
                    }
                    if (r.AwakenBeforeChildReturn && early == null) { early = r; earlyN = n; }   // reported after all ordering checks
                    if (n == SimulationN) five = r;
                }
                if (early != null)
                {
                    res.FailingN = earlyN; res.Trace = early.Trace; res.Awakened = early.Awakened;
                    return Fail(res, SpellVerdict.AwakenBeforeReturn, "Each crystal must awaken on the way back, after its recursive call has returned.");
                }
                res.Verdict = SpellVerdict.Correct; res.Trace = five.Trace; res.Awakened = five.Awakened; res.FailingN = -1;
                res.Message = "The ancient crystals answer your spell! Calls descend to the base case, then each crystal awakens in ascending order as the calls return.";
                return res;
            }
            catch (SpellError e) { res.Verdict = e.Verdict; res.Line = e.Line; res.Message = e.Verdict == SpellVerdict.Empty || e.Line <= 0 ? e.Message : $"Line {e.Line}: {e.Message}"; return res; }
            catch (Exception e) { res.Verdict = SpellVerdict.RuntimeError; res.Message = "The spell could not be read. (" + e.GetType().Name + ")"; return res; }
        }

        static bool Same(List<int> a, List<int> b) { if (a.Count != b.Count) return false; for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false; return true; }
        static SpellResult Fail(SpellResult r, SpellVerdict v, string msg, int line = 0) { r.Verdict = v; r.Message = msg; r.Line = line; return r; }

        /// <summary>Short category for Magic Tutor context (never decides correctness).</summary>
        public static string ErrorCategory(SpellVerdict v)
        {
            switch (v)
            {
                case SpellVerdict.Empty: return "empty answer";
                case SpellVerdict.TooLong: return "input too long";
                case SpellVerdict.SyntaxError: return "invalid syntax";
                case SpellVerdict.WrongSignature: return "wrong function header";
                case SpellVerdict.LoopNotAllowed: return "uses a loop instead of recursion";
                case SpellVerdict.UnsupportedFeature: return "unsupported language feature";
                case SpellVerdict.HardCoded: return "hard-coded crystal number";
                case SpellVerdict.NoRecursion: return "no recursive call";
                case SpellVerdict.InfiniteRecursion: return "infinite recursion (argument does not approach the base case)";
                case SpellVerdict.MissingBaseCase: return "missing or unreachable base case";
                case SpellVerdict.TooManyOperations: return "too many operations";
                case SpellVerdict.DescendingOrder: return "crystal awakened before the recursive call (descending order)";
                case SpellVerdict.AwakenBeforeReturn: return "crystal awakened before the recursive call returned";
                case SpellVerdict.WrongOrder: return "crystals in the wrong order";
                case SpellVerdict.BaseCaseAwakens: return "base case awakens a crystal";
                case SpellVerdict.WrongCrystals: return "wrong crystals awakened";
                default: return v.ToString();
            }
        }

        /// <summary>Local, non-revealing guidance for the hint area (used when the Magic Tutor is unavailable or not enabled).</summary>
        public static string LocalHint(SpellVerdict v)
        {
            switch (v)
            {
                case SpellVerdict.SyntaxError: case SpellVerdict.Empty: return "Read the line mentioned in the feedback. Check brackets, braces and the ';' at the end of each call.";
                case SpellVerdict.WrongSignature: return "Look at the function name and parameter described in the Task panel.";
                case SpellVerdict.LoopNotAllowed: return "Instead of repeating with a loop, solve a smaller version of the problem by calling the function itself.";
                case SpellVerdict.HardCoded: return "Which crystal belongs to the current call? Its number is already in your parameter.";
                case SpellVerdict.NoRecursion: return "A recursive function solves the problem for n by first solving it for a smaller n.";
                case SpellVerdict.InfiniteRecursion: return "Every recursive call must move the parameter closer to the case where the function stops.";
                case SpellVerdict.MissingBaseCase: return "When there are no crystals left, what should the function do?";
                case SpellVerdict.DescendingOrder: case SpellVerdict.AwakenBeforeReturn:
                    return "Trace awakenMagic(2) by hand. Which crystal awakens first? Work done after a recursive call happens as the calls return.";
                case SpellVerdict.BaseCaseAwakens: return "Crystal numbers start at 1. What should happen when n is 0?";
                default: return "Trace awakenMagic(3) by hand on paper: write each call, then each crystal it awakens.";
            }
        }

        public static string FormatTrace(IList<SpellTraceEvent> trace)
        {
            var sb = new StringBuilder();
            foreach (var e in trace) sb.AppendLine(e.ToString());
            return sb.ToString();
        }
    }
}
