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
			// context orders List<Order> [defaultValue];
			// 类型与默认值之间使用空格分隔，默认值为类型之后的全部内容（不允许换行）
			var variableToken = e.TokenReader.Read();
			if (!variableToken.HasValue) return;
			if (variableToken.Value.Type != ETokenType.Word || variableToken.Value.Line != e.CurrentToken.Line)
			{
				e.TokenReader.Push(variableToken.Value);
				return;
			}
			// 读取声明内容（类型 + 默认值），一直读取到行尾
			var sb = new StringBuilder();
			ReadToLineEnd(e, sb);
			// 移除末尾的分号
			var text = sb.ToString().TrimEnd();
			if (text.EndsWith(";", StringComparison.Ordinal))
			{
				text = text.Substring(0, text.Length - 1).TrimEnd();
			}
			// 拆分类型与默认值
			var type = ReadType(text, out var defaultValue);
			if (type.Length == 0)
			{
				// 没有有效的声明内容，还原已读取的内容
				e.TokenReader.CharReader.Push(sb.ToString());
				e.TokenReader.Push(variableToken.Value);
				return;
			}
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

		/// <summary>
		/// 读取到行尾的内容，换行符保留在流中
		/// </summary>
		private static void ReadToLineEnd(TokenAnalyzingArgs e, StringBuilder sb)
		{
			while (true)
			{
				var c = e.TokenReader.CharReader.Read();
				if (!c.HasValue) break;
				char ch = c.Value;
				if (ch == '\r' || ch == '\n')
				{
					e.TokenReader.CharReader.Push(ch);
					break;
				}
				sb.Append(ch);
			}
		}

		/// <summary>
		/// <para>读取类型，类型与默认值之间使用空格分隔</para>
		/// <para>默认值就是类型之后的全部内容（末尾的分号已被移除）</para>
		/// </summary>
		/// <param name="text">声明文本</param>
		/// <param name="defaultValue">解析出的默认值，没有默认值时为 null</param>
		/// <returns>解析出的类型</returns>
		private static string ReadType(string text, out string defaultValue)
		{
			defaultValue = null;
			// 跳过类型前的空白
			int start = 0;
			while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
			// 类型中允许出现泛型参数，例如 Dictionary<string, int>
			int angle = 0;
			int i = start;
			while (i < text.Length)
			{
				char ch = text[i];
				if (ch == '<') angle++;
				else if (ch == '>')
				{
					if (angle > 0) angle--;
				}
				else if ((char.IsWhiteSpace(ch) || ch == '=') && angle == 0) break;
				i++;
			}
			var type = text.Substring(start, i - start).Trim();
			if (i >= text.Length) return type;
			var value = text.Substring(i).Trim();
			// 兼容 = 0 的写法
			if (value.StartsWith("=", StringComparison.Ordinal))
			{
				value = value.Substring(1).Trim();
			}
			defaultValue = value.Length == 0 ? null : value;
			return type;
		}
	}
}
