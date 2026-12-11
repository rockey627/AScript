using System;
using System.Linq.Expressions;

namespace AScript.Nodes
{
	public class TemplateParameterNode : TreeNode
	{
		public string Variable { get; set; }
		public string Type { get; set; }

		public override Expression Build(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options)
		{
			return null;
		}

		public override object Eval(ScriptContext context, BuildOptions options, EvalControl control, out Type returnType)
		{
			returnType = typeof(void);
			return null;
		}
	}
}
