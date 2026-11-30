using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Sequencer;
using NUnit.Framework;
using System;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ══════════════════════════════════════════════════════════════
    // Full upgrader pipeline integration test.
    //
    // The v4 upgrader uses the canonical NINA ISequenceEntityUpgrader
    // pattern:
    //
    //   Stage 1 (BeforeCreate)  — rewrite v3 JObject → v4-shaped JObject
    //                              (rewrite $type, rename keys, reshape
    //                              v3 Expr → v4 Expression).
    //   Stage 2 (Create)         — pre-construct NINA Variable / GlobalVariable
    //                              with OriginalExpr initialized so Populate's
    //                              OriginalDefinition setter does not NRE.
    //   Stage 4 (AfterCreate)    — strip / rename v3 JSON keys that would
    //                              collide with v4 generator-emitted props
    //                              (Predicate, IfExpr, …).
    //   Stage 8 (AfterPopulate)  — final fixup for v3 plugin types that
    //                              SURVIVE in v4 (ConditionalTrigger,
    //                              IfThenElse, …).
    //
    // After Stage 1 the JObject is fully v4-shaped, NINA's default Create
    // (Factory.GetItem<T>()) constructs the right v4 type, and Populate()
    // writes the v4 properties.  These tests drive that exact flow.
    // ══════════════════════════════════════════════════════════════
    [TestFixture]
    public class UpgraderPipelineIntegrationTests {

        private static SequenceUpgradeContext MakeUpgradeContext(string originalType, JObject json) {
            return new SequenceUpgradeContext {
                Serializer         = JsonSerializer.CreateDefault(),
                RequestedType      = typeof(object),
                Json               = json,
                OriginalTypeString = originalType,
                Factory            = null
            };
        }

        private static JObject Stage1(string originalType, JObject json) {
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var ctx = MakeUpgradeContext(originalType, json);
            object result = upgrader.Upgrade(ctx, SequenceUpgradeStage.BeforeCreate, null);
            return result as JObject ?? json;
        }

        private static void RunStage4Populate<T>(JObject v3Json, T liveObject, string originalType) {
            SequencerPlusUpgrader.PreUpgradeInstruction(originalType, v3Json);
            var serializer = JsonSerializer.CreateDefault();
            using var reader = v3Json.CreateReader();
            serializer.Populate(reader, liveObject);
        }

        // ──────────────────────────────────────────────────────────
        // Stage 4 + Populate — for v3 plugin types that survive in v4
        // (regression: v3 Predicate:null would crash on the generator-
        // emitted partial Double Predicate).
        // ──────────────────────────────────────────────────────────

        // ──────────────────────────────────────────────────────────
        // IfThenElse — v3 IfCommand shape (IfExpr + Instructions + ElseInstructions)
        // → v4 ConditionalContainer shape (PredicateExpression + Items + ElseInstructions).
        // ──────────────────────────────────────────────────────────

        internal const string IfThenElseType = "NINA.Plugin.SequencerPlus.IfThenElse, NINA.Plugin.SequencerPlus";
        internal const string ElseContainerType = "NINA.Plugin.SequencerPlus.ElseContainer, NINA.Plugin.SequencerPlus";
        internal const string ItemCollectionType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private const string V3IfContainerType = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus";
        private const string BreakType = "NINA.Plugin.SequencerPlus.Break, NINA.Plugin.SequencerPlus";
        private const string WaitIndefinitelyType = "NINA.Plugin.SequencerPlus.WaitIndefinitely, NINA.Plugin.SequencerPlus";
        private const string SequentialStrategyType = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer";

        private static JObject V3Branch(string id, string itemsId, string itemId, string itemType, string itemName, string parentRef) {
            return new JObject {
                ["$id"] = id,
                ["$type"] = V3IfContainerType,
                ["Strategy"] = new JObject { ["$type"] = SequentialStrategyType },
                ["Name"] = "If/Then/Else",
                ["Items"] = new JObject {
                    ["$id"] = itemsId,
                    ["$type"] = ItemCollectionType,
                    ["$values"] = new JArray(new JObject {
                        ["$id"] = itemId,
                        ["$type"] = itemType,
                        ["Name"] = itemName,
                        ["Parent"] = new JObject { ["$ref"] = id }
                    })
                },
                ["Parent"] = new JObject { ["$ref"] = parentRef }
            };
        }

        // Mirrors a real v3 If/Then/Else (FOCUS POSITION.template.json); parentRef is the enclosing container's $id.
        internal static JObject V3IfThenElseJson(string parentRef, string predicate) {
            return new JObject {
                ["$id"] = "15",
                ["$type"] = IfThenElseType,
                ["ElseInstructions"] = V3Branch("30", "31", "32", WaitIndefinitelyType, "else", parentRef),
                ["Predicate"] = JValue.CreateNull(),
                ["IfExpr"] = new JObject {
                    ["$id"] = "16",
                    ["$type"] = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = predicate,
                    ["Type"] = "Any"
                },
                ["Condition"] = JValue.CreateNull(),
                ["Instructions"] = V3Branch("20", "21", "22", BreakType, "then", parentRef),
                ["Parent"] = new JObject { ["$ref"] = parentRef },
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            };
        }

        [Test]
        public void IfThenElse_V3_ReshapedToConditionalContainerShape() {
            var result = Stage1(IfThenElseType, V3IfThenElseJson("1", "TIME > 0"));

            result["$type"]!.ToString().Should().Be(IfThenElseType);
            result["PredicateExpression"]!["Definition"]!.ToString().Should().Be("NINA_Uptime > 0",
                "v3 IfExpr becomes the Conditional Instruction Set predicate, with v3 symbols upgraded");
            result.ContainsKey("IfExpr").Should().BeFalse();
            result.ContainsKey("Predicate").Should().BeFalse("a null Predicate would throw on the generated double");
            result.ContainsKey("Condition").Should().BeFalse();
            result.ContainsKey("Instructions").Should().BeFalse();
        }

        [Test]
        public void IfThenElse_V3_ThenItemsMovedToItemsAndReparented() {
            var result = Stage1(IfThenElseType, V3IfThenElseJson("1", "x > 0"));

            var then = (JArray)result["Items"]!["$values"]!;
            then.Should().HaveCount(1);
            then[0]["Name"]!.ToString().Should().Be("then");
            then[0]["Parent"]!["$ref"]!.ToString().Should().Be("15",
                "the removed Instructions container's $id would no longer resolve");
        }

        [Test]
        public void IfThenElse_V3_ElseBranchBecomesElseContainerOwnedByIfThenElse() {
            var result = Stage1(IfThenElseType, V3IfThenElseJson("1", "x > 0"));

            var elseObj = (JObject)result["ElseInstructions"]!;
            elseObj["$type"]!.ToString().Should().Be(ElseContainerType);
            elseObj["Parent"]!["$ref"]!.ToString().Should().Be("15", "v3 attached the else branch to the grandparent");
            elseObj["Items"]!["$values"]![0]!["Parent"]!["$ref"]!.ToString().Should().Be("30",
                "else items keep pointing at their own (retyped) container");
        }

        [Test]
        public void IfThenElse_V4Shape_IsLeftUntouched() {
            var json = new JObject {
                ["$id"] = "15",
                ["$type"] = IfThenElseType,
                ["PredicateExpression"] = new JObject {
                    ["$type"] = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                    ["Definition"] = "x > 0"
                },
                ["Items"] = new JObject { ["$type"] = ItemCollectionType, ["$values"] = new JArray() },
                ["ElseInstructions"] = new JObject { ["$type"] = ElseContainerType }
            };
            string before = json.ToString();

            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };
            var result = upgrader.Upgrade(MakeUpgradeContext(IfThenElseType, json), SequenceUpgradeStage.BeforeCreate, null);

            result.Should().BeNull("Stage 1 returns `current` when it does not rewrite");
            json.ToString().Should().Be(before);
        }

        [Test]
        public void ConditionalTrigger_V3JsonWithStringPredicate_DeserializesWithoutThrowing() {
            var v3Json = new JObject {
                ["$type"]               = "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus",
                ["Predicate"]           = "1==1",
                ["PredicateExpression"] = new JObject {
                    ["$type"]      = "NINA.Sequencer.Logic.Expression, NINA.Sequencer",
                    ["Definition"] = "1==1"
                },
                ["PredicateDefinition"] = "1==1"
            };

            var ct = new ConditionalTrigger();
            FluentActions.Invoking(() =>
                RunStage4Populate(v3Json, ct, "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus"))
                .Should().NotThrow();

            v3Json.ContainsKey("iPredicate").Should().BeTrue();
            ((string)v3Json["iPredicate"]).Should().Be("1==1");
        }

        [Test]
        public void WhenSwitch_V3JsonWithNullPredicate_DeserializesWithoutThrowing() {
            var v3Json = new JObject {
                ["$type"]     = "NINA.Plugin.SequencerPlus.WhenSwitch, NINA.Plugin.SequencerPlus",
                ["Predicate"] = JValue.CreateNull(),
                ["IfExpr"]    = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "RainRate > 0",
                    ["Type"]       = "Any"
                }
            };

            SequencerPlusUpgrader.PreUpgradeInstruction(
                "NINA.Plugin.SequencerPlus.WhenSwitch, NINA.Plugin.SequencerPlus", v3Json);

            v3Json.ContainsKey("Predicate").Should().BeFalse();
            v3Json.ContainsKey("IfExpr").Should().BeFalse();
            v3Json.ContainsKey("iIfExpr").Should().BeTrue();
        }

        // ──────────────────────────────────────────────────────────
        // Stage 1 redirects — deleted-v3 types are rewritten to NINA-native
        // v4 $type + v4-shaped property keys + v4 Expression nested objects.
        //
        // These cover EXACTLY the regression the user reported:
        // "many <Unknown instruction ... *NOT AVAILABLE IN POWERUPS 4>
        //  when I drag'n'dropping a template. It includes but not limited
        //  to NINA.Plugin.SequencerPlus.ResetVariable, .ResetVariableToDate,
        //  .SetVariable, .SlewToAltAz."
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage1_SetVariable_RewritesToNinaVariable_AndRenamesKeys() {
            var v3Json = new JObject {
                ["$type"]      = "NINA.Plugin.SequencerPlus.SetVariable, NINA.Plugin.SequencerPlus",
                ["Variable"]   = "myVar",
                ["OValueExpr"] = "42",
                ["CValueExpr"] = "42",
                ["OValue"]     = "42",
                ["CValue"]     = "42"
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.SetVariable, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer");
            rewritten["Identifier"]?.ToString().Should().Be("myVar");
            rewritten["OriginalDefinition"]?.ToString().Should().Be("42");
            rewritten.ContainsKey("Variable").Should().BeFalse();
            rewritten.ContainsKey("OValueExpr").Should().BeFalse();
            rewritten.ContainsKey("CValueExpr").Should().BeFalse();
            rewritten.ContainsKey("OValue").Should().BeFalse();
            rewritten.ContainsKey("CValue").Should().BeFalse();
        }

        [Test]
        public void Stage1_OldSetVariable_RewritesToNinaVariable() {
            var v3Json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.OldSetVariable, NINA.Plugin.SequencerPlus",
                ["Variable"] = "x",
                ["OValueExpr"] = "10"
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.OldSetVariable, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer");
            rewritten["Identifier"]?.ToString().Should().Be("x");
            rewritten["OriginalDefinition"]?.ToString().Should().Be("10");
        }

        [Test]
        public void Stage1_SetGlobalVariable_RewritesToNinaGlobalVariable() {
            var v3Json = new JObject {
                ["$type"]              = "NINA.Plugin.SequencerPlus.SetGlobalVariable, NINA.Plugin.SequencerPlus",
                ["Identifier"]         = "G",
                ["OriginalDefinition"] = "TIME"
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.SetGlobalVariable, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Expressions.GlobalVariable, NINA.Sequencer");
            rewritten["Identifier"]?.ToString().Should().Be("G");
            // TIME → NINA_Uptime via SymbolUpgradeMap
            rewritten["OriginalDefinition"]?.ToString().Should().Be("NINA_Uptime");
        }

        [Test]
        public void Stage1_ResetVariable_RewritesToNinaResetVariable_AndReshapesExpr() {
            var v3Json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus",
                ["Variable"] = "x",
                ["Expr"]     = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "TIME + 1",
                    ["Type"]       = "Any"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.ResetVariable, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Expressions.ResetVariable, NINA.Sequencer");
            rewritten["Variable"]?.ToString().Should().Be("x");

            var expr = rewritten["Expr"] as JObject;
            expr.Should().NotBeNull(
                "v3 Expr must be reshaped to a v4 Expression object with the same key 'Expr'");
            expr["$type"].ToString().Should().Be("NINA.Sequencer.Logic.Expression, NINA.Sequencer");
            expr["Definition"]?.ToString().Should().Be("NINA_Uptime + 1");
            expr.ContainsKey("Expression").Should().BeFalse(
                "v3 'Expression' field must become v4 'Definition'");
        }

        [Test]
        public void Stage1_ResetVariableToDate_RewritesToNinaResetVariableToDate() {
            var v3Json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.ResetVariableToDate, NINA.Plugin.SequencerPlus",
                ["Variable"] = "x",
                ["Hours"]    = 22,
                ["Minutes"]  = 30,
                ["Seconds"]  = 0,
                ["Expr"]     = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "0"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.ResetVariableToDate, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Expressions.ResetVariableToDate, NINA.Sequencer");
            rewritten["Variable"]?.ToString().Should().Be("x");
            ((int)rewritten["Hours"]).Should().Be(22);
            ((int)rewritten["Minutes"]).Should().Be(30);

            var expr = rewritten["Expr"] as JObject;
            expr.Should().NotBeNull();
            expr["Definition"]?.ToString().Should().Be("0");
        }

        [Test]
        public void Stage1_SlewToAltAz_RewritesToNinaSlewScopeToAltAz_AndRenamesExprToExpression() {
            var v3Json = new JObject {
                ["$type"]  = "NINA.Plugin.SequencerPlus.SlewToAltAz, NINA.Plugin.SequencerPlus",
                ["AzExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "180"
                },
                ["AltExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "45"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.SlewToAltAz, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Telescope.SlewScopeToAltAz, NINA.Sequencer");
            rewritten.ContainsKey("AzExpr").Should().BeFalse(
                "v3 AzExpr must be renamed to v4 AzExpression");
            rewritten.ContainsKey("AltExpr").Should().BeFalse();
            (rewritten["AzExpression"]  as JObject)?["Definition"]?.ToString().Should().Be("180");
            (rewritten["AltExpression"] as JObject)?["Definition"]?.ToString().Should().Be("45");
        }

        [Test]
        public void Stage1_SlewToRADec_RewritesToNinaSlewScopeToRaDec_AndRenamesRaDecExpr() {
            var v3Json = new JObject {
                ["$type"]  = "NINA.Plugin.SequencerPlus.SlewToRADec, NINA.Plugin.SequencerPlus",
                ["RAExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "12.5"
                },
                ["DecExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "Declination"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.SlewToRADec, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Telescope.SlewScopeToRaDec, NINA.Sequencer");
            (rewritten["RaExpression"]  as JObject)?["Definition"]?.ToString().Should().Be("12.5");
            // Declination → Mount_DeclinationJ2000 via SymbolUpgradeMap
            (rewritten["DecExpression"] as JObject)?["Definition"]?.ToString().Should().Be("Mount_DeclinationJ2000");
        }

        [Test]
        public void Stage1_Center_RewritesToNinaCenter_AndRenamesRaDecExpr() {
            var v3Json = new JObject {
                ["$type"]  = "NINA.Plugin.SequencerPlus.Center, NINA.Plugin.SequencerPlus",
                ["RAExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "5"
                },
                ["DecExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "30"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.Center, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Platesolving.Center, NINA.Sequencer");
            (rewritten["RaExpression"]  as JObject)?["Definition"]?.ToString().Should().Be("5");
            (rewritten["DecExpression"] as JObject)?["Definition"]?.ToString().Should().Be("30");
        }

        [Test]
        public void Stage1_CoolCamera_RewritesToNinaCoolCamera() {
            var v3Json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.CoolCamera, NINA.Plugin.SequencerPlus",
                ["TempExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "-20"
                },
                ["DurExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "5"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.CoolCamera, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Camera.CoolCamera, NINA.Sequencer");
            (rewritten["TemperatureExpression"] as JObject)?["Definition"]?.ToString().Should().Be("-20");
            (rewritten["DurationExpression"]    as JObject)?["Definition"]?.ToString().Should().Be("5");
        }

        [Test]
        public void Stage1_LoopWhile_RewritesToNinaLoopWhile() {
            var v3Json = new JObject {
                ["$type"]         = "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus",
                ["PredicateExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "true"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.Conditions.LoopWhile, NINA.Sequencer");
            (rewritten["PredicateExpression"] as JObject)?["Definition"]?.ToString().Should().Be("true");
        }

        [Test]
        public void Stage1_TakeExposure_RewritesAndRenamesAllExprs() {
            var v3Json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.TakeExposure, NINA.Plugin.SequencerPlus",
                ["EExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "60"
                },
                ["GExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "100"
                },
                ["OExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "50"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.TakeExposure, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Imaging.TakeExposure, NINA.Sequencer");
            (rewritten["ExposureTimeExpression"] as JObject)?["Definition"]?.ToString().Should().Be("60");
            (rewritten["GainExpression"]         as JObject)?["Definition"]?.ToString().Should().Be("100");
            (rewritten["OffsetExpression"]       as JObject)?["Definition"]?.ToString().Should().Be("50");
        }

        [Test]
        public void Stage1_Log_RewritesToNinaAnnotation_ScriptToText() {
            var v3Json = new JObject {
                ["$type"]  = "NINA.Plugin.SequencerPlus.Log, NINA.Plugin.SequencerPlus",
                ["Script"] = "hello"
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.Log, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Utility.Annotation, NINA.Sequencer");
            rewritten["Text"]?.ToString().Should().Be("hello");
            rewritten.ContainsKey("Script").Should().BeFalse();
        }

        [Test]
        public void Stage1_DitherAfterExposures_RewritesToNinaTrigger() {
            var v3Json = new JObject {
                ["$type"]     = "NINA.Plugin.SequencerPlus.DitherAfterExposures, NINA.Plugin.SequencerPlus",
                ["AfterExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "1"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.DitherAfterExposures, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.Trigger.Guider.DitherAfterExposures, NINA.Sequencer");
            (rewritten["AfterExposuresExpression"] as JObject)?["Definition"]?.ToString().Should().Be("1");
        }

        [Test]
        public void Stage1_TakeManyExposures_RewritesContainerOuterType() {
            var v3Json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.TakeManyExposures, NINA.Plugin.SequencerPlus",
                ["Items"]    = new JArray(),
                ["Conditions"] = new JArray()
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.TakeManyExposures, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Imaging.TakeManyExposures, NINA.Sequencer");
        }

        [Test]
        public void Stage1_SmartExposure_RewritesContainerOuterType() {
            var v3Json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.SmartExposure, NINA.Plugin.SequencerPlus"
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.SmartExposure, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Imaging.SmartExposure, NINA.Sequencer");
        }

        [Test]
        public void Stage1_TrainedFlatExposure_RewritesContainerOuterType() {
            var v3Json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.TrainedFlatExposure, NINA.Plugin.SequencerPlus"
            };
            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.TrainedFlatExposure, NINA.Plugin.SequencerPlus", v3Json);
            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.FlatDevice.TrainedFlatExposure, NINA.Sequencer");
        }

        [Test]
        public void Stage1_TrainedDarkFlatExposure_RewritesContainerOuterType() {
            var v3Json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.TrainedDarkFlatExposure, NINA.Plugin.SequencerPlus"
            };
            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.TrainedDarkFlatExposure, NINA.Plugin.SequencerPlus", v3Json);
            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.FlatDevice.TrainedDarkFlatExposure, NINA.Sequencer");
        }

        [Test]
        public void Stage1_MoveFocuserAbsolute_RewritesAndRenamesExpr() {
            var v3Json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.MoveFocuserAbsolute, NINA.Plugin.SequencerPlus",
                ["PExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "FocuserPosition + 100"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.MoveFocuserAbsolute, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Focuser.MoveFocuserAbsolute, NINA.Sequencer");
            (rewritten["PositionExpression"] as JObject)?["Definition"]?.ToString().Should().Be(
                "Focuser_Position + 100");
        }

        [Test]
        public void Stage1_WaitForTimeSpan_RewritesAndRenamesExpr() {
            var v3Json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.WaitForTimeSpan, NINA.Plugin.SequencerPlus",
                ["WaitExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "60"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.WaitForTimeSpan, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be(
                "NINA.Sequencer.SequenceItem.Utility.WaitForTimeSpan, NINA.Sequencer");
            (rewritten["TimeExpression"] as JObject)?["Definition"]?.ToString().Should().Be("60");
        }

        // ──────────────────────────────────────────────────────────
        // Variable family OriginalExpr / OriginalDefinition setter
        // upstream-bug guard.  NINA's parameterless Variable ctor
        // leaves OriginalExpr=null and the OriginalDefinition setter
        // does `OriginalExpr.Definition = value;` without a null check,
        // so it NREs.  This proves Stage 2 has to pre-construct via
        // Factory + InitOriginalExpr before Populate runs.
        // ──────────────────────────────────────────────────────────

        [Test]
        public void NinaVariable_FreshInstance_OriginalExprIsNull_OriginalDefinitionSetterNREs() {
            var v = new NINA.Sequencer.SequenceItem.Expressions.Variable();
            v.OriginalExpr.Should().BeNull(
                "NINA's parameterless Variable ctor leaves OriginalExpr null — Stage 2 must " +
                "initialize it explicitly before Populate writes OriginalDefinition");

            FluentActions.Invoking(() => v.OriginalDefinition = "42")
                .Should().Throw<NullReferenceException>(
                    "OriginalDefinition setter does `OriginalExpr.Definition = value` with no null guard");
        }

        // ──────────────────────────────────────────────────────────
        // Stage 8 early-out — NINA-native v4 instances (the result of
        // Stage 1 redirect + NINA's Create + Populate) must not be
        // touched by Stage 8's v3-shape reflection switch.  The
        // namespace early-out at the top of UpgradeInstruction guards
        // this.
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_EarlyOuts_OnNinaNativeInstance() {
            var ninaVariable = new NINA.Sequencer.SequenceItem.Expressions.Variable();
            var ctx = MakeUpgradeContext(
                "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer",
                new JObject { ["$type"] = "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer" });
            var upgrader = new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };

            object result = null;
            FluentActions.Invoking(() =>
                    result = upgrader.Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, ninaVariable))
                .Should().NotThrow(
                    "Stage 8 must NOT try to process NINA-native instances — they don't need migration");
            result.Should().BeSameAs(ninaVariable);
            ((NINA.Sequencer.SequenceItem.ISequenceItem)ninaVariable).Name.Should().NotContain("NOT AVAILABLE");
        }

        // ──────────────────────────────────────────────────────────
        // Unknown / unhandled v3 types — Stage 1 returns null so the
        // upgrader chains to `current` (no change).  NINA's default
        // Create then runs, may fail, and the user sees UnknownSequence
        // Item — but only for types we genuinely don't support.
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage1_UnknownType_ReturnsNullJObject() {
            var v3Json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.SomeUnknownThing, NINA.Plugin.SequencerPlus"
            };
            JObject result = SequencerPlusUpgrader.Stage1TypeRedirect(
                "NINA.Plugin.SequencerPlus.SomeUnknownThing, NINA.Plugin.SequencerPlus", v3Json);
            result.Should().BeNull("only known-deleted v3 types are redirected; unknowns fall through");
        }

        [Test]
        public void Stage1_NinaNativeType_ReturnsNullJObject() {
            // v4-saved JSON re-loading must not be touched by Stage 1.
            var v4Json = new JObject {
                ["$type"]              = "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer",
                ["Identifier"]         = "x",
                ["OriginalDefinition"] = "42"
            };
            JObject result = SequencerPlusUpgrader.Stage1TypeRedirect(
                "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer", v4Json);
            result.Should().BeNull();
        }

        [Test]
        public void Stage1_ExternalScript_KeepsItsType_AndUpgradesItsPlaceholders() {
            const string type = "NINA.Plugin.SequencerPlus.ExternalScript, NINA.Plugin.SequencerPlus";
            var v3Json = new JObject {
                ["$type"]  = type,
                ["Script"] = "\"C:\\scripts\\log.bat\" {SensorTemp} \"code {EXITCODE}\""
            };
            JObject result = SequencerPlusUpgrader.Stage1TypeRedirect(type, v3Json);
            result.Should().NotBeNull();
            result["$type"]!.ToString().Should().Be(type, "External Script + is an S+ instruction again");
            result["Script"]!.ToString().Should().Be("\"C:\\scripts\\log.bat\" {Camera_Temperature} \"code {NINA_LastExternalScriptExitCode}\"");
        }

        // ──────────────────────────────────────────────────────────
        // ReshapeV3Expr helper coverage — handles the corner cases
        // (missing key, string-typed Expr, object-typed Expr).
        // ──────────────────────────────────────────────────────────

        [Test]
        public void ReshapeV3Expr_MissingKey_LeavesParentUnchanged() {
            var parent = new JObject { ["Other"] = "stays" };
            SequencerPlusUpgrader.ReshapeV3Expr(parent, "Missing", "Renamed");
            parent.ContainsKey("Renamed").Should().BeFalse();
            parent["Other"]?.ToString().Should().Be("stays");
        }

        [Test]
        public void ReshapeV3Expr_StringValue_ProducesV4ExpressionObject() {
            var parent = new JObject { ["E"] = "1 + 1" };
            SequencerPlusUpgrader.ReshapeV3Expr(parent, "E", "EExpression");
            parent.ContainsKey("E").Should().BeFalse();
            var expr = parent["EExpression"] as JObject;
            expr.Should().NotBeNull();
            expr["$type"].ToString().Should().Be("NINA.Sequencer.Logic.Expression, NINA.Sequencer");
            expr["Definition"]?.ToString().Should().Be("1 + 1");
        }

        [Test]
        public void ReshapeV3Expr_EmptyDefinition_DropsKeyEntirely() {
            // Empty string definition — drop entirely (NINA's ctor will provide a default).
            var parent = new JObject {
                ["E"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = ""
                }
            };
            SequencerPlusUpgrader.ReshapeV3Expr(parent, "E");
            parent.ContainsKey("E").Should().BeFalse();
        }

        // ══════════════════════════════════════════════════════════════
        // REGRESSION: "WAIT FOR TIME" template failed to load with
        //   JsonSerializationException → InvalidOperationException → InvalidCastException
        // because v3 LoopWhile serialized `"Predicate": null`, and NINA's
        // LoopWhile generates `[IsExpression] partial double Predicate`
        // (emitted as a [JsonProperty] non-nullable double).  Stage 1
        // redirected the $type but left `Predicate: null`, so NINA's
        // Populate threw converting null → double, aborting the WHOLE
        // template (and any template referencing it).
        //
        // ReshapeV3Expr now strips the v4-generated scalar proxy.
        // ══════════════════════════════════════════════════════════════

        [Test]
        public void ReshapeV3Expr_StripsCollidingScalarProxy_Predicate() {
            // The exact LoopWhile node shape from WAIT FOR TIME.
            var parent = new JObject {
                ["Predicate"]     = JValue.CreateNull(),
                ["PredicateExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "wait_for_time - now() > 0",
                    ["Type"]       = "Any"
                }
            };

            SequencerPlusUpgrader.ReshapeV3Expr(parent, "PredicateExpr", "PredicateExpression");

            parent.ContainsKey("Predicate").Should().BeFalse(
                "the null v3 scalar proxy must be stripped — it would throw converting null → double");
            parent.ContainsKey("PredicateExpr").Should().BeFalse();
            (parent["PredicateExpression"] as JObject)?["Definition"]?.ToString()
                .Should().Be("wait_for_time - now() > 0");
        }

        [Test]
        public void ReshapeV3Expr_StripsCollidingScalarProxy_Time() {
            var parent = new JObject {
                ["Time"]     = 0,
                ["WaitExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "wait_delay"
                }
            };

            SequencerPlusUpgrader.ReshapeV3Expr(parent, "WaitExpr", "TimeExpression");

            parent.ContainsKey("Time").Should().BeFalse(
                "the stale v3 Time scalar must be stripped so TimeExpression is authoritative");
            (parent["TimeExpression"] as JObject)?["Definition"]?.ToString().Should().Be("wait_delay");
        }

        [Test]
        public void ReshapeV3Expr_StripsScalar_CaseInsensitive() {
            // v3 "RA" scalar would still bind to v4 "Ra" (Newtonsoft is case-insensitive).
            var parent = new JObject {
                ["RA"]     = JValue.CreateNull(),
                ["RAExpr"] = "12.5"
            };
            SequencerPlusUpgrader.ReshapeV3Expr(parent, "RAExpr", "RaExpression");
            parent.ContainsKey("RA").Should().BeFalse();
            (parent["RaExpression"] as JObject)?["Definition"]?.ToString().Should().Be("12.5");
        }

        [Test]
        public void Stage1_LoopWhile_StripsNullPredicate_FromRealTemplateNode() {
            // Verbatim LoopWhile node from WAIT FOR TIME.template.json.
            var v3Json = new JObject {
                ["$type"]         = "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus",
                ["Predicate"]     = JValue.CreateNull(),
                ["PredicateExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "wait_for_time - now() > 0",
                    ["Type"]       = "Any"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus", v3Json);

            rewritten["$type"].ToString().Should().Be("NINA.Sequencer.Conditions.LoopWhile, NINA.Sequencer");
            rewritten.ContainsKey("Predicate").Should().BeFalse();
            (rewritten["PredicateExpression"] as JObject)?["Definition"]?.ToString()
                .Should().Be("wait_for_time - now() > 0");
        }

        // ── End-to-end Newtonsoft proof: the crash exists, and Stage 1 prevents it ──

        [Test]
        public void NinaLoopWhile_PopulateNullPredicate_Throws_ProvingTheBug() {
            // This is the actual failure the user hit: null → the generated
            // [JsonProperty] double Predicate throws during Populate.
            var loopWhile = new NINA.Sequencer.Conditions.LoopWhile();
            var crashingJson = new JObject { ["Predicate"] = JValue.CreateNull() };

            var serializer = JsonSerializer.CreateDefault();
            using var reader = crashingJson.CreateReader();

            FluentActions.Invoking(() => serializer.Populate(reader, loopWhile))
                .Should().Throw<JsonSerializationException>(
                    "populating null into the generated non-nullable double Predicate is exactly the " +
                    "JsonSerializationException→InvalidCastException that aborted the WAIT FOR TIME load");
        }

        [Test]
        public void NinaLoopWhile_PopulateAfterStage1_DoesNotThrow_AndKeepsExpression() {
            var v3Json = new JObject {
                ["$type"]         = "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus",
                ["Predicate"]     = JValue.CreateNull(),
                ["PredicateExpr"] = new JObject {
                    ["$type"]      = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "wait_for_time - now() > 0",
                    ["Type"]       = "Any"
                }
            };

            JObject rewritten = Stage1(
                "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus", v3Json);

            var loopWhile = new NINA.Sequencer.Conditions.LoopWhile();
            var serializer = JsonSerializer.CreateDefault();
            using var reader = rewritten.CreateReader();

            FluentActions.Invoking(() => serializer.Populate(reader, loopWhile))
                .Should().NotThrow(
                    "after Stage 1 strips the null Predicate scalar, NINA's LoopWhile populates cleanly");
            loopWhile.PredicateExpression.Definition.Should().Be("wait_for_time - now() > 0");
        }

        // ── Variable shape (the WAIT FOR TIME SetVariable nodes) ──

        [Test]
        public void RewriteVariableShape_NewerV3Shape_MapsOriginalDefinition_DropsProxies() {
            // Verbatim SetVariable node from WAIT FOR TIME.template.json.
            var json = new JObject {
                ["$type"]              = "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer",
                ["OriginalDefinition"] = "wait_for_time - now()",
                ["Variable"]           = JValue.CreateNull(),
                ["OValueExpr"]         = JValue.CreateNull(),
                ["Identifier"]         = "wait_delay",
                ["Definition"]         = ""
            };

            SequencerPlusUpgrader.RewriteVariableShape(json);

            json["Identifier"]?.ToString().Should().Be("wait_delay");
            json["OriginalDefinition"]?.ToString().Should().Be("wait_for_time - now()");
            json.ContainsKey("Variable").Should().BeFalse("v3-only proxy must be dropped");
            json.ContainsKey("OValueExpr").Should().BeFalse();
            json.ContainsKey("Definition").Should().BeFalse();
        }

        [Test]
        public void RewriteVariableShape_SetConstantWithValueInDefinition_MapsToOriginalDefinition() {
            var json = new JObject {
                ["$type"]      = "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer",
                ["Identifier"] = "myConst",
                ["Definition"] = "42"
            };

            SequencerPlusUpgrader.RewriteVariableShape(json);

            json["Identifier"]?.ToString().Should().Be("myConst");
            json["OriginalDefinition"]?.ToString().Should().Be("42",
                "SetConstant stored its value in Definition — it must map to OriginalDefinition");
            json.ContainsKey("Definition").Should().BeFalse();
        }

        // ══════════════════════════════════════════════════════════════
        // Strongest test: walk the "Loop While x3" template (three Loop
        // While conditions and three Variables, as v3 wrote them), run
        // Stage 1 on every plugin $type node (recursively, as NINA does),
        // and assert that no redirected node carries a value that would
        // crash NINA's Populate — specifically, no NINA LoopWhile retains
        // a "Predicate" key, and the whole tree stays valid JSON.
        // ══════════════════════════════════════════════════════════════

        private static string LoopWhileTemplateFixture =>
            System.IO.Path.Combine(
                System.AppContext.BaseDirectory,
                "Fixtures", "Conversion", "Templates", "Loop While x3.template.json");

        [Test]
        public void FixtureWalk_LoopWhileTemplate_NoRedirectedNodeKeepsNullScalar() {
            System.IO.File.Exists(LoopWhileTemplateFixture).Should().BeTrue(
                "the Loop While x3 fixture must be copied to the test output");

            JObject root = JObject.Parse(System.IO.File.ReadAllText(LoopWhileTemplateFixture));

            int loopWhileRedirects = 0;
            int variableRedirects  = 0;

            void Walk(JToken token) {
                if (token is JObject obj && obj["$type"] is JValue tv) {
                    string typeStr = tv.ToString();
                    if (typeStr.StartsWith("NINA.Plugin.SequencerPlus.", StringComparison.Ordinal)) {
                        SequencerPlusUpgrader.Stage1TypeRedirect(typeStr, obj);

                        string newType = obj["$type"]?.ToString() ?? "";
                        if (newType == "NINA.Sequencer.Conditions.LoopWhile, NINA.Sequencer") {
                            loopWhileRedirects++;
                            obj.ContainsKey("Predicate").Should().BeFalse(
                                "a redirected LoopWhile must not keep the null Predicate scalar");
                            (obj["PredicateExpression"] as JObject).Should().NotBeNull();
                        }
                        if (newType == "NINA.Sequencer.SequenceItem.Expressions.Variable, NINA.Sequencer") {
                            variableRedirects++;
                            obj.ContainsKey("Variable").Should().BeFalse();
                            obj.ContainsKey("OValueExpr").Should().BeFalse();
                            obj.ContainsKey("Definition").Should().BeFalse();
                        }
                    }
                }
                if (token is JContainer c) {
                    foreach (var child in System.Linq.Enumerable.ToList(c.Children())) Walk(child);
                }
            }

            FluentActions.Invoking(() => Walk(root)).Should().NotThrow();
            loopWhileRedirects.Should().Be(3, "Loop While x3 has 3 LoopWhile conditions");
            variableRedirects.Should().Be(3, "Loop While x3 has 3 SetVariable items");
        }
    }
}
