#if DEBUG
using FluentAssertions;
using NUnit.Framework;
using System.Collections.Generic;
using System.Diagnostics;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class NinaDebugNoiseFilterTests {

        private sealed class CaptureListener : TraceListener {
            public List<string> Lines { get; } = new List<string>();
            public override void Write(string? message) { if (message != null) Lines.Add(message); }
            public override void WriteLine(string? message) { if (message != null) Lines.Add(message); }
        }

        [TestCase("SymbolDirty: Variable: test, Definition: , Parent: , Expr: Undefined")]
        [TestCase("APC: Variable: test, Definition: , Parent: TEST Variable, Expr: Undefined, New Parent = TEST Variable")]
        public void IsSuppressed_NinaSymbolNoise_ReturnsTrue(string line) {
            NinaDebugNoiseFilter.IsSuppressed(line).Should().BeTrue();
        }

        [TestCase("Some other debug line")]
        [TestCase("Variable SymbolDirty: not at start")]
        [TestCase("apc: lowercase")]
        [TestCase(null)]
        public void IsSuppressed_OtherLines_ReturnsFalse(string? line) {
            NinaDebugNoiseFilter.IsSuppressed(line!).Should().BeFalse();
        }

        [Test]
        public void DebugWriteLine_ReachesTraceListeners_AndNoiseIsDropped() {
            var capture = new CaptureListener();
            var filter = new NinaDebugNoiseFilter(capture);
            Trace.Listeners.Add(filter);
            try {
                Debug.WriteLine("SymbolDirty: x");
                Debug.WriteLine("APC: y");
                Debug.WriteLine("keep me");
            } finally {
                Trace.Listeners.Remove(filter);
            }

            capture.Lines.Should().Contain("keep me",
                "Debug.WriteLine must be routed through Trace.Listeners, or the filter never sees NINA's output");
            capture.Lines.Should().NotContain(l => l.StartsWith("SymbolDirty: ") || l.StartsWith("APC: "));
        }

        [Test]
        public void Fail_IsForwardedToInnerListener() {
            var capture = new CaptureListener();
            var filter = new NinaDebugNoiseFilter(capture);

            filter.Fail("boom", "detail");

            capture.Lines.Should().Contain(l => l.Contains("boom"),
                "Debug.Assert/Fail must still reach the wrapped DefaultTraceListener");
        }
    }
}
#endif
