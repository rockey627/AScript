using AScript.Nodes;
using System;
using System.Linq.Expressions;

namespace AScript.Lang.Python3.Operators
{
	public class Python3DivideAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly Python3DivideAssignOperator Instance = new Python3DivideAssignOperator();

		public void Build(FunctionBuildArgs e)
		{
			if (e.Args[0] is VariableNode leftVar)
			{
				var left = leftVar.BuildForAssign(e.BuildContext, e.ScriptContext, e.Options, out _, out var lastType);
				if (left == null)
				{
					throw new Exceptions.ScriptRuntimeException($"invalid expression: {leftVar.Name} is not exists");
				}
				var right = e.Args[1].Build(e.BuildContext, e.ScriptContext, e.Options);
				var leftType = lastType ?? left.Type;

				Expression leftExpr, rightExpr;
				// 
				if (leftType == typeof(object)) leftExpr = Expression.Call(ScriptUtils.Method_ScriptUtils_Convert, left, ScriptUtils.Constant_typeof_double);
				else if (left.Type == typeof(double)) leftExpr = left;
				else if (lastType == null || left.Type == lastType) leftExpr = Expression.Convert(left, typeof(double));
				else leftExpr = Expression.Convert(Expression.Convert(left, lastType), typeof(double));
				// 
				if (right.Type == typeof(object)) rightExpr = Expression.Call(ScriptUtils.Method_ScriptUtils_Convert, right, ScriptUtils.Constant_typeof_double);
				else if (right.Type == typeof(double)) rightExpr = right;
				else rightExpr = Expression.Convert(right, typeof(double));
				// 
				var r = Expression.Divide(leftExpr, rightExpr);
				e.Result = Expression.Assign(left, Expression.Convert(r, left.Type));
			}
		}

		public void Eval(FunctionEvalArgs e)
		{
			if (e.Args.Count == 2 && e.Args[0] is VariableNode varNode)
			{
				var v0 = varNode.EvalForAssign(e.Context, e.Options, e.Control);
				v0.ThrowIfReadOnly();
				double arg1 = Convert.ToDouble(e.Args[1].Eval(e.Context, e.Options, e.Control, out _));
				double result = Convert.ToDouble(v0.Get()) / arg1;
				e.SetResult(result);
				//(ownerContext ?? e.Context).SetTempVar(varNode.Name, e.Result, false);
				v0.Set(result);

			}
		}
	}
}
