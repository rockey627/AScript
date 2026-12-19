using System;
using System.Collections;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using AScript.Nodes;

namespace AScript.Operators
{
	public class PlusAssignOperator : IFunctionEvaluator, IFunctionBuilder
	{
		public static readonly PlusAssignOperator Instance = new PlusAssignOperator();

		private static readonly MethodInfo Method_ScriptContext_SetEvent = typeof(ScriptContext).GetMethod("SetEvent", new[] { typeof(string), typeof(Delegate) });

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
					throw new Exceptions.ScriptAnalyzingException(leftVar.Token, $"invalid expression: {leftVar.Name} is not exists");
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
					var del = e.BuildContext.GetOrCreateEvent(e.ScriptContext, varNode1.Name, left.Type, out bool isLocal);
					if (del != null)
					{
						var memExpr = (MemberExpression)left;
						//var ei = (EventInfo)memExpr.Member;
						var ei = memExpr.Expression.Type.GetEvent(memExpr.Member.Name);
						var add = Expression.Call(memExpr.Expression, ei.AddMethod, del);
						if (isLocal && e.BuildContext.RewriteLocalVariables && (e.Options.RewriteFunctions ?? true))
						{
							var addToScriptContext = Expression.Call(e.BuildContext.GetScriptContextParameter(), Method_ScriptContext_SetEvent, Expression.Constant(varNode1.Name), del);
							e.Result = Expression.Block(add, addToScriptContext);
						}
						else
						{
							e.Result = add;
						}
						return;
					}
				}
				else if (arg1Node is DefineFuncNode funcDefine)
				{
					var ps = left.Type.GetMethod("Invoke").GetParameters();
					for (int i = 0; i < ps.Length; i++)
					{
						funcDefine.Args[i].SystemType = ps[i].ParameterType;
					}
					funcDefine.ReturnSystemType = typeof(void);
					funcDefine.DelegateType = left.Type;
					var del = funcDefine.Build(e.BuildContext, e.ScriptContext, e.Options);
					var memExpr = (MemberExpression)left;
					//var ei = (EventInfo)memExpr.Member;
					var ei = memExpr.Expression.Type.GetEvent(memExpr.Member.Name);
					e.Result = Expression.Call(memExpr.Expression, ei.AddMethod, del);
					//e.Result = Expression.AddAssign(left, del);
					return;
				}
				throw new Exceptions.ScriptAnalyzingException((arg1Node ?? arg0).Token, $"invalid expression near event +=, expect Delegate");
			}
			var right = e.Args[1].Build(e.BuildContext, e.ScriptContext, e.Options);
			e.Result = ExpressionUtils.PlusAssign(left, right, lastType);
			//Expression leftExpr = left;
			//Expression rightExpr = right;
			//if (left.Type == typeof(object)
			//	|| !ExpressionUtils.ConvertMaxType(ref leftExpr, ref rightExpr))
			//{
			//	// dynamic方式作用+=无效
			//	//e.Result = Expression.Dynamic(ExpressionUtils.Binder_AddAssign, typeof(object), left, right);
			//	var addExpr = Expression.Dynamic(ExpressionUtils.Binder_Add, typeof(object), leftExpr, rightExpr);
			//	if (addExpr.Type != left.Type)
			//	{
			//		e.Result = Expression.Assign(left, Expression.Convert(addExpr, left.Type));
			//	}
			//	else
			//	{
			//		e.Result = Expression.Assign(left, addExpr);
			//	}
			//}
			//else if (left.Type == typeof(string))
			//{
			//	// 字符串相加使用string.Concat方法
			//	if (right.Type == typeof(string))
			//	{
			//		e.Result = Expression.Assign(left, Expression.Call(ExpressionUtils.Method_String_Concat2, left, right));
			//	}
			//	else
			//	{
			//		if (right.Type != typeof(object))
			//		{
			//			right = Expression.Convert(right, typeof(object));
			//		}
			//		e.Result = Expression.Assign(left, Expression.Call(ExpressionUtils.Method_String_Concat2_object, left, right));
			//	}
			//}
			//else
			//{
			//	e.Result = Expression.AddAssign(left, right);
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
				var result = ExpressionUtils.Add(v0.Get(), arg1);
				e.SetResult(result, v0.Type);
				//(ownerContext ?? e.Context).SetTempVar(varNode.Name, e.Result, false);
				v0.Set(result, v0.Type);
				return;
			}

			if (arg0Node is OperatorNode opNode)
			{
				if (opNode.Name == "." && opNode.Right is VariableNode opRightNode)
				{
					// 属性赋值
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
								d = e.Context.GetOrCreateEvent(var1.Name, t);
							}
							else
							{
								var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out type1);
								if (arg1 is Delegate arg1Del) d = arg1Del;
								else if (arg1 is CustomFunctionObject customFunctionObject)
								{
									var argTypes = t.GetMethod("Invoke").GetParameters().Select(a => a.ParameterType).ToArray();
									d = customFunctionObject.Compile(t, e.Options, argTypes, typeof(void));
								}
								else throw new Exceptions.ScriptAnalyzingException(e.Args[1].Token, $"invalid expression near {opRightNode.Name}+=, expect Delegate");
							}
							eventInfo.AddEventHandler(opLeftValue is TypeWrapper ? null : opLeftValue, d);
							return d;
						}
						else
						{
							var arg1 = e.Args[1].Eval(e.Context, e.Options, e.Control, out type1);
							return ExpressionUtils.Add(v, arg1);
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
					var v = ScriptUtils.GetAndSetValue(obj, idx, v1 => ExpressionUtils.Add(v1, value));

					e.SetResult(v, type);
					return;
				}
			}
		}
	}
}
