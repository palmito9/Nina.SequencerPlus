using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;

using CoreCenter = NINA.Sequencer.SequenceItem.Platesolving.Center;
using CoreCoolCamera = NINA.Sequencer.SequenceItem.Camera.CoolCamera;
using CoreDitherAfterExposures = NINA.Sequencer.Trigger.Guider.DitherAfterExposures;
using CoreExternalScript = NINA.Sequencer.SequenceItem.Utility.ExternalScript;
using CoreGlobalVariable = NINA.Sequencer.SequenceItem.Expressions.GlobalVariable;
using CoreLoopWhile = NINA.Sequencer.Conditions.LoopWhile;
using CoreMoveFocuserAbsolute = NINA.Sequencer.SequenceItem.Focuser.MoveFocuserAbsolute;
using CoreMoveFocuserRelative = NINA.Sequencer.SequenceItem.Focuser.MoveFocuserRelative;
using CoreMoveRotatorMechanical = NINA.Sequencer.SequenceItem.Rotator.MoveRotatorMechanical;
using CoreResetVariable = NINA.Sequencer.SequenceItem.Expressions.ResetVariable;
using CoreResetVariableToDate = NINA.Sequencer.SequenceItem.Expressions.ResetVariableToDate;
using CoreSetSwitchValue = NINA.Sequencer.SequenceItem.Switch.SetSwitchValue;
using CoreSlewDomeAzimuth = NINA.Sequencer.SequenceItem.Dome.SlewDomeAzimuth;
using CoreSlewToAltAz = NINA.Sequencer.SequenceItem.Telescope.SlewScopeToAltAz;
using CoreSlewToRaDec = NINA.Sequencer.SequenceItem.Telescope.SlewScopeToRaDec;
using CoreSmartExposure = NINA.Sequencer.SequenceItem.Imaging.SmartExposure;
using CoreSwitchFilter = NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter;
using CoreTakeExposure = NINA.Sequencer.SequenceItem.Imaging.TakeExposure;
using CoreTakeManyExposures = NINA.Sequencer.SequenceItem.Imaging.TakeManyExposures;
using CoreTrainedDarkFlatExposure = NINA.Sequencer.SequenceItem.FlatDevice.TrainedDarkFlatExposure;
using CoreTrainedFlatExposure = NINA.Sequencer.SequenceItem.FlatDevice.TrainedFlatExposure;
using CoreVariable = NINA.Sequencer.SequenceItem.Expressions.Variable;
using CoreWaitForTimeSpan = NINA.Sequencer.SequenceItem.Utility.WaitForTimeSpan;
using CoreWaitUntil = NINA.Sequencer.SequenceItem.Utility.WaitUntil;
using CoreWaitUntilSafe = NINA.Sequencer.SequenceItem.SafetyMonitor.WaitUntilSafe;

namespace NINA.Plugin.SequencerPlus.Migration {
    [Export(typeof(ISequenceEntityUpgrader))]
    public sealed class SequencerPlusUpgrader : ISequenceEntityUpgrader {
        private sealed class MigrationDescriptor {
            public MigrationDescriptor(Func<ISequencerFactory, object> create = null, Action<JObject> rewrite = null) {
                Create = create;
                Rewrite = rewrite;
            }

            public Func<ISequencerFactory, object> Create { get; }
            public Action<JObject> Rewrite { get; }
        }

