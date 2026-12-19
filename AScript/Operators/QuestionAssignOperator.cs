using System;
using System.Linq.Expressions;
using AScript.Nodes;

namespace AScript.Operators
{
	public class QuestionAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly QuestionAssignOperator Instance = new QuestionAssignOperator();

		public void Build(FunctionBuildArgs e)
		{
			if (e.Args.Count != 2) return;

			var arg0 = e.Args[0];
			Expression left;
			if (arg0 is VariableNode leftVar)
			{
				left = leftVar.BuildForAssign(e.BuildContext, e.ScriptContext, e.Options, out _, out var lastType);
				if (left == null)
				{
					throw new Exceptions.ScriptAnalyzingException(leftVar.Token, $"invalid expression: {leftVar.Name} is not exists");
				}
			}
			else
			{
				left = arg0.Build(e.BuildContext, e.ScriptContext, e.Options);
			}
			var condition = Expression.Equal(left, Expression.Constant(null, left.Type));
			var ifTrue = e.Args[1].Build(e.BuildContext, e.ScriptContext, e.Options);
			e.Result = Expression.Assign(left, Expression.Condition(condition, ifTrue, left));
		}

		public void Eval(FunctionEvalArgs e)
		{
			if (e.Args.Count != 2) return;
			var arg0Node = e.Args[0];
			if (arg0Node is VariableNode varNode)
			{
				var v0 = varNode.EvalForAssign(e.Context, e.Options, e.Control);
				v0.ThrowIfReadOnly();
				e.SetResult(v0.Get() ?? e.Args[1].Eval(e.Context, e.Options, e.Control, out _), v0.Type);
				//(ownerContext ?? e.Context).SetTempVar(varNode.Name, e.Result, false);
				v0.Set(e.Result, e.ResultType);
			}
			else if (arg0Node is OperatorNode opNode && opNode.Name == "." && opNode.Right is VariableNode opRightNode)
			{
				// 属性赋值
				//var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out var type1);
				Type type1 = null;
				var opLeftValue = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
				var value = ScriptUtils.GetAndSetValue(opLeftValue, opRightNode.Name, out var type0, (m, t, v) => v ?? e.Args[1].Eval(e.Context, e.Options, e.Control, out type1));
				e.SetResult(value, type0 == typeof(object) ? type1 : type0);
			}
		}
	}
}
