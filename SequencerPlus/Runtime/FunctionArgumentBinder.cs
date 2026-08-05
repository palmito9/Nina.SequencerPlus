using NINA.Sequencer.Container;
using NINA.Core.Model;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CoreVariable = NINA.Sequencer.SequenceItem.Expressions.Variable;

namespace NINA.Plugin.SequencerPlus.Runtime {
    public sealed class FunctionArgumentBinder {
        public IReadOnlyList<CoreVariable> BindAll(IEnumerable<Expression> arguments, ISequenceContainer scope) {
            ArgumentNullException.ThrowIfNull(arguments);
            ArgumentNullException.ThrowIfNull(scope);

            var result = new List<CoreVariable>();
            var index = 1;
            foreach (var expression in arguments.Take(6)) {
                if (!string.IsNullOrWhiteSpace(expression?.Definition)) {
                    result.Add(Bind(expression, "Arg" + index, scope));
                }
                index++;
            }
            return result;
        }

        public CoreVariable Bind(Expression expression, string argumentName, ISequenceContainer scope) {
            ArgumentNullException.ThrowIfNull(expression);
            ArgumentNullException.ThrowIfNull(scope);
            if (!UserSymbol.ValidSymbolRegex.IsMatch(argumentName ?? string.Empty)) {
                throw new SequenceEntityFailedException("Invalid function argument name: " + argumentName);
            }

            Remove(argumentName, scope);
            expression.Refresh();
            if (expression.Definition.StartsWith("_", StringComparison.Ordinal)) {
                var targetName = expression.Definition.Substring(1);
                UserSymbol target = UserSymbol.FindSymbol(targetName, scope);
                if (target is not CoreVariable targetVariable || !targetVariable.Executed) {
                    throw new SequenceEntityFailedException("Call by reference variable not found or not executed: " + targetName);
                }
                var alias = Create(argumentName, targetVariable.Expr.Definition, scope);
                alias.Expr = targetVariable.Expr;
                return alias;
            }

            if (expression.Error != null && !Expression.JustWarnings(expression.Error)) {
                throw new SequenceEntityFailedException("Invalid function argument expression: " + expression.Definition);
            }
            if (!expression.HasEvaluatedResult) {
                throw new SequenceEntityFailedException("Function argument did not produce a value: " + expression.Definition);
            }

            string definition = expression.StringValue != null
                ? ExpressionLiteral.Quote(expression.StringValue)
                : expression.Value.ToString(CultureInfo.InvariantCulture);
            return Create(argumentName, definition, scope);
        }

        public void AssignResult(string variableName, Expression result, ISequenceContainer scope) {
            ArgumentNullException.ThrowIfNull(result);
            result.Evaluate();
            UserSymbol symbol = UserSymbol.FindSymbol(variableName, scope);
            if (symbol is not CoreVariable variable || !variable.Executed) {
                throw new SequenceEntityFailedException("Result Variable is not defined or has not executed: " + variableName);
            }
            if (result.Error != null && !Expression.JustWarnings(result.Error)) {
                throw new SequenceEntityFailedException("Invalid return expression: " + result.Definition);
            }

            variable.Expr.Definition = result.StringValue != null
                ? ExpressionLiteral.Quote(result.StringValue)
                : result.Value.ToString(CultureInfo.InvariantCulture);
            variable.Expr.Evaluate();
            UserSymbol.SymbolDirty(variable);
        }

        public void Remove(string argumentName, ISequenceContainer scope) {
            if (scope != null && UserSymbol.SymbolCache.TryGetValue(scope, out var symbols)) {
                symbols.TryRemove(argumentName, out _);
            }
        }

        private static CoreVariable Create(string identifier, string definition, ISequenceContainer scope) {
            var variable = new CoreVariable();
            variable.AttachNewParent(scope);
            variable.Identifier = identifier;
            variable.OriginalExpr.Definition = definition;
            variable.Expr.Definition = definition;
            variable.Expr.Evaluate();
            variable.Executed = true;
            return variable;
        }

    }
}