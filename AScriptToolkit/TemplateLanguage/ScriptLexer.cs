using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 脚本词法单元的种类
	/// </summary>
	public enum ScriptTokenKind
	{
		Keyword = 0,
		Identifier = 1,
		String = 2,
		Number = 3,
		Comment = 4,
		Operator = 5,
	}

	/// <summary>
	/// 脚本词法单元
	/// </summary>
	public sealed class ScriptToken
	{
		public ScriptTokenKind Kind { get; private set; }
		public int Start { get; private set; }
		public int Length { get; private set; }

		public ScriptToken(ScriptTokenKind kind, int start, int length)
		{
			this.Kind = kind;
			this.Start = start;
			this.Length = length;
		}

		public int End { get { return this.Start + this.Length; } }
	}

	/// <summary>
	/// <para>脚本内容的简易词法分析器，用于语法着色</para>
	/// <para>只识别关键字、标识符、字符串、数字、注释和运算符，不做语法分析</para>
	/// </summary>
	public static class ScriptLexer
	{
		private static readonly HashSet<string> _operators = new HashSet<string>(StringComparer.Ordinal)
		{
			"+", "-", "*", "/", "%", "=", "==", "!=", "<", ">", "<=", ">=", "&&", "||", "!", "&", "|", "^", "~",
			"??", "?.", "=>", "++", "--", "+=", "-=", "*=", "/=", "%=", "?:", "<<", ">>",
		};

		/// <summary>
		/// <para>把字符串与注释中的内容替换成空格</para>
		/// <para>替换之后长度不变，位置仍然对得上；</para>
		/// <para>用于扫描变量、方法时忽略注释与字符串中的内容</para>
		/// </summary>
		/// <param name="text">脚本内容</param>
		public static string MaskStringsAndComments(string text)
		{
			if (string.IsNullOrEmpty(text)) return text;
			var chars = text.ToCharArray();
			foreach (ScriptToken token in Tokenize(text, 0))
			{
				if (token.Kind != ScriptTokenKind.String && token.Kind != ScriptTokenKind.Comment) continue;
				int end = Math.Min(token.End, chars.Length);
				for (int i = token.Start; i < end; i++)
				{
					chars[i] = ' ';
				}
			}
			return new string(chars);
		}

		/// <summary>
		/// <para>把注释中的内容替换成空格</para>
		/// <para>替换之后长度不变，位置仍然对得上；字符串中的内容保持不变</para>
		/// </summary>
		/// <param name="text">脚本内容</param>
		public static string MaskComments(string text)
		{
			if (string.IsNullOrEmpty(text)) return text;
			var chars = text.ToCharArray();
			foreach (ScriptToken token in Tokenize(text, 0))
			{
				if (token.Kind != ScriptTokenKind.Comment) continue;
				int end = Math.Min(token.End, chars.Length);
				for (int i = token.Start; i < end; i++)
				{
					// 保留换行，行号不会错位
					chars[i] = chars[i] == '\r' || chars[i] == '\n' ? chars[i] : ' ';
				}
			}
			return new string(chars);
		}

		/// <summary>
		/// 分析脚本内容
		/// </summary>
		/// <param name="text">脚本内容</param>
		/// <param name="offset">脚本内容在文档中的起始位置，用于计算绝对偏移</param>
		/// <returns></returns>
		public static List<ScriptToken> Tokenize(string text, int offset)
		{
			var tokens = new List<ScriptToken>();
			if (string.IsNullOrEmpty(text)) return tokens;

			int i = 0;
			while (i < text.Length)
			{
				char c = text[i];
				if (char.IsWhiteSpace(c))
				{
					i++;
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
				{
					int start = i;
					while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
					tokens.Add(new ScriptToken(ScriptTokenKind.Comment, offset + start, i - start));
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
				{
					int start = i;
					i += 2;
					while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
					i = Math.Min(text.Length, i + 2);
					tokens.Add(new ScriptToken(ScriptTokenKind.Comment, offset + start, i - start));
					continue;
				}
				if (c == '"' || c == '\'')
				{
					int start = i;
					char quote = c;
					i++;
					while (i < text.Length)
					{
						if (text[i] == '\\')
						{
							i += 2;
							continue;
						}
						if (text[i] == quote)
						{
							i++;
							break;
						}
						i++;
					}
					tokens.Add(new ScriptToken(ScriptTokenKind.String, offset + start, i - start));
					continue;
				}
				if (char.IsDigit(c))
				{
					int start = i;
					while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '.' || text[i] == '_')) i++;
					tokens.Add(new ScriptToken(ScriptTokenKind.Number, offset + start, i - start));
					continue;
				}
				if (char.IsLetter(c) || c == '_')
				{
					int start = i;
					while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
					string word = text.Substring(start, i - start);
					tokens.Add(new ScriptToken(
						AScriptSymbols.IsKeyword(word) ? ScriptTokenKind.Keyword : ScriptTokenKind.Identifier,
						offset + start, i - start));
					continue;
				}
				if (_operators.Contains(c.ToString()))
				{
					int start = i;
					i++;
					while (i < text.Length && _operators.Contains(text.Substring(start, i - start + 1))) i++;
					tokens.Add(new ScriptToken(ScriptTokenKind.Operator, offset + start, i - start));
					continue;
				}
				i++;
			}
			return tokens;
		}
	}
}
