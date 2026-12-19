using AScript.Exceptions;
using System;
using System.Dynamic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AScript.Nodes
{
	/// <summary>
	/// 函数调用节点
	/// </summary>
	public class CallFuncNode : TreeNode
	{
		public string Name { get; set; }
		public object Method { get; set; }
		public object Target { get; set; }
		public ITreeNode[] Args { get; set; }
		public Delegate Delegate { get; set; }

		public override object Eval(ScriptContext context, BuildOptions options, EvalControl control, out Type returnType)
		{
			if (this.Delegate is Action act)
			{
				act();
				returnType = typeof(void);
				return null;
			}
			if (this.Delegate is Func<Task> tf)
			{
				var result = tf();
				returnType = result?.GetType() ?? typeof(object);
				return result;
			}
			if (this.Delegate is Func<object> fun)
			{
				var result = fun();
				returnType = result?.GetType() ?? typeof(object);
				return result;
			}
			if (this.Delegate != null)
			{
				var result = this.Delegate.DynamicInvoke();
				returnType = result?.GetType() ?? typeof(object);
				return result;
			}
			if (string.IsNullOrEmpty(this.Name))
			{
				if (this.Method is MethodInfo methodInfo)
				{
					object[] args = null;
					if (this.Args != null && this.Args.Length > 0)
					{
						args = new object[this.Args.Length];
						for (int i = 0; i < this.Args.Length; i++)
						{
							var arg = this.Args[i];
							if (arg == null)
							{
								args[i] = null;
							}
							else if (arg is ObjectNode objNode)
							{
								args[i] = objNode.Data;
							}
							else
							{
								args[i] = arg.Eval(context, options, control, out _);
							}
						}
					}
					returnType = methodInfo.ReturnType;
					return methodInfo.Invoke(this.Target, args);
				}

				if (this.Method is DefineFuncNode defineFuncNode)
				{
					object[] args = null;
					if (this.Args != null && this.Args.Length > 0)
					{
						args = new object[this.Args.Length];
						for (int i = 0; i < this.Args.Length; i++)
						{
							var arg = this.Args[i];
							if (arg == null)
							{
								args[i] = null;
							}
							else if (arg is ObjectNode objNode)
							{
								args[i] = objNode.Data;
							}
							else
							{
								args[i] = arg.Eval(context, options, control, out _);
							}
						}
					}
					var func = defineFuncNode.Eval(context, options, control, out _);
					var returnValue = ScriptUtils.DynamicInvoke(context, null, func, args);
					returnType = returnValue?.GetType() ?? defineFuncNode.ReturnSystemType ?? typeof(void);
					return returnValue;
				}
			}
			else if (this.Target != null)
			{
				object[] argValues;
				Type[] argTypes;
				if (this.Args == null || this.Args.Length == 0)
				{
					argValues = null;
					argTypes = Type.EmptyTypes;
				}
				else
				{
					argValues = new object[this.Args.Length];
					argTypes = new Type[this.Args.Length];
					for (int i = 0; i < this.Args.Length; i++)
					{
						var arg = this.Args[i];
						if (arg is DefineFuncNode)
						{
							argValues[i] = arg;
							argTypes[i] = typeof(Delegate);
						}
						else
						{
							var argValue = this.Args[i].Eval(context, options, null, out var argType);
							argValues[i] = argValue;
							argTypes[i] = argValue?.GetType() ?? argType ?? typeof(object);
						}
					}
				}
				object v0;
				Type t0;
				if (this.Target is ITreeNode targetNode)
				{
					v0 = targetNode.Eval(context, options, null, out t0);
				}
				else
				{
					v0 = this.Target;
					t0 = v0?.GetType();
				}
				if (v0 != null) t0 = v0.GetType();
				if (t0 == typeof(TypeWrapper))
				{
					var wrapper = (TypeWrapper)v0;
					var type = wrapper.Type;
					if (context.IsObjectMemberEnabled(type) ?? true)
					{
						var methodInfo = type.GetMethod(this.Name, argTypes);
						if (methodInfo != null)
						{
							var parameters = methodInfo.GetParameters();
							var convertedArgs = Syntaxs.DefaultSyntaxAnalyzer.ConvertObjectArguments(argValues, parameters);
							var result = methodInfo.Invoke(null, convertedArgs);
							returnType = methodInfo.ReturnType;
							return result;
						}
					}
					// 静态方法扩展
					return context.EvalFunc($"{wrapper.Name}_{this.Name}", argValues, argTypes, out returnType);
				}

				if (v0 is ExpandoObject expandoObj)
				{
					var value = ScriptUtils.DynamicInvoke(context, expandoObj, this.Name, argValues);
					returnType = value?.GetType() ?? typeof(object);
					return value;
					//var dict = (IDictionary<string, object>)v0;
					//if (!dict.TryGetValue(this.Name, out var func))
					//{
					//	throw new ScriptAnalyzingException($"unknown function: {t0}.{this.Name}");
					//}
					//if (func is CustomFunctionObject cfo)
					//{
					//	var value = cfo.DynamicInvoke(context, argValues);
					//	returnType = value?.GetType() ?? cfo.Function.ReturnType;
					//	return value;
					//}
					//if (func is ScriptFunctionObject sfo)
					//{
					//	var value = sfo.DynamicInvoke(context, argValues);
					//	returnType = value?.GetType() ?? typeof(object);
					//	return value;
					//}
					//if (func is Delegate del)
					//{
					//	var value = del.DynamicInvoke(argValues);
					//	returnType = value?.GetType() ?? del.Method.ReturnType;
					//	return value;
					//}
				}

				//MethodInfo methodInfo = null;
				if (context.IsObjectMemberEnabled(t0) ?? true)
				{
					bool useScriptContext = false, hasClosure = false;
					int paramsIndex = -1;
					var method = t0.GetMethod(this.Name, argTypes);
					if (method == null)
					{
						method = t0.GetMethods(BindingFlags.Instance | BindingFlags.Public)
							.Where(a => a.Name == this.Name && !a.IsGenericMethod)
							.FirstOrDefault(a => ScriptUtils.IsMatchArgTypes(argTypes, a, out useScriptContext, out hasClosure, out paramsIndex));
					}
					if (method != null)
					{
						returnType = method.ReturnType;
						return ScriptUtils.DynamicInvoke(context, options, control, method, v0, argValues, argTypes, useScriptContext, hasClosure, paramsIndex);
					}
				}

				if (v0 is DynamicObject dynamicObject)
				{
					if (ScriptUtils.TryInvokeDynamicObject(dynamicObject, this.Name, argValues, out var result))
					{
						returnType = result?.GetType() ?? typeof(object);
						return result;
					}
				}

				var argValues2 = new object[argValues == null ? 1 : argValues.Length + 1];
				argValues2[0] = v0;
				if (argValues != null && argValues.Length > 0)
				{
					Array.Copy(argValues, 0, argValues2, 1, argValues.Length);
				}
				var argTypes2 = new Type[argTypes == null ? 1 : argTypes.Length + 1];
				argTypes2[0] = t0;
				if (argTypes != null && argTypes.Length > 0)
				{
					Array.Copy(argTypes, 0, argTypes2, 1, argTypes.Length);
				}
				try
				{
					var result2 = context.EvalFunc(options, this.Name, false, argValues2, argTypes2, out var returnType2);
					if (returnType2 != null)
					{
						returnType = returnType2;
						return result2;
					}
				}
				catch (ScriptException ex)
				{
					if (ex.Token.Line > 0) throw;
					throw new ScriptRuntimeException(this.Token, ex.Message, ex);
				}
				catch (Exception ex)
				{
					throw new ScriptRuntimeException(this.Token, ex.Message, ex);
				}

				throw new ScriptAnalyzingException(this.Token, $"unknown function: {t0}.{this.Name}({string.Join(", ", argTypes.Select(t => t?.Name))})");
			}
			else
			{
				ITreeNode[] args = null;
				if (this.Args != null && this.Args.Length > 0)
				{
					args = new ITreeNode[this.Args.Length];
					for (int i = 0; i < this.Args.Length; i++)
					{
						args[i] = this.Args[i];
						//var arg = this.Args[i];
						//if (arg == null || arg is ObjectNode)
						//{
						//	args[i] = arg;
						//}
						//else
						//{
						//	var v = arg.Eval(context, options, control, out var type);
						//	args[i] = PoolManage.CreateObjectNode(v, type);
						//}
					}
				}
				//var tmpContext = ScriptContext.Create(context);
				try
				{
					return context.EvalFunc(options, control, this.Name, args, out returnType);
				}
				catch (ScriptException ex)
				{
					if (ex.Token.Line > 0) throw;
					throw new ScriptRuntimeException(this.Token, ex.Message, ex);
				}
			}
			returnType = null;
			return null;
		}

		public override async Task<EvalResult> EvalAsync(ScriptContext context, BuildOptions options, EvalControl control, CancellationToken cancellationToken = default)
		{
			if (this.Delegate is Action act)
			{
				act();
				return new EvalResult(null, typeof(void));
			}
			if (this.Delegate is Func<Task> tf)
			{
				await tf().ConfigureAwait(false);
				return new EvalResult(null, typeof(void));
			}
			if (this.Delegate is Func<object> fun)
			{
				var result = fun();
				var returnType = result?.GetType() ?? typeof(object);
				return new EvalResult(result, returnType);
			}
			if (this.Delegate != null)
			{
				var result = this.Delegate.DynamicInvoke();
				var returnType = result?.GetType() ?? typeof(object);
				return new EvalResult(result, returnType);
			}
			if (string.IsNullOrEmpty(this.Name))
			{
				if (this.Method is MethodInfo methodInfo)
				{
					object[] args = null;
					if (this.Args != null && this.Args.Length > 0)
					{
						args = new object[this.Args.Length];
						for (int i = 0; i < this.Args.Length; i++)
						{
							var arg = this.Args[i];
							if (arg == null)
							{
								args[i] = null;
							}
							else if (arg is ObjectNode objNode)
							{
								args[i] = objNode.Data;
							}
							else
							{
								args[i] = (await arg.EvalAsync(context, options, control, cancellationToken).ConfigureAwait(false)).Value;
							}
						}
					}
					var returnType = methodInfo.ReturnType;
					var result = methodInfo.Invoke(this.Target, args);
					return new EvalResult(result, returnType);
				}

				if (this.Method is DefineFuncNode defineFuncNode)
				{
					object[] args = null;
					if (this.Args != null && this.Args.Length > 0)
					{
						args = new object[this.Args.Length];
						for (int i = 0; i < this.Args.Length; i++)
						{
							var arg = this.Args[i];
							if (arg == null)
							{
								args[i] = null;
							}
							else if (arg is ObjectNode objNode)
							{
								args[i] = objNode.Data;
							}
							else
							{
								args[i] = (await arg.EvalAsync(context, options, control, cancellationToken).ConfigureAwait(false)).Value;
							}
						}
					}
					var func = defineFuncNode.Eval(context, options, control, out _);
					var result = ScriptUtils.DynamicInvoke(context, null, func, args);
					var returnType = result?.GetType() ?? defineFuncNode.ReturnSystemType ?? typeof(void);
					return new EvalResult(result, returnType);
				}
			}
			else if (this.Target != null)
			{
				object[] argValues;
				Type[] argTypes;
				if (this.Args == null || this.Args.Length == 0)
				{
					argValues = null;
					argTypes = Type.EmptyTypes;
				}
				else
				{
					argValues = new object[this.Args.Length];
					argTypes = new Type[this.Args.Length];
					for (int i = 0; i < this.Args.Length; i++)
					{
						var arg = this.Args[i];
						if (arg is DefineFuncNode)
						{
							argValues[i] = arg;
							argTypes[i] = typeof(Delegate);
						}
						else
						{
							var argResult = await this.Args[i].EvalAsync(context, options, null, cancellationToken).ConfigureAwait(false);
							argValues[i] = argResult.Value;
							argTypes[i] = argResult.Type;
						}
					}
				}
				var targetResult = await ((ITreeNode)this.Target).EvalAsync(context, options, null, cancellationToken).ConfigureAwait(false);
				var v0 = targetResult.Value;
				var t0 = targetResult.Type;
				if (t0 == typeof(TypeWrapper))
				{
					var wrapper = (TypeWrapper)v0;
					var type = wrapper.Type;
					if (context.IsObjectMemberEnabled(type) ?? true)
					{
						var methodInfo = type.GetMethod(this.Name, argTypes);
						if (methodInfo != null)
						{
							var parameters = methodInfo.GetParameters();
							var convertedArgs = Syntaxs.DefaultSyntaxAnalyzer.ConvertObjectArguments(argValues, parameters);
							var result = methodInfo.Invoke(null, convertedArgs);
							return new EvalResult(result, methodInfo.ReturnType);
						}
					}
					// 静态方法扩展
					return await context.EvalFuncAsync($"{wrapper.Name}_{this.Name}", argValues, argTypes).ConfigureAwait(false);
				}

				if (v0 is ExpandoObject expandoObj)
				{
					var value = ScriptUtils.DynamicInvoke(context, expandoObj, this.Name, argValues);
					var returnType = value?.GetType() ?? typeof(object);
					return new EvalResult(value, returnType);
					//var dict = (IDictionary<string, object>)v0;
					//if (!dict.TryGetValue(this.Name, out var func))
					//{
					//	throw new ScriptAnalyzingException($"unknown function: {t0}.{this.Name}");
					//}
					//if (func is CustomFunctionObject cfo)
					//{
					//	var value = cfo.DynamicInvoke(context, argValues);
					//	var returnType = value?.GetType() ?? cfo.Function.ReturnType;
					//	return new EvalResult(value, returnType);
					//}
					//if (func is ScriptFunctionObject sfo)
					//{
					//	var value = sfo.DynamicInvoke(context, argValues);
					//	var returnType = value?.GetType() ?? typeof(object);
					//	return new EvalResult(value, returnType);
					//}
					//if (func is Delegate del)
					//{
					//	var value = del.DynamicInvoke(argValues);
					//	var returnType = value?.GetType() ?? del.Method.ReturnType;
					//	return new EvalResult(value, returnType);
					//}
				}

				if (context.IsObjectMemberEnabled(t0) ?? true)
				{
					bool useScriptContext = false, hasClosure = false;
					int paramsIndex = 0;
					var method = t0.GetMethods(BindingFlags.Instance | BindingFlags.Public)
						.Where(a => a.Name == this.Name && !a.IsGenericMethod)
						.FirstOrDefault(a => ScriptUtils.IsMatchArgTypes(argTypes, a, out useScriptContext, out hasClosure, out paramsIndex));
					if (method != null)
					{
						var result = ScriptUtils.DynamicInvoke(context, options, control, method, v0, argValues, argTypes, useScriptContext, hasClosure, paramsIndex);
						return new EvalResult(result, method.ReturnType);
					}
				}

				if (v0 is DynamicObject dynamicObject)
				{
					if (ScriptUtils.TryInvokeDynamicObject(dynamicObject, this.Name, argValues, out var result))
					{
						var returnType = result?.GetType() ?? typeof(object);
						return new EvalResult(result, returnType);
					}
				}

				var argValues2 = new object[argValues == null ? 1 : argValues.Length + 1];
				argValues2[0] = v0;
				if (argValues != null && argValues.Length > 0)
				{
					Array.Copy(argValues, 0, argValues2, 1, argValues.Length);
				}
				var argTypes2 = new Type[argTypes == null ? 1 : argTypes.Length + 1];
				argTypes2[0] = t0;
				if (argTypes != null && argTypes.Length > 0)
				{
					Array.Copy(argTypes, 0, argTypes2, 1, argTypes.Length);
				}
				try
				{
					var result2 = context.EvalFunc(options, this.Name, false, argValues2, argTypes2, out var returnType2);
					if (returnType2 != null)
					{
						return new EvalResult(result2, returnType2);
					}
				}
				catch (ScriptException ex)
				{
					throw;
				}
				catch (Exception ex)
				{
					throw new ScriptRuntimeException(this.Token, ex.Message, ex);
				}

				throw new ScriptAnalyzingException(this.Token, $"unknown function: {t0}.{this.Name}({string.Join(", ", argTypes.Select(t => t?.Name))})");
			}
			else
			{
				ITreeNode[] args = null;
				if (this.Args != null && this.Args.Length > 0)
				{
					args = new ITreeNode[this.Args.Length];
					for (int i = 0; i < this.Args.Length; i++)
					{
						args[i] = this.Args[i];
					}
				}
				//var tmpContext = ScriptContext.Create(context);
				return await context.EvalFuncAsync(options, control, this.Name, args, cancellationToken).ConfigureAwait(false);
			}
			return default;
		}

		public override Expression Build(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options)
		{
			if (string.IsNullOrEmpty(this.Name))
			{
				if (this.Method is MethodInfo methodInfo)
				{
					Expression[] argExprs = null;
					if (this.Args != null && this.Args.Length > 0)
					{
						argExprs = new Expression[this.Args.Length];
						for (int i = 0; i < this.Args.Length; i++)
						{
							var arg = this.Args[i];
							if (arg == null)
							{
								argExprs[i] = ScriptUtils.Constant_null;
							}
							else if (arg is ExpressionNode exprNode)
							{
								argExprs[i] = exprNode.Expr;
							}
							else
							{
								argExprs[i] = arg.Build(buildContext, scriptContext, options);
							}
						}
					}
					var target = this.Target;
					if (target is ITreeNode targetNode)
					{
						target = targetNode.Build(buildContext, scriptContext, options);
					}
					return target == null ?
						Expression.Call(methodInfo, argExprs) :
						Expression.Call(target is Expression targetExpr ? targetExpr : Expression.Constant(target), methodInfo, argExprs);
				}

				if (this.Method is DefineFuncNode defineFuncNode)
				{
					Expression[] argExprs = null;
					if (this.Args != null && this.Args.Length > 0)
					{
						argExprs = new Expression[this.Args.Length];
						for (int i = 0; i < this.Args.Length; i++)
						{
							var arg = this.Args[i];
							if (arg == null)
							{
								argExprs[i] = ScriptUtils.Constant_null;
							}
							else if (arg is ExpressionNode exprNode)
							{
								argExprs[i] = exprNode.Expr;
							}
							else
							{
								argExprs[i] = arg.Build(buildContext, scriptContext, options);
							}
						}
					}
					var lambda = defineFuncNode.Build(buildContext, scriptContext, options);
					return Expression.Invoke(lambda, argExprs);
				}
			}
			else if (this.Target != null)
			{
				Expression[] argExprs;
				Type[] argTypes;
				if (this.Args == null)
				{
					argExprs = null;
#if NET45
					argTypes = new Type[0];
#else
					argTypes = Array.Empty<Type>();
#endif
				}
				else
				{
					argExprs = new Expression[this.Args.Length];
					argTypes = new Type[this.Args.Length];
					for (int i = 0; i < this.Args.Length; i++)
					{
						var arg = this.Args[i];
						if (arg is DefineFuncNode)
						{
							argTypes[i] = typeof(Delegate);
						}
						else
						{
							var argExpression = this.Args[i].Build(buildContext, scriptContext, options);
							argExprs[i] = argExpression;
							argTypes[i] = argExpression.Type;
						}
					}
				}
				var v0 = ((ITreeNode)this.Target).Build(buildContext, scriptContext, options);
				if (v0.Type == typeof(TypeWrapper))
				{
					var wrapper = (TypeWrapper)((ConstantExpression)v0).Value;
					var type = wrapper.Type;
					if (scriptContext.IsObjectMemberEnabled(type) ?? true)
					{
						var methodInfo = type.GetMethod(this.Name, argTypes);
						if (methodInfo != null)
						{
							var parameters = methodInfo.GetParameters();
							var convertedArgs = Syntaxs.DefaultSyntaxAnalyzer.ConvertArguments(argExprs, parameters);
							return Expression.Call(null, methodInfo, convertedArgs);
						}
					}
					var result = scriptContext.BuildFunc(buildContext, options, null, $"{wrapper.Name}_{this.Name}", false, null, argExprs, false);
					if (result != null) return result;
					if (argTypes == null || argTypes.Length == 0)
					{
						throw new ScriptAnalyzingException(this.Token, $"unknown function: {wrapper.Name}.{this.Name}({string.Join(", ", argTypes.Select(t => t?.Name))})");
					}
					throw new ScriptAnalyzingException(this.Token, $"unknown function: {wrapper.Name}.{this.Name}()");
				}

				if (typeof(ExpandoObject).IsAssignableFrom(v0.Type))
				{
					if (argExprs != null && argExprs.Length > 0)
					{
						for (int i = 0; i < argExprs.Length; i++)
						{
							var arg = argExprs[i];
							if (arg.Type.IsValueType)
							{
								argExprs[i] = Expression.Convert(arg, typeof(object));
							}
						}
					}
					return Expression.Call(ScriptUtils.Method_ScriptUtils_DynamicInvoke_ExpandoObject,
						buildContext.GetScriptContextParameter(),
						v0,
						Expression.Constant(this.Name),
						Expression.NewArrayInit(typeof(object), argExprs)
						);
				}

				if (scriptContext.IsObjectMemberEnabled(v0.Type) ?? true)
				{
					bool useScriptContext = false, hasClosure = false;
					int paramsIndex = -1;
					var method = v0.Type.GetMethod(this.Name, argTypes);
					if (method == null)
					{
						method = v0.Type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
							.Where(a => a.Name == this.Name && !a.IsGenericMethod)
							.FirstOrDefault(a => ScriptUtils.IsMatchArgTypes(argTypes, a, out useScriptContext, out hasClosure, out paramsIndex));
					}
					if (method != null)
					{
						return ScriptUtils.BuildInvoke(buildContext, scriptContext, options, method, v0, this.Args, argExprs, useScriptContext, hasClosure, paramsIndex);
					}
				}

				if (typeof(DynamicObject).IsAssignableFrom(v0.Type))
				{
					// 动态调用 DynamicObject 的方法
					return ScriptUtils.BuildDynamicObject(buildContext, scriptContext, v0, this.Name, argExprs);
				}

				try
				{
					int argsLength = this.Args == null ? 0 : this.Args.Length;
					ITreeNode[] args = new ITreeNode[argsLength + 1];
					args[0] = PoolManage.CreateExpressionNode(v0);
					if (argsLength > 0)
					{
						//Array.Copy(this.Args, 0, args, 1, this.Args.Length);
						for (int i = 0; i < argExprs.Length; i++)
						{
							var expr = argExprs[i];
							if (expr == null)
							{
								args[i + 1] = this.Args[i];
							}
							else
							{
								args[i + 1] = PoolManage.CreateExpressionNode(expr);
							}
						}
					}
					//var expr2 = scriptContext.BuildFunc(buildContext, options, null, this.Name, false, args, argValues2, buildEvalEnabled: true);
					var expr2 = scriptContext.BuildFunc(buildContext, options, null, this.Name, false, args);
					if (expr2 != null)
					{
						return expr2;
					}
				}
				catch (ScriptException ex)
				{
					throw;
				}
				catch (Exception ex)
				{
				}

				throw new ScriptAnalyzingException(this.Token, $"unknown function: {v0.Type}.{this.Name}({string.Join(", ", argTypes.Select(t => t?.Name))})");
				//var parameters = methodInfo.GetParameters();
				//var convertedArgs = Syntaxs.DefaultSyntaxAnalyzer.ConvertArguments(argExprs, parameters, expressionStartIndex: methodInfo.IsStatic ? 1 : 0);
				//if (methodInfo.IsStatic) convertedArgs[0] = v0;
				//return Expression.Call(methodInfo.IsStatic ? null : v0, methodInfo, convertedArgs);
			}
			else
			{
				ITreeNode[] args = null;
				if (this.Args != null && this.Args.Length > 0)
				{
					args = new ITreeNode[this.Args.Length];
					for (int i = 0; i < this.Args.Length; i++)
					{
						args[i] = this.Args[i];
						//var arg = this.Args[i];
						//if (arg == null || arg is ExpressionNode)
						//{
						//	args[i] = arg;
						//}
						//else
						//{
						//	var v = arg.Build(buildContext, scriptContext, options);
						//	args[i] = PoolManage.CreateExpressionNode(v);
						//}
					}
				}
				return scriptContext.BuildFunc(buildContext, options, null, this.Name, false, args);
				//return ExpressionUtils.BuildCall(buildContext, scriptContext, options, this.Name, this.Args);
			}
			return null;
		}

		public override void Clear()
		{
			base.Clear();

			PoolManage.Return(this.Args);

			this.Name = null;
			this.Method = null;
			this.Target = null;
			this.Args = null;
			this.Delegate = null;
		}
	}
}
