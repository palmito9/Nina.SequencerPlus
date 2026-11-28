using FluentAssertions;
using NUnit.Framework;
using System;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // Break
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class BreakTests {

        [Test]
        public void Constructor_TimeIsSetToTwelveHours() {
            new Break().Time.Should().Be(60 * 60 * 12);
        }

        [Test]
        public void Constructor_ReasonIsEmpty() {
            new Break().Reason.Should().Be("");
        }

        [Test]
        public void Constructor_NotifyIsTrue() {
            new Break().Notify.Should().BeTrue();
        }

        [Test]
        public void Constructor_InFlightIsFalse() {
            new Break().InFlight.Should().BeFalse();
        }

        [Test]
        public void Time_Setter() {
            var sut = new Break();
            sut.Time = 999;
            sut.Time.Should().Be(999);
        }

        [Test]
        public void InFlight_Setter() {
            var sut = new Break();
            sut.InFlight = true;
            sut.InFlight.Should().BeTrue();
        }

        [Test]
        public void NotInFlight_IsOppositeOfInFlight() {
            var sut = new Break();
            sut.InFlight = false;
            sut.NotInFlight.Should().BeTrue();
            sut.InFlight = true;
            sut.NotInFlight.Should().BeFalse();
        }

        [Test]
        public void Clone_PreservesTimeAndReason() {
            var sut = new Break { Time = 7200, Reason = "my reason" };
            var clone = (Break)sut.Clone();
            clone.Time.Should().Be(7200);
            clone.Reason.Should().Be("my reason");
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new Break();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ToString_ContainsClassName() {
            new Break().ToString().Should().Contain("Break");
        }

        [Test]
        public void StopInstructions_CommandIsNotNull() {
            new Break().StopInstructions.Should().NotBeNull();
        }

        [Test]
        public void GetEstimatedDuration_ReturnsPositiveTimeSpan() {
            new Break().GetEstimatedDuration().Should().BeGreaterThan(TimeSpan.Zero);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // WaitIndefinitely
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class WaitIndefinitelyTests {

        [Test]
        public void Constructor_TimeIsSetToTwelveHours() {
            new WaitIndefinitely().Time.Should().Be(60 * 60 * 12);
        }

        [Test]
        public void Constructor_InFlightIsFalse() {
            new WaitIndefinitely().InFlight.Should().BeFalse();
        }

        [Test]
        public void Time_Setter() {
            var sut = new WaitIndefinitely();
            sut.Time = 3600;
            sut.Time.Should().Be(3600);
        }

        [Test]
        public void InFlight_Setter() {
            var sut = new WaitIndefinitely();
            sut.InFlight = true;
            sut.InFlight.Should().BeTrue();
        }

        [Test]
        public void Clone_PreservesTime() {
            var sut = new WaitIndefinitely { Time = 1234 };
            var clone = (WaitIndefinitely)sut.Clone();
            clone.Time.Should().Be(1234);
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new WaitIndefinitely();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void GetEstimatedDuration_ReturnsPositiveTimeSpan() {
            new WaitIndefinitely().GetEstimatedDuration().Should().BeGreaterThan(TimeSpan.Zero);
        }

        [Test]
        public void ToString_ContainsClassName() {
            new WaitIndefinitely().ToString().Should().Contain("WaitIndefinitely");
        }

        [Test]
        public void StopInstructions_CommandIsNotNull() {
            new WaitIndefinitely().StopInstructions.Should().NotBeNull();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // LogThis
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class LogThisTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new LogThis()).Should().NotThrow();
        }

        [Test]
        public void Clone_ReturnsLogThisInstance() {
            new LogThis().Clone().Should().BeOfType<LogThis>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new LogThis();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void ToString_ContainsClassName() {
            new LogThis().ToString().Should().Contain("LogThis");
        }

        [Test]
        public void SendInstruction_CommandIsNotNull() {
            new LogThis().SendInstruction.Should().NotBeNull();
        }

        [Test]
        public void LogText_Setter() {
            var sut = new LogThis();
            sut.LogText = "hello";
            sut.LogText.Should().Be("hello");
        }

        [Test]
        public void AddToLog_ClearsLogText() {
            var sut = new LogThis();
            sut.LogText = "hello";
            sut.AddToLog();
            sut.LogText.Should().Be("");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // EndInstructionSet
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class EndInstructionSetTests {

        [Test]
        public void Constructor_InstructionSetNameIsEmpty() {
            new EndInstructionSet().InstructionSetName.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IssuesIsEmpty() {
            new EndInstructionSet().Issues.Should().BeEmpty();
        }

        [Test]
        public void InstructionSetName_Setter() {
            var sut = new EndInstructionSet();
            sut.InstructionSetName = "MySet";
            sut.InstructionSetName.Should().Be("MySet");
        }

        [Test]
        public void Clone_PreservesInstructionSetName() {
            var sut = new EndInstructionSet { InstructionSetName = "Target" };
            var clone = (EndInstructionSet)sut.Clone();
            clone.InstructionSetName.Should().Be("Target");
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new EndInstructionSet();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void FindInstructionSet_ReturnsNull_WhenNoParent() {
            var sut = new EndInstructionSet { InstructionSetName = "X" };
            sut.FindInstructionSet().Should().BeNull();
        }

        [Test]
        public void FindInstructionSet_ReturnsNull_WhenNameIsNull() {
            var sut = new EndInstructionSet();
            sut.InstructionSetName = null!;
            sut.FindInstructionSet().Should().BeNull();
        }

        [Test]
        public void Validate_ReturnsTrue_WhenUnattached() {
            // Symbol.IsAttachedToRoot returns false when Parent == null → issues list stays empty
            new EndInstructionSet().Validate().Should().BeTrue();
        }

        [Test]
        public void Validate_IssuesEmpty_WhenUnattached() {
            var sut = new EndInstructionSet();
            sut.Validate();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void InstructionSetNames_ReturnsEmpty_WhenNoParent() {
            new EndInstructionSet().InstructionSetNames.Should().BeEmpty();
        }
    }
}
