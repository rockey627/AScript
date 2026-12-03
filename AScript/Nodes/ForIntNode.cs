using AScript.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace AScript.Nodes
{
	public class ForIntNode : TreeNode
	{
		public VariableNode Var { get; set; }
		public int Start { get; set; }
		public int End { get; set; }
		public int Step { get; set; }
		public ITreeNode Body { get; set; }

		public bool IncludeEnd { get; set; }

		public override Expression Build(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options)
		{
			if (this.Body == null) return Expression.Empty();
			if (this.Var == null)
			{
				throw new ScriptAnalyzingException("require variable in for statement");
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
			return Expression.Block(new[] { loopVar },
				tempBuildContext.BuildBlock(scriptContext, options, initExpression, loopExpression));
		}

		public override object Eval(ScriptContext context, BuildOptions options, EvalControl control, out Type returnType)
		{
			returnType = typeof(void);
			if (this.Body == null) return null;
			if (this.Var == null)
			{
				throw new ScriptAnalyzingException("require variable in for statement");
			}

			Variable v;
			object bodyResult = null;
			ScriptContext bodyContext = null;
			ScriptContext forContext = new ScriptContext(context);
			EvalControl forControl = new EvalControl(control, true);

			if (this.Var is DefineVarNode defineVarNode)
			{
				v = forContext.SetTempVar(this.Var.Name, null, typeof(int), defineVarNode.Modifier);
			}
			else
			{
				v = forContext.SetTempVar(this.Var.Name, null, typeof(int), true);
			}

			if (this.Step > 0)
			{
				if (this.IncludeEnd)
				{
					for (int i = this.Start; i <= this.End; i += this.Step)
					{
						v.Set(i, v.Type);

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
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
					for (int i = this.Start; i < this.End; i += this.Step)
					{
						v.Set(i, v.Type);

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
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
					for (int i = this.Start; i >= this.End; i += this.Step)
					{
						v.Set(i, v.Type);

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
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
					for (int i = this.Start; i > this.End; i += this.Step)
					{
						v.Set(i, v.Type);

						if (bodyContext == null) bodyContext = new ScriptContext(forContext);
						else bodyContext.Clear();

						bodyResult = this.Body.Eval(bodyContext, options, forControl, out returnType);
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
	}
}
