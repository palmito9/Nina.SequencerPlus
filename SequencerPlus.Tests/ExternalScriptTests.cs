using FluentAssertions;
using Moq;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class ExternalScriptTests {

        private readonly Dictionary<string, string?> userVariables = new Dictionary<string, string?>();
        private readonly List<int> published = new List<int>();
        private readonly List<(FieldInfo field, object? value)> replaced = new List<(FieldInfo field, object? value)>();
        private readonly List<string?> processArguments = new List<string?>();
        private string scriptFile = string.Empty;
        private int exitCode;
        private string? ninaesrcSetByScript;
        private Action? whileRunning;

        private void Replace(Type type, string name, object value) {
            var field = type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            field.Should().NotBeNull($"{type.Name}.{name} is the seam this fixture replaces");
            replaced.Add((field!, field!.GetValue(null)));
            field.SetValue(null, value);
        }

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            scriptFile = Path.Combine(Path.GetTempPath(), "sp-external-script-" + Guid.NewGuid().ToString("N") + ".bat");
            File.WriteAllText(scriptFile, "exit /b 0");
            Replace(typeof(ExternalCommandExecutor), "ReadUserVariable",
                (Func<string, string?>)(name => userVariables.TryGetValue(name, out var value) ? value : null));
            Replace(typeof(ExternalCommandExecutor), "WriteUserVariable",
                (Action<string, string>)((name, value) => userVariables[name] = value));
            Replace(typeof(ExternalCommandExecutor), "RunProcessOverride",
                (Func<string, string, CancellationToken, Task<int>>)((executable, args, token) => {
                    processArguments.Add(args);
                    whileRunning?.Invoke();
                    if (ninaesrcSetByScript != null) userVariables["NINAESRC"] = ninaesrcSetByScript;
                    return Task.FromResult(exitCode);
                }));
            Replace(typeof(ExternalScript), "PublishExitCode", (Action<int>)(code => published.Add(code)));
        }

        [TearDown]
        public void TearDown() {
            for (int i = replaced.Count - 1; i >= 0; i--) {
                replaced[i].field.SetValue(null, replaced[i].value);
            }
            replaced.Clear();
            userVariables.Clear();
            published.Clear();
            processArguments.Clear();
            exitCode = 0;
            ninaesrcSetByScript = null;
            whileRunning = null;
            if (File.Exists(scriptFile)) File.Delete(scriptFile);
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private string Quoted => "\"" + scriptFile + "\"";

        private static async Task ExecutedVariable(string name, string definition, ISequenceContainer scope) {
            var variable = new Variable(name, definition, scope);
            variable.OriginalDefinition = definition;
            await variable.Execute(null!, CancellationToken.None);
        }

        private static Variable NotYetRunVariable(string name, string definition, ISequenceContainer scope) {
            var variable = (Variable)new Variable().Clone();
            variable.Identifier = name;
            variable.OriginalDefinition = definition;
            scope.Add(variable);
            return variable;
        }

        [Test]
        public async Task NonZeroExitCode_IsStoredAndDoesNotFail() {
            exitCode = 3;
            var sut = new ExternalScript { Script = Quoted };

            await sut.Execute(null!, CancellationToken.None);

            published.Should().Equal(3);
            userVariables["NINAESRC"].Should().Be(int.MinValue.ToString(), "NINAESRC is reset before the script runs");
        }

        [Test]
        public async Task Ninaesrc_OverridesTheExitCode() {
            exitCode = 0;
            ninaesrcSetByScript = "-42";
            var sut = new ExternalScript { Script = Quoted };

            await sut.Execute(null!, CancellationToken.None);

            published.Should().Equal(-42);
        }

        [Test]
        public async Task NonNumericNinaesrc_FailsTheInstruction() {
            ninaesrcSetByScript = "not a number";
            var sut = new ExternalScript { Script = Quoted };

            await FluentActions.Awaiting(() => sut.Execute(null!, CancellationToken.None))
                .Should().ThrowAsync<SequenceEntityFailedException>();
            published.Should().BeEmpty();
        }

        [Test]
        public async Task MissingCommand_FailsTheInstructionAndIsAnIssue() {
            var sut = new ExternalScript { Script = "\"" + scriptFile + ".missing.bat\"" };

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().ContainSingle();
            await FluentActions.Awaiting(() => sut.Execute(null!, CancellationToken.None))
                .Should().ThrowAsync<SequenceEntityFailedException>();
            published.Should().BeEmpty();
            processArguments.Should().BeEmpty("a missing command never runs");
        }

        [Test, SetUICulture("en-US")]
        public void MissingCommand_IssueNamesTheCommand_AsNinasExternalScriptDoes() {
            string missing = scriptFile + ".missing.bat";
            var sut = new ExternalScript { Script = "\"" + missing + "\" 1 2" };
            var nina = new NINA.Sequencer.SequenceItem.Utility.ExternalScript(new Mock<ISymbolBroker>().Object) { Script = sut.Script };

            sut.Validate().Should().BeFalse();
            nina.Validate().Should().BeFalse();

            sut.Issues.Should().Equal($"External command was not found at '{missing}'");
            sut.Issues.Should().Equal(nina.Issues);
        }

        [Test]
        public async Task Placeholders_AreReplacedByTheirValues_InBothForms() {
            var root = new SequenceRootContainer();
            await ExecutedVariable("hfr", "2.5", root);
            await ExecutedVariable("target", "'M31'", root);
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = Quoted + " \"HFR: {hfr} on {target}\" {hfr} {hfr * 2}";

            sut.ProcessedScript.Should().Be(Quoted + " \"HFR: 2.5 on M31\" 2.5 5");
            sut.ProcessedScriptError.Should().BeNull();

            await sut.Execute(null!, CancellationToken.None);

            processArguments.Should().Equal("\"HFR: 2.5 on M31\" 2.5 5");
        }

        [Test]
        public void PlaceholderError_TurnsTheScriptIntoAnError() {
            var root = new SequenceRootContainer();
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = Quoted + " {notDefinedAnywhere}";

            sut.ProcessedScript.Should().Be("Error");
            sut.ProcessedScriptError.Should().NotBeNull();
            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Contain(sut.ProcessedScriptError!);
        }

        [Test]
        public async Task Placeholder_NamingAVariableThatHasNotRunYet_IsNoIssue_AndHasItsValueOnceItRan() {
            var root = new SequenceRootContainer();
            var variable = NotYetRunVariable("xsN", "3", root);
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = Quoted + " {xsN * 2 + 1}";

            sut.Validate().Should().BeTrue("NINA's expressions count a Variable that has not run yet as a warning, not an issue");
            sut.Issues.Should().BeEmpty();
            sut.ProcessedScriptError.Should().Be("Not Evaluated: xsN");

            await variable.Execute(null!, CancellationToken.None);
            await sut.Execute(null!, CancellationToken.None);

            processArguments.Should().Equal("7");
        }

        [Test]
        public async Task Placeholder_ThatStillHasNoValueWhenItRuns_FailsTheInstruction() {
            var root = new SequenceRootContainer();
            NotYetRunVariable("xsN", "3", root);
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = Quoted + " {xsN}";

            await FluentActions.Awaiting(() => sut.Execute(null!, CancellationToken.None))
                .Should().ThrowAsync<SequenceEntityFailedException>().WithMessage("Not Evaluated: xsN");
            processArguments.Should().BeEmpty();
            published.Should().BeEmpty();
        }

        [Test]
        public void Placeholder_WithAnUnknownName_IsAnIssue_AlsoAfterOneThatHasNotRunYet() {
            var root = new SequenceRootContainer();
            NotYetRunVariable("xsN", "3", root);
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = Quoted + " {xsN} {notDefinedAnywhere}";

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Equal("Not Evaluated: xsN; Undefined: notDefinedAnywhere");
        }

        [Test]
        public void Placeholder_WithASyntaxError_IsAnIssue() {
            var root = new SequenceRootContainer();
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = Quoted + " {1 +}";

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Equal("Syntax error");
        }

        [Test]
        public void MissingCommand_IsAnIssue_AlsoWhenAnArgumentHasNotRunYet() {
            var root = new SequenceRootContainer();
            NotYetRunVariable("xsN", "3", root);
            string missing = "\"" + scriptFile + ".missing.bat\"";
            var withoutPlaceholder = new ExternalScript();
            root.Add(withoutPlaceholder);
            withoutPlaceholder.Script = missing;
            withoutPlaceholder.Validate().Should().BeFalse();
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = missing + " {xsN}";

            sut.Validate().Should().BeFalse();
            sut.Issues.Should().Equal(withoutPlaceholder.Issues, "the command does not depend on the placeholder");
        }

        [Test]
        public void Command_WithAPlaceholderThatHasNotRunYet_IsNotCheckedYet() {
            var root = new SequenceRootContainer();
            NotYetRunVariable("xsDir", "1", root);
            var sut = new ExternalScript();
            root.Add(sut);
            sut.Script = "\"" + scriptFile + ".{xsDir}.bat\" 1";

            sut.Validate().Should().BeTrue();
            sut.Issues.Should().BeEmpty();
        }

        [Test]
        public void Clone_KeepsTheScript() {
            var sut = new ExternalScript { Script = Quoted + " 1 2" };

            var clone = (ExternalScript)sut.Clone();

            clone.Script.Should().Be(sut.Script);
            clone.Should().NotBeSameAs(sut);
        }

        [Test]
        public async Task EnvironmentSymbols_AreReadAgainAsSoonAsTheScriptEnds() {
            var savedRead = EnvironmentSymbols.ReadUserVariable;
            var symbols = new Dictionary<string, object>();
            var provider = new Mock<ISymbolProvider>();
            provider.Setup(p => p.AddOrUpdateSymbol(It.IsAny<string>(), It.IsAny<object>()))
                .Callback<string, object>((name, value) => symbols[name] = value);
            try {
                EnvironmentSymbols.ReadUserVariable = name => userVariables.TryGetValue(name, out var value) ? value : null;
                EnvironmentSymbols.Publish(provider.Object, new[] { "__ENV_FLAG" });
                symbols["__ENV_FLAG"].Should().Be(0.0);
                whileRunning = () => userVariables["FLAG"] = "1";
                var sut = new ExternalScript { Script = Quoted };

                await sut.Execute(null!, CancellationToken.None);

                symbols["__ENV_FLAG"].Should().Be(1.0, "the script set FLAG, and External Script+ re-reads the values when it ends");
            } finally {
                EnvironmentSymbols.Publish(null!, System.Array.Empty<string>());
                EnvironmentSymbols.ReadUserVariable = savedRead;
            }
        }
    }
}
