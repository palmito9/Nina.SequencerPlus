using NINA.Core.Utility;
using NUnit.Framework;
using System.IO;

namespace NINA.Plugin.SequencerPlus.Tests {

    // NINA's Logger writes its log file under CoreUtil.APPLICATIONTEMPPATH (%LOCALAPPDATA%\NINA\Logs),
    // named like a real NINA log. Point it at a temporary folder before any test runs.
    [SetUpFixture]
    public class TestEnvironment {

        public static readonly string ApplicationDataPath = Path.Combine(Path.GetTempPath(), "SequencerPlus.Tests", "NINA");

        [OneTimeSetUp]
        public void RedirectNinaApplicationData() {
            CoreUtil.APPLICATIONTEMPPATH = ApplicationDataPath;
        }
    }
}
