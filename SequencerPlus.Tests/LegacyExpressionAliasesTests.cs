using FluentAssertions;
using NINA.Plugin.SequencerPlus.Migration;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class LegacyExpressionAliasesTests {
    [TestCase("TIME + EXITCODE", "NINA_Uptime + NINA_LastExternalScriptExitCode")]
    [TestCase("TargetRA + TargetDec", "NINA_TargetRA + NINA_TargetDec")]
    [TestCase("Altitude + Image_HFR", "Mount_Altitude + Image_HFR")]
    [TestCase("Filter_L + RightAscension", "Filter_L + Mount_RightAscensionJ2000")]
    public void Rewrite_ReplacesCompleteLegacyTokens(string source, string expected) {
        LegacyExpressionAliases.Rewrite(source).Should().Be(expected);
    }

    [TestCase("RUNTIME + MYEXITCODE", "RUNTIME + MYEXITCODE")]
    [TestCase("'TIME EXITCODE TargetRA' + TIME", "'TIME EXITCODE TargetRA' + NINA_Uptime")]
    [TestCase("Image_HFR_Extended + Image_HFR", "Image_HFR_Extended + Image_HFR")]
    public void Rewrite_DoesNotReplaceSubstringsOrQuotedText(string source, string expected) {
        LegacyExpressionAliases.Rewrite(source).Should().Be(expected);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Rewrite_PreservesNullAndEmptyInputs(string? source) {
        LegacyExpressionAliases.Rewrite(source!).Should().Be(source);
    }

    [TestCase("'TIME\\'s' + TIME", "'TIME\\'s' + NINA_Uptime")]
    [TestCase("'TIME''EXITCODE' + EXITCODE", "'TIME''EXITCODE' + NINA_LastExternalScriptExitCode")]
    [TestCase("'unterminated TIME", "'unterminated TIME")]
    [TestCase("123 + TIME", "123 + NINA_Uptime")]
    public void Rewrite_HandlesEscapedDoubledAndUnterminatedQuotedContent(string source, string expected) {
        LegacyExpressionAliases.Rewrite(source).Should().Be(expected);
    }

    [TestCase("IsSafe + FocuserPosition", "Safety_IsSafe + Focuser_Position")]
    [TestCase("SensorTemp + ShutterStatus", "Camera_Temperature + Dome_ShutterStatus")]
    [TestCase("DomeAzimuth + CoverState", "Dome_Azimuth + FlatPanel_CoverState")]
    [TestCase("RotatorPosition + Image_Id", "Rotator_MechanicalPosition + Image_ImageId")]
    [TestCase("Image_MeanADU + Image_Type", "Image_Mean + Image_ImageType")]
    public void Rewrite_CoversDistinctLegacyDeviceFilterAndImageAliases(string source, string expected) {
        LegacyExpressionAliases.Rewrite(source).Should().Be(expected);
    }
}