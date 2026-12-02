using System;
using System.Linq.Expressions;
using System.Reflection;
using AScript.Nodes;

namespace AScript.Operators
{
	public class SubtractAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly SubtractAssignOperator Instance = new SubtractAssignOperator();

		public void Build(FunctionBuildArgs e)
		{
			if (e.Args.Count != 2) return;
			var arg0 = e.Args[0];
			Expression left;
			Type lastType = null;
			if (arg0 is VariableNode leftVar)
			{
				left = leftVar.BuildForAssign(e.BuildContext, e.ScriptContext, e.Options, out _, out lastType);
				if (left == null)
				{
					throw new Exceptions.ScriptRuntimeException($"invalid expression: {leftVar.Name} is not exists");
				}
			}
			else
			{
				left = arg0.Build(e.BuildContext, e.ScriptContext, e.Options);
			}
			if (typeof(Delegate).IsAssignableFrom(left.Type))
			{
				// 事件
				var arg1Node = e.Args[1];
				if (arg1Node is VariableNode varNode1)
				{
					var del = e.BuildContext.GetEvent(e.ScriptContext, varNode1.Name, left.Type);
					if (del != null)
					{
						var memExpr = (MemberExpression)left;
						var ei = memExpr.Expression.Type.GetEvent(memExpr.Member.Name);
						e.Result = Expression.Call(memExpr.Expression, ei.RemoveMethod, del);
					}
					return;
				}
				throw new Exceptions.ScriptRuntimeException($"invalid expression near event -=, expect Delegate");
			}
			var right = e.Args[1].Build(e.BuildContext, e.ScriptContext, e.Options);
			e.Result = ExpressionUtils.SubtractAssign(left, right, lastType);
			//if (left.Type == typeof(object) || right.Type == typeof(object))
			//{
			//	// dynamic方式作用-=无效
			//	//e.Result = Expression.Dynamic(ExpressionUtils.Binder_SubtractAssign, typeof(object), left, right);
			//	var expr = Expression.Dynamic(ExpressionUtils.Binder_Subtract, typeof(object), left, right);
			//	//e.Result = Expression.Assign(left, expr);
			//	if (expr.Type != left.Type)
			//	{
			//		e.Result = Expression.Assign(left, Expression.Convert(expr, left.Type));
			//	}
			//	else
			//	{
			//		e.Result = Expression.Assign(left, expr);
			//	}
			//}
			//else
			//{
			//	e.Result = Expression.SubtractAssign(left, right);
			//}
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
				var result = ExpressionUtils.Subtract(v0.Get(), arg1);
				e.SetResult(result, v0.Type);
				//(ownerContext ?? e.Context).SetTempVar(varNode.Name, e.Result, false);
				v0.Set(result, v0.Type);
				return;
			}

			if (arg0Node is OperatorNode opNode)
			{
				if (opNode.Name == "." && opNode.Right is VariableNode opRightNode)
				{
					Type type1 = null;
					var opLeftValue = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
					var value = ScriptUtils.GetAndSetValue(opLeftValue, opRightNode.Name, out var type0, (m, t, v) =>
					{
						if (m is EventInfo eventInfo)
						{
							// 事件
							var arg1Node = e.Args[1];
							Delegate d;
							if (arg1Node is VariableNode var1)
							{
								d = e.Context.GetEvent(var1.Name, t);
								if (d != null)
								{
									eventInfo.RemoveEventHandler(opLeftValue is TypeWrapper ? null : opLeftValue, d);
								}
								return d;
							}
							throw new Exceptions.ScriptRuntimeException("invalid expression near -= event");
						}
						else
						{
							// 属性赋值
							var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out type1);
							return ExpressionUtils.Subtract(v, arg1);
						}
					});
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
					var v = ScriptUtils.GetAndSetValue(obj, idx, v1 => ExpressionUtils.Subtract(v1, value));

					e.SetResult(v, type);
					return;
				}
			}
		}
	}
}
