#region "copyright"

/*
    Copyright © 2016 - 2024 Stefan Berg <isbeorn86+NINA@googlemail.com> and the N.I.N.A. contributors

    This file is part of N.I.N.A. - Nighttime Imaging 'N' Astronomy.

    This Source Code Form is subject to the terms of the Mozilla Public
    License, v. 2.0. If a copy of the MPL was not distributed with this
    file, You can obtain one at http://mozilla.org/MPL/2.0/.
*/

#endregion "copyright"

using Newtonsoft.Json;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "External Script +")]
    [ExportMetadata("Description", "Lbl_SequenceItem_Utility_ExternalScript_Description")]
    [ExportMetadata("Icon", "ScriptSVG")]
    [ExportMetadata("Category", "Sequencer+ (Enhanced Instructions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    public class ExternalScript : SequenceItem, IValidatable {

        private static readonly Regex Placeholder = new Regex(@"\{([^\}]+)\}", RegexOptions.Compiled);

        internal static Action<int> PublishExitCode = PublishThroughNinaProvider;

        public System.Windows.Input.ICommand OpenDialogCommand { get; private set; }

        public ExternalScript() {
            OpenDialogCommand = new GalaSoft.MvvmLight.Command.RelayCommand<object>((object o) => {
                Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
                dialog.Title = Loc.Instance["Lbl_SequenceItem_Utility_ExternalScript_Name"];
                dialog.FileName = "";
                dialog.DefaultExt = ".*";
                dialog.Filter = "Any executable command |*.*";

                if (dialog.ShowDialog() == true) {
                    Script = "\"" + dialog.FileName + "\"";
                }
            });
        }

        private ExternalScript(ExternalScript cloneMe) : this() {
            CopyMetaData(cloneMe);
        }

        public override object Clone() {
            return new ExternalScript(this) {
                Script = Script
            };
        }

        private IList<string> issues = new List<string>();

        public IList<string> Issues {
            get => issues;
            set {
                issues = value;
                RaisePropertyChanged();
            }
        }

        private string script;

        [JsonProperty]
        public string Script {
            get => script;
            set {
                script = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(ProcessedScript));
                RaisePropertyChanged(nameof(ProcessedScriptAnnotated));
            }
        }

        public string ProcessedScriptAnnotated {
            get { return "As processed: " + iProcessedScript; }
            set { }
        }

        private string iProcessedScript;

        public string ProcessedScript {
            get {
                string value = Script;
                if (value != null) {
                    ProcessedScriptError = null;
                    ISymbolBroker broker = SymbolBroker ?? SequencerPlusPlugin.SymbolBroker;
                    var errors = new List<string>();
                    value = Placeholder.Replace(value, match => {
                        using NINA.Sequencer.Logic.Expression ex = new NINA.Sequencer.Logic.Expression(match.Groups[1].Value, this);
                        ex.SymbolBroker = broker;
                        ex.Evaluate(true);
                        if (ex.Error != null) {
                            if (!errors.Contains(ex.Error)) errors.Add(ex.Error);
                            return match.Value;
                        }
                        if (ex.StringValue != null) {
                            return ex.StringValue;
                        }
                        double truncated = Math.Truncate(ex.Value * 100000) / 100000;
                        return truncated.ToString("G10", CultureInfo.InvariantCulture);
                    });
                    if (errors.Count > 0) {
                        ProcessedScriptError = string.Join("; ", errors);
                        value = "Error";
                    }
                }
                iProcessedScript = value;
                RaisePropertyChanged(nameof(ProcessedScriptAnnotated));
                return value;
            }
            set { }
        }

        public string ProcessedScriptError { get; set; } = null;

        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            string sequenceCompleteCommand = ProcessedScript;
            Logger.Info("External Script +, script = " + Script + ", processed script = " + sequenceCompleteCommand);
            if (ProcessedScriptError != null) {
                throw new SequenceEntityFailedException(ProcessedScriptError);
            }
            ExternalCommandExecutor externalCommandExecutor = new ExternalCommandExecutor(progress);
            var success = await externalCommandExecutor.RunSequenceCompleteCommandTask(sequenceCompleteCommand, token);
            EnvironmentSymbols.Refresh();
            if (success == int.MinValue) {
                throw new SequenceEntityFailedException("External script was unable to run successfully");
            } else {
                PublishExitCode(success);
                Logger.Info("External Script +, exit code = " + success);
            }
        }

        private static void PublishThroughNinaProvider(int exitCode) {
            ISymbolBroker broker = SequencerPlusPlugin.SymbolBroker;
            MethodInfo getInternalProvider = broker?.GetType().GetMethod("GetInternalProvider", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);
            if (getInternalProvider?.Invoke(broker, new object[] { "NINA" }) is ISymbolProvider nina) {
                nina.AddOrUpdateSymbol("LastExternalScriptExitCode", exitCode);
            } else {
                Logger.Error("External Script +: NINA's symbol provider is not available; LastExternalScriptExitCode was not set to " + exitCode);
            }
        }

        public bool Validate() {
            var i = new List<string>();
            var sequenceCompleteCommand = ProcessedScript;
            if (ProcessedScriptError == null) {
                AddMissingCommand(i, sequenceCompleteCommand);
            } else if (!NINA.Sequencer.Logic.Expression.JustWarnings(ProcessedScriptError)) {
                i.Add(ProcessedScriptError);
            } else if (Script != null && !ExternalCommandExecutor.GetComandFromString(Script).Contains('{')) {
                AddMissingCommand(i, Script);
            }
            Issues = i;
            return i.Count == 0;
        }

        private static void AddMissingCommand(IList<string> issues, string commandLine) {
            if (!string.IsNullOrWhiteSpace(commandLine) && !ExternalCommandExecutor.CommandExists(commandLine)) {
                issues.Add(string.Format(Loc.Instance["LblExternalCommandNotFound"], ExternalCommandExecutor.GetComandFromString(commandLine)));
            }
        }

        public override void AfterParentChanged() {
            Validate();
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(ExternalScript)}, Script: {Script} ProcessedScript: {ProcessedScript}";
        }
    }
}
