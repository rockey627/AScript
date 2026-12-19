using AScript.Exceptions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace AScript.Nodes
{
	public class ForIntNode : TreeNode
	{
		public VariableNode Var { get; set; }
		public int Start { get; set; }
		public int End { get; set; }
		public Variable EndVar { get; set; }
		public int Step { get; set; }
		public ITreeNode Body { get; set; }

		public bool IncludeEnd { get; set; }

		public override Expression Build(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options)
		{
			if (this.Body == null) return Expression.Empty();
			if (this.Var == null)
			{
				throw new ScriptAnalyzingException(this.Token, "require variable in for statement");
			}
			var tempBuildContext = new BuildContext(buildContext);
			var breakLabel = Expression.Label();
			var continueLabel = Expression.Label();
			// 循环变量
			ParameterExpression loopVar;
			if (this.Var is DefineVarNode defineVarNode)
			{
				// 循环变量在循环内定义，循环结束后不可见
				defineVarNode.SystemType = typeof(int);
				loopVar = (ParameterExpression)defineVarNode.Build(tempBuildContext, scriptContext, options);
			}
			else
			{
				loopVar = this.Var.BuildForAssign(tempBuildContext, scriptContext, options, out var ownerBuildContext, out _);
				if (loopVar == null)
				{
					loopVar = Expression.Variable(typeof(int), this.Var.Name);
					tempBuildContext.Variables[this.Var.Name] = loopVar;
					tempBuildContext.LocalVariables.Add(this.Var.Name);
				}
			}
			// 循环条件
			Expression conditionExpression;
			if (this.Step > 0)
			{
				conditionExpression = this.IncludeEnd ?
					Expression.LessThanOrEqual(loopVar, Expression.Constant(this.End)) :
					Expression.LessThan(loopVar, Expression.Constant(this.End));
			}
			else
			{
				conditionExpression = this.IncludeEnd ?
					Expression.GreaterThanOrEqual(loopVar, Expression.Constant(this.End)) :
					Expression.GreaterThan(loopVar, Expression.Constant(this.End));
			}
			// 循环体
			var bodyBuildContext = new BuildContext(tempBuildContext)
			{
				ContinueLabel = continueLabel,
				BreakLabel = breakLabel
			};
			var bodyExpression = this.Body.Build(bodyBuildContext, scriptContext, options);
			if (bodyExpression == null) bodyExpression = Expression.Empty();
			bodyExpression = bodyBuildContext.BuildBlock(scriptContext, options, bodyExpression);
			// 循环体块
			var loopBodyExpressions = new List<Expression>
			{
				bodyExpression,
				Expression.Label(continueLabel),
				Expression.AddAssign(loopVar, Expression.Constant(this.Step))
			};
			var loopBodyExpression = Expression.Block(loopBodyExpressions);
			// 循环
			var loopExpression = Expression.Loop(
				Expression.IfThenElse(conditionExpression, loopBodyExpression, Expression.Break(breakLabel)),
				breakLabel);
			// 初始化
			var initExpression = Expression.Assign(loopVar, Expression.Constant(this.Start));
			return tempBuildContext.BuildBlock(scriptContext, options, initExpression, loopExpression);
		}

		public override object Eval(ScriptContext context, BuildOptions options, EvalControl control, out Type returnType)
		{
			returnType = typeof(void);
			if (this.Body == null) return null;
			if (this.Var == null)
			{
				throw new ScriptAnalyzingException(this.Token, "require variable in for statement");
			}

			var mode = options.CompileMode;
			if (mode.HasValue && ((mode.Value & ECompileMode.Loop) == ECompileMode.Loop))
			{
				// 编译循环
				return ScriptUtils.EvalWithCompile(context, options, control, this, out returnType);
			}

			Variable v;
			object bodyResult = null;
			ScriptContext bodyContext = null;
			ScriptContext forContext = new ScriptContext(context);
			EvalControl forControl = new EvalControl(control, true);

			if (this.Var is DefineVarNode defineVarNode)
			{
				v = forContext.SetVar(this.Var.Name, null, typeof(int), defineVarNode.Modifier);
			}
			else
			{
				v = forContext.SetTempVar(this.Var.Name, null, typeof(int));
			}

			if (this.Step > 0)
			{
				if (this.IncludeEnd)
				{
					v.Set(this.Start, v.Type);
					int end = this.EndVar == null ? this.End : GetIntValue(this.EndVar);
					for (int i = this.Start; i <= end; i += this.Step, v.Set(i, v.Type))
					{
						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0) i = (int)v.Get();
						// 循环体内部可能会修改End变量值
						if (this.EndVar != null) end = GetIntValue(this.EndVar);
					}
				}
				else
				{
					v.Set(this.Start, v.Type);
					int end = this.EndVar == null ? this.End : GetIntValue(this.EndVar);
					for (int i = this.Start; i < end; i += this.Step, v.Set(i, v.Type))
					{
						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0) i = (int)v.Get();
						// 循环体内部可能会修改End变量值
						if (this.EndVar != null) end = GetIntValue(this.EndVar);
					}
				}
			}
			else
			{
				if (this.IncludeEnd)
				{
					v.Set(this.Start, v.Type);
					int end = this.EndVar == null ? this.End : GetIntValue(this.EndVar);
					for (int i = this.Start; i >= end; i += this.Step, v.Set(i, v.Type))
					{
						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0) i = (int)v.Get();
						// 循环体内部可能会修改End变量值
						if (this.EndVar != null) end = GetIntValue(this.EndVar);
					}
				}
				else
				{
					v.Set(this.Start, v.Type);
					int end = this.EndVar == null ? this.End : GetIntValue(this.EndVar);
					for (int i = this.Start; i > end; i += this.Step, v.Set(i, v.Type))
					{
						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0) i = (int)v.Get();
						// 循环体内部可能会修改End变量值
						if (this.EndVar != null) end = GetIntValue(this.EndVar);
					}
				}
			}

			return bodyResult;
		}

		public override async Task<EvalResult> EvalAsync(ScriptContext context, BuildOptions options, EvalControl control, CancellationToken cancellationToken = default)
		{
			if (this.Body == null) return new EvalResult(null, typeof(void));
			if (this.Var == null)
			{
				throw new ScriptAnalyzingException(this.Token, "require variable in for statement");
			}

			var mode = options.CompileMode;
			if (mode.HasValue && ((mode.Value & ECompileMode.Loop) == ECompileMode.Loop))
			{
				// 编译循环
				return ScriptUtils.EvalWithCompile(context, options, control, this);
			}

			Variable v;
			EvalResult bodyResult = default;
			ScriptContext bodyContext = null;
			ScriptContext forContext = new ScriptContext(context);
			EvalControl forControl = new EvalControl(control, true);

			if (this.Var is DefineVarNode defineVarNode)
			{
				v = forContext.SetVar(this.Var.Name, null, typeof(int), defineVarNode.Modifier);
			}
			else
			{
				v = forContext.SetTempVar(this.Var.Name, null, typeof(int));
			}

			if (this.Step > 0)
			{
				if (this.IncludeEnd)
				{
					v.Set(this.Start, v.Type);
					for (int i = this.Start; i <= this.End; i += this.Step, v.Set(i, v.Type))
					{
						cancellationToken.ThrowIfCancellationRequested();

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = await this.Body.EvalAsync(bodyContext, options, forControl, cancellationToken).ConfigureAwait(false);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0)
						{
							i = (int)v.Get();
						}
					}
				}
				else
				{
					v.Set(this.Start, v.Type);
					for (int i = this.Start; i < this.End; i += this.Step, v.Set(i, v.Type))
					{
						cancellationToken.ThrowIfCancellationRequested();

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = await this.Body.EvalAsync(bodyContext, options, forControl, cancellationToken).ConfigureAwait(false);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0)
						{
							i = (int)v.Get();
						}
					}
				}
			}
			else
			{
				if (this.IncludeEnd)
				{
					v.Set(this.Start, v.Type);
					for (int i = this.Start; i >= this.End; i += this.Step, v.Set(i, v.Type))
					{
						cancellationToken.ThrowIfCancellationRequested();

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = await this.Body.EvalAsync(bodyContext, options, forControl, cancellationToken).ConfigureAwait(false);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0)
						{
							i = (int)v.Get();
						}
					}
				}
				else
				{
					v.Set(this.Start, v.Type);
					for (int i = this.Start; i > this.End; i += this.Step, v.Set(i, v.Type))
					{
						cancellationToken.ThrowIfCancellationRequested();

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = await this.Body.EvalAsync(bodyContext, options, forControl, cancellationToken).ConfigureAwait(false);
						if (forControl.Terminal || forControl.Break) break;
						forControl.Continue = false;

						// 循环体内部可能会修改变量值
						if (v.Modifier == 0)
						{
							i = (int)v.Get();
						}
					}
				}
			}

			return bodyResult;
		}

		public override void Clear()
		{
			base.Clear();

			PoolManage.Return(this.Var);
			PoolManage.Return(this.Body);

			this.Var = null;
			this.Start = default;
			this.End = default;
			this.Step = default;
			this.Body = null;
			this.IncludeEnd = default;
		}

		/// <summary>
		/// 尝试将for语句转换为ForIntNode
		/// <para>支持格式：for(var i=0; i&lt;10; i++)、for(int i=0; i&lt;=10; i+=1)、for(int i=10; i&gt;0; i=i-2)</para>
		/// </summary>
		public static bool TryCreateForIntNode(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, ITreeNode init, ITreeNode condition, ITreeNode post, ITreeNode body, out ForIntNode forIntNode)
		{
			forIntNode = null;
			// 初始化语句：变量定义 = 整型常量
			if (!(init is OperatorNode initOp) || initOp.Name != "=") return false;
			if (!(initOp.Left is VariableNode varNode)) return false;
			if (!TryGetIntValue(buildContext, scriptContext, options, initOp.Right, out int start, out var startVar)) return false;
			// 条件语句：i < n / i <= n / i > n / i >= n
			if (!(condition is OperatorNode conditionOp)) return false;
			bool includeEnd;
			bool ascending;
			switch (conditionOp.Name)
			{
				case "<":
					includeEnd = false;
					ascending = true;
					break;
				case "<=":
					includeEnd = true;
					ascending = true;
					break;
				case ">":
					includeEnd = false;
					ascending = false;
					break;
				case ">=":
					includeEnd = true;
					ascending = false;
					break;
				default:
					return false;
			}
			if (!(conditionOp.Left is VariableNode conditionVar) || conditionVar.Name != varNode.Name) return false;
			if (!TryGetIntValue(buildContext, scriptContext, options, conditionOp.Right, out int end, out var endVar)) return false;
			// 后置语句：i++ / i-- / i+=n / i-=n / i=i+n / i=i-n
			if (!TryGetStep(post, varNode.Name, out int step)) return false;
			// 步长为0或者步长方向与条件不一致时不能使用ForIntNode
			if (step == 0) return false;
			if (ascending != (step > 0)) return false;
			//
			if (startVar != null) start = GetIntValue(startVar);
			forIntNode = new ForIntNode
			{
				Var = varNode,
				Start = start,
				End = end,
				EndVar = endVar,
				Step = step,
				IncludeEnd = includeEnd,
				Body = body
			};
			// 初始化节点中的变量定义节点被复用，这里解除引用，避免被回收
			initOp.Left.Parent = null;
			initOp.Left = null;
			return true;
		}

		private static int GetIntValue(Variable v)
		{
			var obj = v.Get();
			if (obj is int i) return i;
			if (obj is long l) return (int)l;
			if (obj is string s) return s.Length;
			if (obj is ICollection list) return list.Count;
			throw new Exceptions.ScriptRuntimeException($"unsupport variable {v.Name}");
		}

		/// <summary>
		/// 获取后置语句中的步长
		/// </summary>
		private static bool TryGetStep(ITreeNode post, string varName, out int step)
		{
			step = 0;
			if (!(post is OperatorNode postOp)) return false;
			switch (postOp.Name)
			{
				case "++":
					if (postOp.Left != null && postOp.Right != null) return false;
					if (postOp.Right != null)
					{
						// ++i
						if (!(postOp.Right is VariableNode varNode) || varNode.Name != varName) return false;
					}
					else
					{
						// i++
						if (!(postOp.Left is VariableNode varNode) || varNode.Name != varName) return false;
					}
					step = 1;
					return true;
				case "--":
					if (postOp.Left != null && postOp.Right != null) return false;
					if (postOp.Right != null)
					{
						// --i
						if (!(postOp.Right is VariableNode varNode) || varNode.Name != varName) return false;
					}
					else
					{
						// i--
						if (!(postOp.Left is VariableNode varNode) || varNode.Name != varName) return false;
					}
					step = -1;
					return true;
				case "+=":
					if (!(postOp.Left is VariableNode varNode3) || varNode3.Name != varName) return false;
					if (!TryGetIntValue(postOp.Right, out int addValue)) return false;
					step = addValue;
					return true;
				case "-=":
					if (!(postOp.Left is VariableNode varNode4) || varNode4.Name != varName) return false;
					if (!TryGetIntValue(postOp.Right, out int subValue)) return false;
					step = -subValue;
					return true;
				case "=":
					// i = i + n / i = i - n
					if (!(postOp.Left is VariableNode leftVar) || leftVar.Name != varName) return false;
					if (!(postOp.Right is OperatorNode rightOp)) return false;
					if (!(rightOp.Left is VariableNode rightVar) || rightVar.Name != varName) return false;
					if (!TryGetIntValue(rightOp.Right, out int value)) return false;
					if (rightOp.Name == "+")
					{
						step = value;
						return true;
					}
					if (rightOp.Name == "-")
					{
						step = -value;
						return true;
					}
					return false;
				default:
					return false;
			}
		}

		/// <summary>
		/// 获取整型常量的值
		/// </summary>
		private static bool TryGetIntValue(ITreeNode node, out int value)
		{
			value = 0;
			if (node is ObjectNode objectNode)
			{
				if (objectNode.Data is int intValue)
				{
					value = intValue;
					return true;
				}
				if (objectNode.Data is long longValue && longValue < int.MaxValue)
				{
					value = (int)longValue;
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// 获取整型常量的值
		/// </summary>
		private static bool TryGetIntValue(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, ITreeNode node, out int value, out Variable variable)
		{
			value = 0;
			variable = null;
			if (node is ObjectNode objectNode)
			{
				if (objectNode.Data is int intValue)
				{
					value = intValue;
					return true;
				}
				if (objectNode.Data is long longValue && longValue < int.MaxValue)
				{
					value = (int)longValue;
					return true;
				}
				return false;
			}
			if (node is VariableNode variableNode)
			{
				// 必须是解释执行模式
				if ((options.CreateFullTreeNode ?? false) || (options.CreateFullStatement ?? false) || (options.CompileMode ?? ECompileMode.None) != ECompileMode.None)
				{
					return false;
				}
				variable = scriptContext.GetVar(variableNode.Name);
				if (variable.Type == typeof(int) || variable.Type == typeof(long))
				{
					if (Modifiers.IsReadOnly(variable.Modifier))
					{
						value = Convert.ToInt32(variable.Get());
						variable = null;
					}
					return true;
				}
				return false;
			}
			// list.Count/array.Length
			if (node is OperatorNode opNode && opNode.Name == "." 
				&& (opNode.Left is VariableNode leftNode) && (opNode.Right is VariableNode rightNode)
				&& (rightNode.Name == "Count" || rightNode.Name == "Length"))
			{
				// 必须是解释执行模式
				if ((options.CreateFullTreeNode ?? false) || (options.CreateFullStatement ?? false) || (options.CompileMode ?? ECompileMode.None) != ECompileMode.None)
				{
					return false;
				}
				variable = scriptContext.GetVar(leftNode.Name);
				var obj = variable.Get();
				if (obj is string s)
				{
					if (Modifiers.IsReadOnly(variable.Modifier))
					{
						value = s.Length;
						variable = null;
					}
					return true;
				}
				if (obj is Array arr)
				{
					if (Modifiers.IsReadOnly(variable.Modifier))
					{
						value = arr.Length;
						variable = null;
					}
					return true;
				}
				if (obj is IList list)
				{
					if (Modifiers.IsReadOnly(variable.Modifier) && list.IsReadOnly)
					{
						value = list.Count;
						variable = null;
					}
					return true;
				}
				if (obj is ICollection)
				{
					return true;
				}
				return false;
			}
			return false;
		}
	}
}
