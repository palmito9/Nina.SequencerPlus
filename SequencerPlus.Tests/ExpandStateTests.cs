using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Xml.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // NINA (1069 and later) rebuilds an editor row that scrolls more than 144 px out of view, and its Imaging tab
    // folds a container through IsExpanded and its change notice. S+'s expanders follow IsExpanded, as NINA's own
    // containers do, so a rebuilt one keeps its state; the If-type instructions report it; S+'s triggers with a body
    // save it, as NINA's Trigger On Unsafe does.
    // ----------------------------------------------------------
    [TestFixture]
    public class ExpandStateTests {

        private static string RepositoryRoot() {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent) {
                if (File.Exists(Path.Combine(directory.FullName, "SequencerPlus.sln"))) return directory.FullName;
            }
            throw new DirectoryNotFoundException("SequencerPlus.sln not found above " + AppContext.BaseDirectory);
        }

        [Test]
        public void EveryExpanderInTheTemplates_FollowsItsInstructionsIsExpanded() {
            var xaml = XDocument.Load(Path.Combine(RepositoryRoot(), "SequencerPlus", "Views", "WhenTemplates.xaml"));
            var expanders = xaml.Descendants().Where(e => e.Name.LocalName == "DetachingExpander").ToList();

            expanders.Should().HaveCount(17);
            foreach (var expander in expanders) {
                string dataType = (string?)expander.Ancestors().First(e => e.Name.LocalName == "DataTemplate").Attribute("DataType") ?? "";
                ((string?)expander.Attribute("IsExpanded")).Should().Be("{Binding IsExpanded, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}", dataType);
                string typeName = Regex.Match(dataType, @"^\{x:Type local:(\w+)\}$").Groups[1].Value;
                var property = typeof(SequencerPlusUpgrader).Assembly.GetType("NINA.Plugin.SequencerPlus." + typeName, true)!
                    .GetProperty("IsExpanded", BindingFlags.Public | BindingFlags.Instance);
                property.Should().NotBeNull(typeName);
                property!.PropertyType.Should().Be(typeof(bool), typeName);
                property.GetSetMethod().Should().NotBeNull(typeName);
            }
        }

        [Test]
        public void IfTypeInstruction_ReportsIsExpanded_WhenItsInstructionsFoldOrUnfold() {
            var ifFailed = new IfFailed();
            var reported = new List<string?>();
            ifFailed.PropertyChanged += (_, e) => reported.Add(e.PropertyName);

            ifFailed.IsExpanded = false;
            ifFailed.Instructions.IsExpanded = true;

            reported.Count(name => name == nameof(IfCommand.IsExpanded)).Should().Be(2);
            ifFailed.IsExpanded.Should().BeTrue();
        }

        [Test]
        public void IfTypeInstruction_Clone_ReportsOnlyItsOwnIsExpanded() {
            var original = new IfFailed();
            var clone = (IfFailed)original.Clone();
            int originalReports = 0, cloneReports = 0;
            original.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IfCommand.IsExpanded)) originalReports++; };
            clone.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IfCommand.IsExpanded)) cloneReports++; };

            clone.Instructions.IsExpanded = false;

            cloneReports.Should().Be(1);
            originalReports.Should().Be(0);
        }

        [TestCase(typeof(DIYTrigger))]
        [TestCase(typeof(InterruptTrigger))]
        [TestCase(typeof(When))]
        [TestCase(typeof(DIYMeridianFlipTrigger))]
        public void TriggerWithABody_SavesIsExpanded(Type type) {
            var property = type.GetProperty("IsExpanded", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            property.Should().NotBeNull();
            property!.GetCustomAttribute<JsonPropertyAttribute>().Should().NotBeNull("the open/closed state is saved, as NINA's Trigger On Unsafe saves it");
        }

        [Test]
        public void DiyTrigger_StartsOpen_ReportsAndClonesIsExpanded() {
            var trigger = new DIYTrigger();
            trigger.IsExpanded.Should().BeTrue();
            var reported = new List<string?>();
            trigger.PropertyChanged += (_, e) => reported.Add(e.PropertyName);

            trigger.IsExpanded = false;

            reported.Should().Contain(nameof(DIYTrigger.IsExpanded));
            ((DIYTrigger)trigger.Clone()).IsExpanded.Should().BeFalse();
        }

        [Test]
        public void WhenTriggers_StartOpen_AndCloneIsExpanded() {
            var safety = new Mock<ISafetyMonitorMediator>().Object;
            var sequence = new Mock<ISequenceMediator>().Object;
            var status = new Mock<IApplicationStatusMediator>().Object;
            var switches = new Mock<ISwitchMediator>().Object;
            var weather = new Mock<IWeatherDataMediator>().Object;
            var camera = new Mock<ICameraMediator>().Object;
            var telescope = new Mock<ITelescopeMediator>().Object;
            var whenUnsafe = new WhenUnsafe(safety, sequence, status, switches, weather, camera, telescope);
            var whenSwitch = new WhenSwitch(safety, sequence, status, switches, weather, camera, telescope);
            whenUnsafe.IsExpanded.Should().BeTrue();
            whenSwitch.IsExpanded.Should().BeTrue();

            whenUnsafe.IsExpanded = false;
            whenSwitch.IsExpanded = false;

            ((When)whenUnsafe.Clone()).IsExpanded.Should().BeFalse();
            ((When)whenSwitch.Clone()).IsExpanded.Should().BeFalse();
        }
    }

    // ----------------------------------------------------------
    // Call Function opens its body when it runs and leaves it open, as v3's Call did (Call.cs at 52975a1); Reset
    // Progress closes it. It adds the body through the WPF Application's dispatcher, so this fixture runs one on a
    // thread of its own and removes the Application afterwards, as EditorHistoryInterruptTriggerTests does.
    // ----------------------------------------------------------
    [TestFixture]
    public class ExpandStateCallFunctionTests {

        private static readonly FieldInfo AppInstance = typeof(Application).GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo AppCreated = typeof(Application).GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)!;

        private Thread? uiThread;
        private Dispatcher? dispatcher;
        private bool createdApplication;

        [OneTimeSetUp]
        public void StartWpfDispatcher() {
            using var ready = new ManualResetEventSlim();
            uiThread = new Thread(() => {
                if (Application.Current == null) {
                    AppCreated.SetValue(null, false);
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    createdApplication = true;
                }
                dispatcher = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            });
            uiThread.SetApartmentState(ApartmentState.STA);
            uiThread.IsBackground = true;
            uiThread.Start();
            ready.Wait();
            if (!createdApplication && Application.Current?.Dispatcher.Thread.IsAlive != true) {
                Assert.Inconclusive("another WPF Application without a running dispatcher is still registered");
            }
        }

        [OneTimeTearDown]
        public void StopWpfDispatcher() {
            dispatcher?.InvokeShutdown();
            uiThread?.Join(TimeSpan.FromSeconds(10));
            if (!createdApplication) return;
            AppInstance.SetValue(null, null);
            AppCreated.SetValue(null, false);
        }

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
        public async Task Execute_OpensTheBody_AndResetProgressClosesIt() {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var call = new CallFunction(new Mock<ISequenceMediator>().Object);
            outer.Add(call);
            var function = new DefineFunction(new Mock<ISequenceMediator>().Object) { Name = "ExpandStateFunction" };
            call.SelectedTemplate = new TemplatedSequenceContainer(null, "User", function);
            call.IsExpanded = false;

            await call.Execute(new Progress<ApplicationStatus>(), CancellationToken.None);

            call.Items.Should().ContainSingle();
            call.IsExpanded.Should().BeTrue("the body opens when the function runs");

            call.ResetProgress();

            call.IsExpanded.Should().BeFalse();
        }
    }
}
