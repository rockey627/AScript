using System;
using System.Linq.Expressions;
using AScript.Nodes;

namespace AScript.Operators
{
	/// <summary>
	/// ++
	/// </summary>
	public class IncrementAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly IncrementAssignOperator Instance = new IncrementAssignOperator();

		public void Build(FunctionBuildArgs e)
		{
			if (e.Args.Count != 1) return;

			var arg0 = e.Args[0];
			Expression left;
			Type lastType = null;
			if (arg0 is VariableNode leftVar)
			{
				left = leftVar.BuildForAssign(e.BuildContext, e.ScriptContext, e.Options, out _, out lastType);
				if (left == null)
				{
					throw new Exceptions.ScriptAnalyzingException(leftVar.Token, $"invalid expression: {leftVar.Name} is not exists");
				}
			}
			else
			{
				left = arg0.Build(e.BuildContext, e.ScriptContext, e.Options);
			}
			if (e.IsPrefix)
			{
				if (left.Type == typeof(object))
				{
					e.Result = ExpressionUtils.PlusAssign(left, Expression.Constant(1), lastType);
				}
				else
				{
					e.Result = Expression.PreIncrementAssign(left);
				}
			}
			else
			{
				if (left.Type == typeof(object))
				{
					var tmp = Expression.Variable(left.Type);
					var tmpAssign = Expression.Assign(tmp, left);
					var expr = ExpressionUtils.PlusAssign(left, Expression.Constant(1), lastType);
					e.Result = Expression.Block(new[] { tmp }, tmpAssign, expr, tmp);
				}
				else
				{
					e.Result = Expression.PostIncrementAssign(left);
				}
			}
		}

		public void Eval(FunctionEvalArgs e)
		{
			if (e.Args.Count != 1) return;
			var arg0Node = e.Args[0];
			if (arg0Node is VariableNode varNode)
			{
				var v0 = varNode.EvalForAssign(e.Context, e.Options, e.Control);
				v0.ThrowIfReadOnly();
				if (ScriptUtils.IsNumberType(v0.Type))
				{
					//dynamic d = arg0;
					//if (e.IsPrefix)
					//{
					//	e.SetResult(++d);
					//}
					//else
					//{
					//	e.SetResult(d++);
					//}
					//e.Context.SetTempVar(varNode.Name, d, true);
					var arg0 = v0.Get();
					var v = ExpressionUtils.Add(arg0, 1);
					//(ownerContext ?? e.Context).SetTempVar(varNode.Name, v, false);
					v0.Set(v, v0.Type);
					if (e.IsPrefix)
					{
						e.SetResult(v);
					}
					else
					{
						e.SetResult(arg0);
					}
				}
			}
			else if (arg0Node is OperatorNode opNode)
			{
				if (opNode.Name == "." && opNode.Right is VariableNode opRightNode)
				{
					// 属性赋值
					var opLeftValue = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
					var value = ScriptUtils.GetAndSetValue(opLeftValue, opRightNode.Name, out var type0, (m, t, v) =>
					{
						//dynamic d = v;
						//if (e.IsPrefix)
						//{
						//	e.SetResult(++d);
						//}
						//else
						//{
						//	e.SetResult(d++);
						//}
						//return d;
						var newValue = ExpressionUtils.Add(v, 1);
						if (e.IsPrefix)
						{
							e.SetResult(newValue);
						}
						else
						{
							e.SetResult(v);
						}
						return newValue;
					});
					return;
				}

				if (opNode.Name == "[]")
				{
					// 设置索引值
					var obj = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
					var idx = opNode.Right.Eval(e.Context, e.Options, e.Control, out _);

					//// 根据obj类型处理索引器赋值
					object v2 = null;
					var v = ScriptUtils.GetAndSetValue(obj, idx, v1 => { v2 = v1; return ExpressionUtils.Add(v1, 1); });

					e.SetResult(e.IsPrefix ? v : v2);
					return;
				}
			}
		}
	}
}
