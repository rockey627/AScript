using AScript.Syntaxs;
using System;
using System.Collections.Generic;
using System.Text;

namespace AScript.Generation.TokenHandlers
{
	public class GenerateContextTokenHandler : ITokenHandler
	{
		private readonly Dictionary<string, GenerateVariable> _ContextVariables;

		public GenerateContextTokenHandler(Dictionary<string, GenerateVariable> contextVariables)
		{
			_ContextVariables = contextVariables;
		}

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			// context orders List<Order> [=] [defaultValue];
			// 类型与默认值之间使用空格分隔，默认值为类型之后的全部内容（不允许换行）
			var variableToken = e.TokenReader.Read();
			if (!variableToken.HasValue) return;
			if (variableToken.Value.Type != ETokenType.Word || variableToken.Value.Line != e.CurrentToken.Line)
			{
				e.TokenReader.Push(variableToken.Value);
				return;
			}
			// 读取类型
			string type = ReadType(analyzer, e, out var end);
			string defaultValue = null;
			if (!end) defaultValue = ReadValue(analyzer, e);
			//
			e.IsHandled = true;
			if (!e.Ignore)
			{
				if (_ContextVariables != null)
				{
					_ContextVariables[variableToken.Value.Value] = new GenerateVariable(type, defaultValue);
				}
				else
				{

				}
			}
		}

		private string ReadType(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e, out bool end)
		{
			end = true;
			var sb = new StringBuilder();
			int angle = 0;
			char? c;
			while (true)
			{
				c = e.TokenReader.CharReader.Read();
				if (!c.HasValue) break;
				if (c.Value == '\r' || c.Value == '\n' || c.Value == ';')
				{
					e.TokenReader.CharReader.Push(c.Value);
					break;
				}
				if (c.Value == '<') angle++;
				else if (c.Value == '>')
				{
					if (angle > 0) angle--;
				}
				else if (char.IsWhiteSpace(c.Value))
				{
					if (sb.Length == 0) continue;
					if (angle == 0)
					{
						end = false;
						break;
					}
				}
				else if (c.Value == '=')
				{
					end = false;
					break;
				}
				sb.Append(c.Value);
			}
			return sb.ToString();
		}

		private string ReadValue(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			var sb = new StringBuilder();
			char? c;
			while (true)
			{
				c = e.TokenReader.CharReader.Read();
				if (!c.HasValue) break;
				if (c.Value == '\r' || c.Value == '\n' || c.Value == ';')
				{
					e.TokenReader.CharReader.Push(c.Value);
					break;
				}
				if (char.IsWhiteSpace(c.Value) || c.Value == '=')
				{
					if (sb.Length > 0) sb.Append(c.Value);
					continue;
				}
				if (c.Value == '\'' || c.Value == '"')
				{
					e.TokenReader.CharReader.Push(c.Value);
					var s = e.TokenReader.Read();
					sb.Append('"').Append(s.Value.Value).Append('"');
				}
				else
				{
					sb.Append(c.Value);
				}
			}
			for (int i = sb.Length - 1; i >= 0; i--)
			{
				if (char.IsWhiteSpace(sb[i]))
				{
					sb.Remove(i, 1);
				}
				else break;
			}
			return sb.ToString();
		}
	}
}
