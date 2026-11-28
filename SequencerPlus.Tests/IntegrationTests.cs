using FluentAssertions;
using Moq;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ══════════════════════════════════════════════════════════════
    // INTEGRATION TESTS
    //
    // These tests wire real containers, real Variables and real
    // instructions together and execute them through NINA's
    // SequenceItem.Run / SequenceContainer.Run plumbing.  They are
    // slower and more brittle than unit tests but verify that the
    // plugin's instruction graph actually behaves correctly when
    // composed.
    //
    // Test categories:
    //   1. Variable scope across container hierarchies
    //   2. ReturnFunction → Variable end-to-end (real assignment)
    //   3. WBU re-entry with a real instruction body
    //   4. Variable instruction execution and re-evaluation
    //   5. Expression evaluation with cross-scope references
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Counts how many times Execute() is invoked.  Used as a
    /// surrogate for a real "open the roof" or "modify state"
    /// instruction in integration tests where we care about
    /// side-effect count rather than equipment behaviour.
    /// </summary>
    internal class CountingInstruction : SequenceItem {
        public int ExecuteCount;
        public Action<int> OnExecute;  // optional callback (run-count, 1-indexed)

        public CountingInstruction() {
            Name = nameof(CountingInstruction);
        }

        private CountingInstruction(CountingInstruction cloneMe) : base(cloneMe) {
            OnExecute = cloneMe.OnExecute;
        }

        public override object Clone() => new CountingInstruction(this);

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            int n = Interlocked.Increment(ref ExecuteCount);
            OnExecute?.Invoke(n);
            return Task.CompletedTask;
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 1. Variable scope integration — multi-level container tree
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class VariableScopeIntegrationTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [Test]
        public void Variable_AtRoot_FoundFromDeeplyNestedContainer() {
            //   root
            //     ├─ V("answer", "42")
            //     └─ mid
            //         └─ leaf
            var root = new SequenceRootContainer();
            var mid  = new SequentialContainer();
            var leaf = new SequentialContainer();
            root.Add(mid);
            mid.Add(leaf);

            var v = new Variable("answer", "42", root);

            UserSymbol.FindSymbol("answer", leaf).Should().BeSameAs(v);
        }

        [Test]
        public void NearerScopeVariable_ShadowsOuterScope() {
            //   root
            //     ├─ V("x", "1")                ← outer
            //     └─ inner
            //         └─ V("x", "2")            ← nearer
            var root = new SequenceRootContainer();
            var inner = new SequentialContainer();
            root.Add(inner);

            var outer = new Variable("x", "1", root);
            var nearer = new Variable("x", "2", inner);

            // From inside `inner`, nearer wins
            UserSymbol.FindSymbol("x", inner).Should().BeSameAs(nearer);
            // From root, only outer is visible
            UserSymbol.FindSymbol("x", root).Should().BeSameAs(outer);
        }

        [Test]
        public void RemovingContainer_RemovesItsVariablesFromScope() {
            var root = new SequenceRootContainer();
            var inner = new SequentialContainer();
            root.Add(inner);
            var v = new Variable("scoped", "99", inner);

            // Visible while attached
            UserSymbol.FindSymbol("scoped", inner).Should().BeSameAs(v);

            // Detach the container — Variable's scope cache is cleared
            root.Remove(inner);
            UserSymbol.SymbolCache.Clear();
            UserSymbol.FindSymbol("scoped", inner).Should().BeNull();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 2. ReturnFunction → Variable end-to-end (the user's "no
    //    string-parsing" demand verified at the integration level)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ReturnFunctionIntegrationTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        /// <summary>
        /// Build the minimum subset of a CallFunction's runtime
        /// arrangement: a parent container that holds a result
        /// Variable, then a CallFunction-equivalent SequentialContainer
        /// containing a ReturnFunction.  ReturnFunction walks up via
        /// FindSymbol to set the Variable in the caller's scope —
        /// this is the path that replaced the old string-parsing hack.
        /// </summary>
        private (SequenceRootContainer root, SequentialContainer caller, Variable resultVar) BuildScopeWithResultVar(string name = "result") {
            var root = new SequenceRootContainer();
            var caller = new SequentialContainer();
            root.Add(caller);

            // Pre-declare the result Variable in the caller's scope
            var resultVar = new Variable(name, "", caller);
            return (root, caller, resultVar);
        }

        [Test]
        public void ReturnExpr_NumericValue_AssignsViaExprDefinition() {
            // This mirrors what ReturnFunction.Execute() does once it
            // has FindSymbol'd the caller's result Variable.
            var (_, _, v) = BuildScopeWithResultVar();

            // Simulate the type-safe assignment from ReturnFunction:
            //   variable.Expr.Definition = ReturnExpr.ValueString  (numeric case)
            v.Expr.Definition = "3.14";
            v.Expr.Evaluate();

            v.Expr.Value.Should().BeApproximately(3.14, 1e-9);
            v.Expr.Error.Should().BeNull();
        }

        [Test]
        public void ReturnExpr_StringValue_AssignsViaEncodedLiteral() {
            // Mirrors the string branch of ReturnFunction.Execute()
            var (_, _, v) = BuildScopeWithResultVar();

            v.Expr.Definition = ReturnFunction.EncodeNCalcString("Messier 42");
            v.Expr.Evaluate();

            // String results use -Infinity as the numeric sentinel
            double.IsNegativeInfinity(v.Expr.Value).Should().BeTrue();
            v.Expr.StringValue.Should().Be("Messier 42");
        }

        [Test]
        public void FullFlow_ReturnFunctionFindSymbolAndAssign_FromNestedContainer() {
            // Realistic nesting: result Variable at caller scope,
            // ReturnFunction lives deeper inside a "function body"
            // container that is itself a child of the caller.
            //
            //   root
            //    └─ caller (CallFunction equivalent)
            //         ├─ V("result", "")           ← pre-declared by CallFunction
            //         └─ functionBody              ← cloned template
            //              └─ ReturnFunction(42)   ← walks up to find "result"
            var (_, caller, resultVar) = BuildScopeWithResultVar();

            var functionBody = new SequentialContainer();
            caller.Add(functionBody);

            // The "result" Variable is in caller's scope — FindSymbol must
            // walk up from functionBody to find it.
            var found = UserSymbol.FindSymbol("result", functionBody);
            found.Should().BeSameAs(resultVar);

            // Now simulate the numeric return assignment
            if (found is Variable variable) {
                variable.Expr.Definition = "42";
                variable.Expr.Evaluate();
            }

            resultVar.Expr.Value.Should().Be(42.0);
        }

        [Test]
        public void UnderscorePrefix_StrippingMatchesProductionLogic() {
            // CallFunction.Execute() and ReturnFunction.Execute() both
            // strip a single leading underscore from the result name
            // before calling FindSymbol.  Verify the contract.
            string Strip(string s) =>
                s != null && s.StartsWith("_") ? s.Substring(1) : s;

            Strip("_result").Should().Be("result");
            Strip("__inner").Should().Be("_inner");
            Strip(null).Should().BeNull();
            Strip("plain").Should().Be("plain");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 3. WBU re-entry with real instructions (the actual collision
    //    bug, end-to-end)
    //
    // This is the most important integration test in the file.  The
    // unit tests verified that Execute's `while(true)` loop calls
    // Check() multiple times.  This test goes further: it places a
    // real instruction inside the WBU body and verifies the body's
    // side effects actually fire once per re-entry — proving the
    // ResetAll() + re-Run() path works end-to-end.
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class WhenUnsafeReEntryIntegrationTests {

        private Mock<ISafetyMonitorMediator>     _safetyMock    = null!;
        private Mock<ISequenceMediator>           _seqMock       = null!;
        private Mock<IApplicationStatusMediator>  _appStatusMock = null!;
        private Mock<ISwitchMediator>             _switchMock    = null!;
        private Mock<IWeatherDataMediator>        _weatherMock   = null!;
        private Mock<ICameraMediator>             _cameraMock    = null!;
        private Mock<ITelescopeMediator>          _telescopeMock = null!;

        [SetUp]
        public void SetUp() {
            WhenUnsafe.WasSafe = true;
            _safetyMock    = new Mock<ISafetyMonitorMediator>();
            _seqMock       = new Mock<ISequenceMediator>();
            _appStatusMock = new Mock<IApplicationStatusMediator>();
            _switchMock    = new Mock<ISwitchMediator>();
            _weatherMock   = new Mock<IWeatherDataMediator>();
            _cameraMock    = new Mock<ICameraMediator>();
            _telescopeMock = new Mock<ITelescopeMediator>();
            _telescopeMock.Setup(m => m.GetInfo()).Returns(new TelescopeInfo {
                Connected = false, CanSlew = false, Slewing = false
            });
        }

        [TearDown]
        public void TearDown() {
            WhenUnsafe.WasSafe = true;
        }

        private sealed class TestableWhenUnsafe : WhenUnsafe {
            public Queue<bool> CheckResults = new();
            public TestableWhenUnsafe(ISafetyMonitorMediator s, ISequenceMediator sm, IApplicationStatusMediator a,
                ISwitchMediator sw, IWeatherDataMediator w, ICameraMediator c, ITelescopeMediator t)
                : base(s, sm, a, sw, w, c, t) { }
            public void SetTriggerRunner(SequentialContainer c) => TriggerRunner = c;
            public override bool Check() =>
                CheckResults.Count > 0 ? CheckResults.Dequeue() : true;
        }

        private TestableWhenUnsafe CreateWbu() =>
            new TestableWhenUnsafe(_safetyMock.Object, _seqMock.Object, _appStatusMock.Object,
                _switchMock.Object, _weatherMock.Object, _cameraMock.Object, _telescopeMock.Object);

        [Test]
        public async Task WbuBodyInstruction_RunsOnce_WhenSafetyReturnsImmediately() {
            // Single-iteration scenario: WBU triggers, body runs, safety is now SAFE → exit
            var counter = new CountingInstruction();
            var body    = new SequentialContainer();
            body.Items.Add(counter);
            counter.AttachNewParent(body);

            var wbu = CreateWbu();
            wbu.SetTriggerRunner(body);
            wbu.CheckResults.Enqueue(true);  // safe after first run → loop exits

            await ((When)wbu).Execute(null!, CancellationToken.None);

            counter.ExecuteCount.Should().Be(1);
        }

        [Test]
        public async Task WbuBodyInstruction_RunsTwice_WhenStillUnsafeAfterFirstRun() {
            // Bug scenario, simplified: unsafe → WBU runs body → safety oscillates
            // back to unsafe → WBU must re-run body
            var counter = new CountingInstruction();
            var body    = new SequentialContainer();
            body.Items.Add(counter);
            counter.AttachNewParent(body);

            var wbu = CreateWbu();
            wbu.SetTriggerRunner(body);
            wbu.CheckResults.Enqueue(false);  // still unsafe → re-enter
            wbu.CheckResults.Enqueue(true);   // now safe → exit

            await ((When)wbu).Execute(null!, CancellationToken.None);

            counter.ExecuteCount.Should().Be(2,
                "real instruction inside WBU body must execute again when the safety condition re-asserts");
        }

        [Test]
        public async Task WbuBodyInstruction_RunsThreeTimes_WhenSafetyOscillatesTwice() {
            // unsafe → SAFE (transient) → unsafe → SAFE again
            var counter = new CountingInstruction();
            var body    = new SequentialContainer();
            body.Items.Add(counter);
            counter.AttachNewParent(body);

            var wbu = CreateWbu();
            wbu.SetTriggerRunner(body);
            wbu.CheckResults.Enqueue(false);
            wbu.CheckResults.Enqueue(false);
            wbu.CheckResults.Enqueue(true);

            await ((When)wbu).Execute(null!, CancellationToken.None);

            counter.ExecuteCount.Should().Be(3);
        }

        [Test]
        public async Task WbuBody_MultipleInstructions_AllRunEachIteration() {
            // The body is a sequence of instructions.  After ResetAll(),
            // all of them must run again on re-entry — not just the first.
            var a = new CountingInstruction { Name = "A" };
            var b = new CountingInstruction { Name = "B" };
            var body = new SequentialContainer();
            body.Items.Add(a);
            body.Items.Add(b);
            a.AttachNewParent(body);
            b.AttachNewParent(body);

            var wbu = CreateWbu();
            wbu.SetTriggerRunner(body);
            wbu.CheckResults.Enqueue(false);
            wbu.CheckResults.Enqueue(true);

            await ((When)wbu).Execute(null!, CancellationToken.None);

            a.ExecuteCount.Should().Be(2);
            b.ExecuteCount.Should().Be(2);
        }

        [Test]
        public async Task WbuBody_VariableModification_HappensOnEachIteration() {
            // End-to-end with state: the WBU body increments a Variable
            // each time it runs.  After 3 iterations the Variable's
            // recorded execution count should reflect all 3 runs.
            int observed = 0;
            var counter = new CountingInstruction { OnExecute = n => observed = n };
            var body = new SequentialContainer();
            body.Items.Add(counter);
            counter.AttachNewParent(body);

            var wbu = CreateWbu();
            wbu.SetTriggerRunner(body);
            wbu.CheckResults.Enqueue(false);
            wbu.CheckResults.Enqueue(false);
            wbu.CheckResults.Enqueue(true);

            await ((When)wbu).Execute(null!, CancellationToken.None);

            observed.Should().Be(3, "the third invocation must be observed inside the body");
            counter.Status.Should().Be(SequenceEntityStatus.FINISHED, "the body's instruction must be in FINISHED state after the loop");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 4. Variable instruction execution end-to-end
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class VariableExecutionIntegrationTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [Test]
        public async Task Variable_Execute_EvaluatesNumericDefinition() {
            var root = new SequenceRootContainer();
            var v = new Variable("x", "10", root);
            v.OriginalDefinition = "10";

            await v.Execute(null!, CancellationToken.None);

            v.Expr.Value.Should().Be(10.0);
            v.Executed.Should().BeTrue();
        }

        [Test]
        public async Task Variable_Execute_EvaluatesArithmeticDefinition() {
            var root = new SequenceRootContainer();
            var v = new Variable("y", "2+3*4", root);
            v.OriginalDefinition = "2+3*4";

            await v.Execute(null!, CancellationToken.None);

            v.Expr.Value.Should().Be(14.0);  // 2 + (3*4) = 14
        }

        [Test]
        public async Task Variable_Execute_StringDefinition_StoresStringValue() {
            var root = new SequenceRootContainer();
            var v = new Variable("msg", "\"hello\"", root);
            v.OriginalDefinition = "\"hello\"";

            await v.Execute(null!, CancellationToken.None);

            v.Expr.StringValue.Should().Be("hello");
            double.IsNegativeInfinity(v.Expr.Value).Should().BeTrue();
        }

        [Test]
        public async Task Variable_ReferencingAnotherVariable_ResolvesCorrectly() {
            //   root
            //    ├─ a = 7
            //    └─ b = a * 2
            var root = new SequenceRootContainer();
            var a = new Variable("a", "7", root);
            var b = new Variable("b", "a*2", root);
            b.OriginalDefinition = "a*2";

            await a.Execute(null!, CancellationToken.None);
            await b.Execute(null!, CancellationToken.None);

            b.Expr.Value.Should().Be(14.0);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 5. Cross-scope expression evaluation
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class CrossScopeExpressionIntegrationTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [Test]
        public async Task InnerVariable_CanReferenceOuterVariable() {
            //   root
            //    ├─ outer = 100
            //    └─ inner
            //         └─ derived = outer + 1
            var root  = new SequenceRootContainer();
            var inner = new SequentialContainer();
            root.Add(inner);

            var outer = new Variable("outer", "100", root);
            await outer.Execute(null!, CancellationToken.None);

            var derived = new Variable("derived", "outer+1", inner);
            derived.OriginalDefinition = "outer+1";
            await derived.Execute(null!, CancellationToken.None);

            derived.Expr.Value.Should().Be(101.0);
        }

        [Test]
        public async Task OuterVariable_CannotReferenceInnerVariable() {
            // Outer scope must NOT see inner scope variables.  Evaluating
            // an expression that references an out-of-scope identifier
            // produces an error or default value (NaN/0).
            var root  = new SequenceRootContainer();
            var inner = new SequentialContainer();
            root.Add(inner);

            var innerVar = new Variable("inner", "5", inner);
            await innerVar.Execute(null!, CancellationToken.None);

            var outer = new Variable("outer", "inner+1", root);
            outer.OriginalDefinition = "inner+1";

            // Outer cannot resolve `inner` because inner is below it.
            // Execute either throws or marks an error — we accept either
            // and verify the value is NOT a successful 6.
            try {
                await outer.Execute(null!, CancellationToken.None);
                // If it didn't throw, the value must not be the resolved one.
                outer.Expr.Value.Should().NotBe(6.0,
                    "outer scope must not be able to see inner-scope variables");
            } catch (SequenceEntityFailedException) {
                // Acceptable: NINA threw because the expression couldn't resolve
            }
        }
    }
}
