using AScript.Syntaxs;
using System;
using System.Collections.Generic;
using System.Text;

namespace AScript.Generation.TokenHandlers
{
	public class GenerateParameterTokenHandler : ITokenHandler
	{
		private readonly Dictionary<string, object> _Parameters;

		public GenerateParameterTokenHandler(Dictionary<string, object> parameters)
		{
			_Parameters = parameters;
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
			if (!e.Ignore && _Parameters != null)
			{
				_Parameters[variableToken.Value.Value] = sb.ToString().Trim();
			}
		}
	}
}
