using FluentAssertions;
using NUnit.Framework;
using System.Collections.Generic;
using PluginArray = NINA.Plugin.SequencerPlus.Array;

namespace NINA.Plugin.SequencerPlus.Tests {

    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
    // Array (plugin's Dictionary-backed array type)
    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
    [TestFixture]
    public class ArrayTests {

        [SetUp]
        public void SetUp() {
            PluginArray.Arrays.Clear();
        }

        [Test]
        public void Array_IsAssignableFromDictionaryOfObjectToObject() {
            new PluginArray().Should().BeAssignableTo<Dictionary<object, object>>();
        }

        [Test]
        public void Arrays_StaticDictionaryIsNotNull() {
            PluginArray.Arrays.Should().NotBeNull();
        }

        [Test]
        public void Array_CanAddAndRetrieveEntry() {
            var arr = new PluginArray();
            arr["key"] = 42;
            arr["key"].Should().Be(42);
        }

        [Test]
        public void Array_IsEmptyOnCreation() {
            new PluginArray().Should().BeEmpty();
        }

        [Test]
        public void Arrays_CanStoreAndRetrieveArray() {
            var arr = new PluginArray();
            arr["x"] = 1.0;
            PluginArray.Arrays["myArr"] = arr;
            PluginArray.Arrays["myArr"]["x"].Should().Be(1.0);
        }

        [Test]
        public void Arrays_ClearWorks() {
            PluginArray.Arrays["a"] = new PluginArray();
            PluginArray.Arrays.Clear();
            PluginArray.Arrays.Should().BeEmpty();
        }
    }

    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
    // GlobalConstantDefinition
    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
    [TestFixture]
    public class GlobalConstantDefinitionTests {

        [Test]
        public void Constructor_NameIsEmpty() {
            new GlobalConstantDefinition().Name.Should().BeEmpty();
        }

        [Test]
        public void Constructor_ValueIsEmpty() {
            new GlobalConstantDefinition().Value.Should().BeEmpty();
        }

        [Test]
        public void Constructor_IsProfileSpecificIsFalse() {
            new GlobalConstantDefinition().IsProfileSpecific.Should().BeFalse();
        }

        [Test]
        public void Name_Setter() {
            var sut = new GlobalConstantDefinition();
            sut.Name = "MyConst";
            sut.Name.Should().Be("MyConst");
        }

        [Test]
        public void Value_Setter() {
            var sut = new GlobalConstantDefinition();
            sut.Value = "3.14";
            sut.Value.Should().Be("3.14");
        }

        [Test]
        public void IsProfileSpecific_Setter() {
            var sut = new GlobalConstantDefinition();
            sut.IsProfileSpecific = true;
            sut.IsProfileSpecific.Should().BeTrue();
        }

        [Test]
        public void PropertyChanged_FiredOnNameChange() {
            var sut = new GlobalConstantDefinition();
            string? firedPropertyName = null;
            sut.PropertyChanged += (_, e) => firedPropertyName = e.PropertyName;
            sut.Name = "Changed";
            firedPropertyName.Should().Be("Name");
        }

        [Test]
        public void PropertyChanged_FiredOnValueChange() {
            var sut = new GlobalConstantDefinition();
            string? firedPropertyName = null;
            sut.PropertyChanged += (_, e) => firedPropertyName = e.PropertyName;
            sut.Value = "42";
            firedPropertyName.Should().Be("Value");
        }

        [Test]
        public void PropertyChanged_FiredOnIsProfileSpecificChange() {
            var sut = new GlobalConstantDefinition();
            string? firedPropertyName = null;
            sut.PropertyChanged += (_, e) => firedPropertyName = e.PropertyName;
            sut.IsProfileSpecific = true;
            firedPropertyName.Should().Be("IsProfileSpecific");
        }

        [Test]
        public void PropertyChanged_NotFired_WhenNameIsUnchanged() {
            var sut = new GlobalConstantDefinition();
            sut.Name = "same";
            int count = 0;
            sut.PropertyChanged += (_, _) => count++;
            sut.Name = "same";
            count.Should().Be(0);
        }

        [Test]
        public void PropertyChanged_NotFired_WhenValueIsUnchanged() {
            var sut = new GlobalConstantDefinition();
            sut.Value = "42";
            int count = 0;
            sut.PropertyChanged += (_, _) => count++;
            sut.Value = "42";
            count.Should().Be(0);
        }
    }
}
