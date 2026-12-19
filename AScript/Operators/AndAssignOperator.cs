using System;
using System.Linq.Expressions;
using AScript.Exceptions;
using AScript.Nodes;

namespace AScript.Operators
{
	public class AndAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly AndAssignOperator Instance = new AndAssignOperator();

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
					throw new ScriptAnalyzingException(leftVar.Token, $"invalid expression: {leftVar.Name} is not exists");
				}
			}
			else
			{
				left = arg0.Build(e.BuildContext, e.ScriptContext, e.Options);
			}

			var right = e.Args[1].Build(e.BuildContext, e.ScriptContext, e.Options);
			if (left.Type == typeof(object) || right.Type == typeof(object))
			{
				// dynamic方式作用+=无效
				//e.Result = Expression.Dynamic(ExpressionUtils.Binder_AndAssign, typeof(object), left, right);
				//var expr = Expression.Dynamic(ExpressionUtils.Binder_And, typeof(object), left, right);
				//var expr = ExpressionUtils.And(left, right);
				var leftExpr = left;
				if (leftExpr.Type.IsValueType) leftExpr = Expression.Convert(leftExpr, typeof(object));
				if (right.Type.IsValueType) right = Expression.Convert(right, typeof(object));
				var expr = Expression.Call(ExpressionUtils.Method_And, leftExpr, right);
				if (expr.Type != left.Type)
				{
					e.Result = Expression.Assign(left, Expression.Convert(expr, left.Type));
				}
				else
				{
					e.Result = Expression.Assign(left, expr);
				}
			}
			else
			{
				e.Result = Expression.AndAssign(left, right);
			}
		}

		public void Eval(FunctionEvalArgs e)
		{
			if (e.Args.Count != 2) return;
			var arg0Node = e.Args[0];
			if (arg0Node is VariableNode varNode)
			{
				var v0 = varNode.EvalForAssign(e.Context, e.Options, e.Control);
				v0.ThrowIfReadOnly();
				var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out _);
				var result = ExpressionUtils.And(v0.Get(), arg1);
				e.SetResult(result, v0.Type);
				//(ownerContext ?? e.Context).SetTempVar(varNode.Name, e.Result, false);
				v0.Set(e.Result, null);
				return;
			}
			if (arg0Node is OperatorNode opNode)
			{
				if (opNode.Name == "." && opNode.Right is VariableNode opRightNode)
				{
					// 属性赋值
					var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out var type1);
					var opLeftValue = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
					var value = ScriptUtils.GetAndSetValue(opLeftValue, opRightNode.Name, out var type0, (m, t, v) => ExpressionUtils.And(v, arg1));
					e.SetResult(value, type0 == typeof(object) ? type1 : type0);
					return;
				}

				if (opNode.Name == "[]")
				{
					// 设置索引值
					var obj = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
					var idx = opNode.Right.Eval(e.Context, e.Options, e.Control, out _);
					var value = e.Args[1].Eval(e.Context, e.Options, e.Control, out var type);

					//// 根据obj类型处理索引器赋值
					var v = ScriptUtils.GetAndSetValue(obj, idx, v1 => ExpressionUtils.And(v1, value));

					e.SetResult(v, type);
					return;
				}
			}
		}
	}
}
