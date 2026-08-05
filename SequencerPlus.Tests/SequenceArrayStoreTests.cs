using FluentAssertions;
using NINA.Plugin.SequencerPlus.Runtime;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class SequenceArrayStoreTests {
    private SequenceArrayStore sut = null!;

    [SetUp]
    public void SetUp() {
        sut = new SequenceArrayStore();
        sut.Initialize("values");
    }

    [Test]
    public void PutAndGet_AreSymmetricAtMinimumAndMaximumIndices() {
        sut.Put("values", 0, "first");
        sut.Put("values", 5, "last");

        sut.Get("values", 0).Should().Be("first");
        sut.Get("values", 5).Should().Be("last");
    }

    [TestCase(-1)]
    [TestCase(6)]
    public void Get_RejectsIndicesBelowMinimumAndAboveMaximum(int index) {
        sut.Put("values", 0, "first");
        sut.Put("values", 5, "last");

        var action = () => sut.Get("values", index);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void EmptyArray_HasNoElementsAndCannotBeRead() {
        sut.Snapshot("values").Should().BeEmpty();
        var action = () => sut.Get("values", 0);
        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void Initialize_ClearsExistingValues() {
        sut.Put("values", 0, 42d);

        sut.Initialize("values");

        sut.Snapshot("values").Should().BeEmpty();
    }

    [Test]
    public void Snapshot_OrdersSingleAndMultipleItemsByIndex() {
        sut.Put("values", 2, "third");
        sut.Snapshot("values").Should().Equal("third");

        sut.Put("values", 0, "first");
        sut.Put("values", 1, "second");
        sut.Snapshot("values").Should().Equal("first", "second", "third");
    }

    [Test]
    public void Get_RejectsAnUnassignedIndexInsideTheCurrentBounds() {
        sut.Put("values", 0, "first");
        sut.Put("values", 2, "third");

        var action = () => sut.Get("values", 1);

        action.Should().Throw<KeyNotFoundException>();
    }

    [Test]
    public void Put_RejectsAnIndexBelowTheMinimum() {
        var action = () => sut.Put("values", -1, "invalid");

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void MissingAndInvalidArrayNamesFailConsistently() {
        SequenceArrayStore.Shared.Should().BeSameAs(SequenceArrayStore.Shared);
        sut.Exists(null!).Should().BeFalse();
        sut.Exists("missing").Should().BeFalse();
        sut.Exists("values").Should().BeTrue();

        ((Action)(() => sut.Initialize(" "))).Should().Throw<ArgumentException>();
        ((Action)(() => sut.Get("missing", 0))).Should().Throw<KeyNotFoundException>();
    }
}