        private static readonly IReadOnlyDictionary<string, MigrationDescriptor> Migrations =
            new Dictionary<string, MigrationDescriptor>(StringComparer.Ordinal) {
                ["CVContainer"] = new(factory => factory.GetContainer<SequentialContainer>()),
                ["SetConstant"] = new(factory => factory.GetItem<CoreVariable>(), json => MoveString(json, "CValueExpr", "OriginalDefinition")),
                ["SetVariable"] = new(factory => factory.GetItem<CoreVariable>(), json => MoveString(json, "Definition", "OriginalDefinition")),
                ["SetGlobalVariable"] = new(factory => factory.GetItem<CoreGlobalVariable>(), json => MoveString(json, "Definition", "OriginalDefinition")),
                ["ResetVariable"] = new(factory => factory.GetItem<CoreResetVariable>(), json => MoveExpression(json, "ValueExpr", "Expr")),
                ["ResetVariableToDate"] = new(factory => factory.GetItem<CoreResetVariableToDate>(), json => {
                    Move(json, "Hour", "Hours");
                    Move(json, "Minute", "Minutes");
                    Move(json, "Second", "Seconds");
                }),
                ["IfConstant"] = new(factory => factory.GetContainer<ConditionalContainer>(), json => {
                    PromoteItems(json, "Instructions");
                    MoveString(json, "Predicate", "PredicateDefinition");
                }),
                ["LoopWhile"] = new(factory => factory.GetCondition<CoreLoopWhile>(), json => MoveString(json, "Predicate", "PredicateDefinition")),
                ["WaitUntil"] = new(factory => factory.GetItem<CoreWaitUntil>(), json => MoveString(json, "Predicate", "PredicateDefinition")),
                ["WaitForTimeSpan"] = new(factory => factory.GetItem<CoreWaitForTimeSpan>(), json => MoveDefinition(json, "WaitExpr", "TimeDefinition")),
                ["DitherAfterExposures"] = new(factory => factory.GetTrigger<CoreDitherAfterExposures>(), json => MoveDefinition(json, "AfterExpr", "AfterExposuresDefinition")),
                ["WaitUntilSafe"] = new(factory => factory.GetItem<CoreWaitUntilSafe>()),
                ["ExternalScript"] = new(factory => factory.GetItem<CoreExternalScript>()),
                ["CoolCamera"] = new(factory => factory.GetItem<CoreCoolCamera>(), json => {
                    MoveDefinition(json, "TemperatureExpr", "TemperatureDefinition");
                    MoveDefinition(json, "DurationExpr", "DurationDefinition");
                    MoveDefinition(json, "TempExpr", "TemperatureDefinition");
                    MoveDefinition(json, "DurExpr", "DurationDefinition");
                }),
                ["MoveFocuserAbsolute"] = new(factory => factory.GetItem<CoreMoveFocuserAbsolute>(), json => {
                    MoveDefinition(json, "PositionExpr", "PositionDefinition");
                    MoveDefinition(json, "PExpr", "PositionDefinition");
                }),
                ["MoveFocuserRelative"] = new(factory => factory.GetItem<CoreMoveFocuserRelative>(), json => {
                    MoveDefinition(json, "PositionExpr", "RelativePositionDefinition");
                    MoveDefinition(json, "PExpr", "RelativePositionDefinition");
                }),
                ["MoveRotatorMechanical"] = new(factory => factory.GetItem<CoreMoveRotatorMechanical>(), json => {
                    MoveDefinition(json, "PositionExpr", "MechanicalPositionDefinition");
                    MoveDefinition(json, "RExpr", "MechanicalPositionDefinition");
                }),
                ["SetSwitchValue"] = new(factory => factory.GetItem<CoreSetSwitchValue>(), json => MoveDefinition(json, "ValueExpr", "ValueDefinition")),
                ["SlewDomeAzimuth"] = new(factory => factory.GetItem<CoreSlewDomeAzimuth>(), json => MoveDefinition(json, "AzExpr", "AzimuthDegreesDefinition")),
                ["SlewToAltAz"] = new(factory => factory.GetItem<CoreSlewToAltAz>(), json => {
                    MoveDefinition(json, "AltExpr", "AltDefinition");
                    MoveDefinition(json, "AzExpr", "AzDefinition");
                }),
                ["SlewToRADec"] = new(factory => factory.GetItem<CoreSlewToRaDec>(), RewriteCoordinates),
                ["Center"] = new(factory => factory.GetItem<CoreCenter>(), RewriteCoordinates),
                ["SwitchFilter"] = new(factory => factory.GetItem<CoreSwitchFilter>(), json => MoveDefinition(json, "FExpr", "XfilterDefinition")),
                ["TakeExposure"] = new(factory => factory.GetItem<CoreTakeExposure>(), json => {
                    MoveDefinition(json, "EExpr", "ExposureTimeDefinition");
                    MoveDefinition(json, "GExpr", "GainDefinition");
                    MoveDefinition(json, "OExpr", "OffsetDefinition");
                }),
                ["TakeManyExposures"] = new(factory => factory.GetItem<CoreTakeManyExposures>(), json => MoveDefinition(json, "IterExpr", "IterationsDefinition")),
                ["SmartExposure"] = new(factory => factory.GetItem<CoreSmartExposure>(), json => MoveDefinition(json, "IterExpr", "IterationsDefinition")),
                ["TrainedFlatExposure"] = new(factory => factory.GetItem<CoreTrainedFlatExposure>()),
                ["TrainedDarkFlatExposure"] = new(factory => factory.GetItem<CoreTrainedDarkFlatExposure>()),
                ["IfThenElse"] = new(rewrite: RewritePredicate),
                ["ConditionalTrigger"] = new(rewrite: RewritePredicate),
                ["WhenSwitch"] = new(rewrite: RewritePredicate),
                ["InitializeArray"] = new(rewrite: json => RewriteArrayName(json, "Identifier")),
                ["ForEachInArray"] = new(rewrite: json => RewriteArrayName(json, "Array")),
                ["GetArray"] = new(rewrite: json => {
                    RewriteArrayName(json, "Identifier");
                    MoveDefinition(json, "IExpr", "IndexDefinition");
                    MoveDefinition(json, "VExpr", "ResultVariableDefinition");
                }),
                ["PutArray"] = new(rewrite: json => {
                    RewriteArrayName(json, "Identifier");
                    MoveDefinition(json, "IExpr", "IndexDefinition");
                    MoveDefinition(json, "VExpr", "ValueDefinition");
                }),
                ["Call"] = new(rewrite: RewriteCall),
                ["Return"] = new(rewrite: json => {
                    MoveDefinition(json, "RExpr", "ResultDefinition");
                    MoveString(json, "RelativePositionExpr", "ResultDefinition");
                }),
                ["RepeatUntilAllSucceed"] = new(rewrite: json => MoveDefinition(json, "WaitExpr", "WaitSecondsDefinition")),
                ["AddImagePattern"] = new(rewrite: json => MoveDefinition(json, "Expr", "ValueDefinition"))
            };

