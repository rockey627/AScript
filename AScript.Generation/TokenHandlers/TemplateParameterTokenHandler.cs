using AScript.Generation;
using AScript.Nodes;
using AScript.Syntaxs;
using System;
using System.Text;

namespace AScript.TokenHandlers
{
	public class TemplateParameterTokenHandler : ITokenHandler
	{
		private readonly Generator _generator;

		public TemplateParameterTokenHandler(Generator generator)
		{
			_generator = generator;
		}

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			// parameter orders List<Order>;
			var variableToken = e.TokenReader.Read();
			if (!variableToken.HasValue) return;
			if (variableToken.Value.Type != ETokenType.Word || variableToken.Value.Line != e.CurrentToken.Line)
			{
				e.TokenReader.Push(variableToken.Value);
				return;
			}
			// 读取类型
			var sb = new StringBuilder();
			while (true)
			{
				var c = e.TokenReader.CharReader.Read();
				if (!c.HasValue) break;
				if (c.Value == '\r' || c.Value == '\n')
				{
					e.TokenReader.CharReader.Push(c.Value);
					break;
				}
				if (c.Value == ';')
				{
					if (sb.Length == 0) e.TokenReader.CharReader.Push(c.Value);
					break;
				}
				sb.Append(c.Value);
			}
			if (sb.Length == 0)
			{
				e.TokenReader.Push(variableToken.Value);
				return;
			}
			//
			e.IsHandled = true;
			//e.End = true;
			if (!e.Ignore)
			{
				//var node = new TemplateParameterNode { Variable = variableToken.Value.Value, Type = sb.ToString().Trim() };
				//e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, node);
				_generator.AddMethodParameter(variableToken.Value.Value, sb.ToString().Trim());
			}
		}
	}
}
