using AScript.Nodes;
using System;
using System.Linq.Expressions;

namespace AScript.Operators
{
	/// <summary>
	/// 幂运算：a**=3
	/// </summary>
	public class PowerAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly PowerAssignOperator Instance = new PowerAssignOperator();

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
			var right = e.Args[1].Build(e.BuildContext, e.ScriptContext, e.Options);
			var v1 = Expression.Convert(left, typeof(double));
			var v2 = Expression.Convert(right, typeof(double));
			var v = Expression.Call(ScriptUtils.Method_Math_Power, v1, v2);
			e.Result = Expression.Assign(left, Expression.Convert(v, left.Type));
		}

		public void Eval(FunctionEvalArgs e)
		{
			if (e.Args.Count != 2) return;
			var arg0Node = e.Args[0];
			if (arg0Node is VariableNode varNode)
			{
				var v0 = varNode.EvalForAssign(e.Context, e.Options, e.Control);
				v0.ThrowIfReadOnly();
				var v2 = e.Args[1].Eval(e.Context, e.Options, e.Control, out _);
				var r = Math.Pow(Convert.ToDouble(v0.Get()), Convert.ToDouble(v2));
				e.SetResult(ScriptUtils.Convert(r, v0.Type));
				//(ownerContext ?? e.Context).SetTempVar(varNode.Name, e.Result, false);
				v0.Set(e.Result, v0.Type);
			}
			else if (arg0Node is OperatorNode opNode)
			{
				if (opNode.Name == "." && opNode.Right is VariableNode opRightNode)
				{
					// 属性赋值
					var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out var type1);
					var opLeftValue = opNode.Left.Eval(e.Context, e.Options, e.Control, out _);
					var value = ScriptUtils.GetAndSetValue(opLeftValue, opRightNode.Name, out var type0, (m, t, v) => Math.Pow(Convert.ToDouble(v), Convert.ToDouble(arg1)));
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
					var v = ScriptUtils.GetAndSetValue(obj, idx, v1 => Math.Pow(Convert.ToDouble(v1), Convert.ToDouble(value)));

					e.SetResult(v);
					return;
				}
			}
		}
	}
}