        public string Name { get; set; } = "Sequencer+ core expression migration";

        public SequenceUpgradeStage Stages => SequenceUpgradeStage.Create | SequenceUpgradeStage.AfterPopulate;

        public object Upgrade(SequenceUpgradeContext context, SequenceUpgradeStage stage, object current) {
            if (stage == SequenceUpgradeStage.Create) {
                var legacyType = ShortType(context.OriginalTypeString);
                RewriteJson(context.Json, legacyType);
                if (context.Factory != null && Migrations.TryGetValue(legacyType, out var migration) && migration.Create != null) {
                    return migration.Create(context.Factory) ?? current;
                }
                return current;
            }
            return current;
        }

        private static void RewriteJson(JObject json, string type) {
            NormalizeExpressionObjects(json);
            RewriteExpressionStrings(json);
            if (Migrations.TryGetValue(type, out var migration)) {
                migration.Rewrite?.Invoke(json);
            }
        }

        private static void RewriteCoordinates(JObject json) {
            MoveDefinition(json, "RAExpr", "RaDefinition");
            MoveDefinition(json, "DecExpr", "DecDefinition");
        }

        private static void RewritePredicate(JObject json) {
            MoveDefinition(json, "IfExpr", "PredicateDefinition");
            MoveString(json, "Predicate", "PredicateDefinition");
        }

        private static void RewriteArrayName(JObject json, string legacyStringProperty) {
            MoveDefinition(json, "NameExpr", "ArrayNameDefinition");
            MoveString(json, legacyStringProperty, "ArrayNameDefinition");
        }

        private static void RewriteCall(JObject json) {
            for (var argument = 1; argument <= 6; argument++) {
                MoveDefinition(json, $"Arg{argument}Expr", $"Argument{argument}Definition");
            }
            MoveDefinition(json, "ResultExpr", "ResultVariableDefinition");
        }

        private static void NormalizeExpressionObjects(JToken token) {
            if (token is JObject obj) {
                if (obj["Expression"] is JToken legacyDefinition && obj["Definition"] == null) {
                    obj["Definition"] = legacyDefinition;
                    obj.Remove("Expression");
                }
                foreach (var child in obj.Properties().Select(property => property.Value).ToArray()) {
                    NormalizeExpressionObjects(child);
                }
            } else if (token is JArray array) {
                foreach (var child in array) {
                    NormalizeExpressionObjects(child);
                }
            }
        }

        private static void RewriteExpressionStrings(JToken token) {
            if (token is JObject obj) {
                foreach (var property in obj.Properties()) {
                    if (property.Value.Type == JTokenType.String && IsExpressionProperty(property.Name)) {
                        property.Value = LegacyExpressionAliases.Rewrite(property.Value.Value<string>());
                    } else {
                        RewriteExpressionStrings(property.Value);
                    }
                }
            } else if (token is JArray array) {
                foreach (var child in array) {
                    RewriteExpressionStrings(child);
                }
            }
        }

        private static bool IsExpressionProperty(string name) {
            return name.Contains("Expr", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Definition", StringComparison.OrdinalIgnoreCase)
                || name is "Predicate" or "Message" or "Script" or "Pattern";
        }

        private static void PromoteItems(JObject json, string sourceName) {
            if (json[sourceName] is JObject source && source["Items"] != null) {
                json["Items"] = source["Items"];
            }
            json.Remove(sourceName);
        }

        private static void MoveExpression(JObject json, string sourceName, string targetName) {
            if (json[sourceName] is JObject source) {
                var definition = source["Definition"] ?? source["Expression"];
                if (definition != null && json[targetName] == null) {
                    json[targetName] = new JObject { ["Definition"] = definition };
                }
                json.Remove(sourceName);
            }
        }

        private static void MoveDefinition(JObject json, string sourceName, string targetName) {
            if (json[sourceName] is JObject source) {
                var definition = source["Definition"] ?? source["Expression"];
                if (definition != null && json[targetName] == null) {
                    json[targetName] = definition;
                }
                json.Remove(sourceName);
            }
        }

        private static void MoveString(JObject json, string sourceName, string targetName) {
            if (json[sourceName] is JValue value) {
                if (json[targetName] == null) {
                    json[targetName] = LegacyExpressionAliases.Rewrite(value.Value<string>());
                }
                json.Remove(sourceName);
            }
        }

        private static void Move(JObject json, string sourceName, string targetName) {
            if (json[sourceName] is JToken value) {
                if (json[targetName] == null) {
                    json[targetName] = value;
                }
                json.Remove(sourceName);
            }
        }

        private static string ShortType(string assemblyQualifiedName) {
            if (string.IsNullOrWhiteSpace(assemblyQualifiedName)) {
                return string.Empty;
            }
            var fullName = assemblyQualifiedName.Split(',')[0];
            return fullName.Substring(fullName.LastIndexOf('.') + 1);
        }
    }
}