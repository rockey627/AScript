using System;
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
			throw new NotImplementedException();
		}

		public override object Eval(ScriptContext context, BuildOptions options, EvalControl control, out Type returnType)
		{
			returnType = typeof(void);
			if (this.Body == null) return null;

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
