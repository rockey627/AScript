using AScript.Syntaxs;
using System;
using System.Collections.Generic;
using System.Text;

namespace AScript.Generation.TokenHandlers
{
	public class GenerateUsingTokenHandler : ITokenHandler
	{
		private readonly HashSet<string> _Usings;

		public GenerateUsingTokenHandler(HashSet<string> usings)
		{
			_Usings = usings;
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
			if (!e.Ignore && _Usings != null)
			{
				_Usings.Add(sb.ToString().Trim());
			}
		}
	}
}
