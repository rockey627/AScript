using AScript.Generation;
using AScript.Nodes;
using AScript.Syntaxs;
using System;
using System.Text;

namespace AScript.TokenHandlers
{
	public class TemplateUsingTokenHandler : ITokenHandler
	{
		private readonly Generator _generator;

		public TemplateUsingTokenHandler(Generator generator)
		{
			_generator = generator;
		}

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			// using Test.Models;
			var variableToken = e.TokenReader.Read();
			if (!variableToken.HasValue) return;
			if (variableToken.Value.Type != ETokenType.Word || variableToken.Value.Line != e.CurrentToken.Line)
			{
				e.TokenReader.Push(variableToken.Value);
				return;
			}
			// 读取类型
			var sb = new StringBuilder(variableToken.Value.Value);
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
			// 
			e.IsHandled = true;
			//e.End = true;
			if (!e.Ignore)
			{
				//var node = new TemplateUsingNode { Namespace = sb.ToString().Trim() };
				//e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, node);
				_generator.AddUsing(sb.ToString().Trim());
			}
		}
	}
}
