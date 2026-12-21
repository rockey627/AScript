using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>脚本语句的种类</para>
	/// <para>模板中没有单独的「指令」：using、parameter、context 都是脚本关键字，</para>
	/// <para>只要是脚本就可以写这些语句：脚本行（@...）、脚本块（@{ }、@()）、表达式（${ }）</para>
	/// </summary>
	public enum TemplateStatementKind
	{
		/// <summary>
		/// 不是模板语句
		/// </summary>
		None = 0,
		/// <summary>
		/// using 命名空间;
		/// </summary>
		Using = 1,
		/// <summary>
		/// parameter 变量名 类型;
		/// </summary>
		Parameter = 2,
		/// <summary>
		/// context 变量名 类型;
		/// </summary>
		Context = 3,
	}

	/// <summary>
	/// <para>脚本中的一句语句</para>
	/// <para>语句的关键字必须位于语句的开头：行首、分号之后、大括号之后</para>
	/// </summary>
	public sealed class TemplateStatementOccurrence
	{
		/// <summary>关键字在脚本内容中的起始位置</summary>
		public int Start { get; private set; }
		/// <summary>关键字的长度</summary>
		public int Length { get; private set; }
		/// <summary>语句的结束位置（分号的位置，没有分号时是语句内容之后）</summary>
		public int End { get; private set; }
		/// <summary>语句的种类</summary>
		public TemplateStatementKind Kind { get; private set; }
		/// <summary>parameter / context 声明的变量名</summary>
		public string Name { get; private set; }
		/// <summary>变量名在脚本内容中的位置（没有变量名时为 -1）</summary>
		public int NameStart { get; private set; }
		/// <summary>声明的类型名</summary>
		public string TypeName { get; private set; }
		/// <summary>类型名最后一段在脚本内容中的位置（没有类型时为 -1）</summary>
		public int TypeStart { get; private set; }
		/// <summary>
		/// <para>类型名第一段在脚本内容中的位置（没有类型时为 -1）</para>
		/// <para>命名空间限定的类型（System.Text.StringBuilder）中第一段是 System</para>
		/// </summary>
		public int TypeExpressionStart { get; private set; }
		/// <summary>using 引入的命名空间</summary>
		public string Namespace { get; private set; }
		/// <summary>命名空间最后一段在脚本内容中的位置（没有命名空间时为 -1）</summary>
		public int NamespaceStart { get; private set; }

		public TemplateStatementOccurrence(int start, int length, int end, TemplateStatementKind kind,
			string name, int nameStart, string typeName, int typeStart, int typeExpressionStart,
			string ns, int nsStart)
		{
			this.Start = start;
			this.Length = length;
			this.End = end;
			this.Kind = kind;
			this.Name = name;
			this.NameStart = nameStart;
			this.TypeName = typeName;
			this.TypeStart = typeStart;
			this.TypeExpressionStart = typeExpressionStart;
			this.Namespace = ns;
			this.NamespaceStart = nsStart;
		}
	}

	/// <summary>
	/// <para>模板中的脚本语句</para>
	/// <para>using、parameter、context 是脚本关键字，出现位置不限：</para>
	/// <para>- 脚本行：@using System;</para>
	/// <para>- 脚本块：@{ using System; }</para>
	/// <para>- 表达式：${ using System; }</para>
	/// </summary>
	public static class TemplateStatement
	{
		/// <summary>
		/// 语句的关键字
		/// </summary>
		public static readonly string[] Keywords = new[] { "using", "parameter", "context" };

		/// <summary>
		/// <para>取得脚本内容中的语句关键字</para>
		/// <para>关键字必须是脚本内容中的第一个语句（前面可以有空白）</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="start">关键字在脚本内容中的起始位置（没有关键字时为 -1）</param>
		/// <param name="length">关键字的长度（没有关键字时为 0）</param>
		/// <returns>是否是语句的关键字</returns>
		public static bool TryGetKeyword(string script, out int start, out int length)
		{
			start = -1;
			length = 0;
			List<TemplateStatementOccurrence> statements = FindAll(script);
			if (statements.Count == 0) return false;
			start = statements[0].Start;
			length = statements[0].Length;
			return true;
		}

		/// <summary>
		/// 取得脚本内容中第一个语句的种类
		/// </summary>
		/// <param name="script">脚本内容</param>
		public static TemplateStatementKind GetKind(string script)
		{
			List<TemplateStatementOccurrence> statements = FindAll(script);
			if (statements.Count == 0) return TemplateStatementKind.None;
			return statements[0].Kind;
		}

		/// <summary>
		/// 单词是否是语句关键字
		/// </summary>
		/// <param name="word">单词</param>
		public static bool IsKeyword(string word)
		{
			return GetKindByWord(word) != TemplateStatementKind.None;
		}

		/// <summary>
		/// 单词对应的语句种类
		/// </summary>
		/// <param name="word">单词</param>
		public static TemplateStatementKind GetKindByWord(string word)
		{
			if (string.IsNullOrEmpty(word)) return TemplateStatementKind.None;
			if (string.Equals(word, "using", StringComparison.OrdinalIgnoreCase)) return TemplateStatementKind.Using;
			if (string.Equals(word, "parameter", StringComparison.OrdinalIgnoreCase)) return TemplateStatementKind.Parameter;
			if (string.Equals(word, "context", StringComparison.OrdinalIgnoreCase)) return TemplateStatementKind.Context;
			return TemplateStatementKind.None;
		}

		/// <summary>
		/// <para>找出脚本内容中所有的语句</para>
		/// <para>语句的关键字必须位于语句的开头：行首、分号之后、大括号之后</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		public static List<TemplateStatementOccurrence> FindAll(string script)
		{
			var result = new List<TemplateStatementOccurrence>();
			if (string.IsNullOrEmpty(script)) return result;
			// 字符串与注释中的内容不参与匹配
			string masked = ScriptLexer.MaskStringsAndComments(script);

			int i = 0;
			bool statementStart = true;
			while (i < masked.Length)
			{
				char c = masked[i];
				if (char.IsWhiteSpace(c)) { i++; continue; }
				// 分号、大括号之后可以开始新的语句
				if (c == ';' || c == '{' || c == '}')
				{
					statementStart = true;
					i++;
					continue;
				}
				if (!statementStart) { i++; continue; }
				if (!IsIdentifierStart(c)) { statementStart = false; i++; continue; }

				int wordEnd = i;
				while (wordEnd < masked.Length && IsIdentifierChar(masked[wordEnd])) wordEnd++;
				string word = script.Substring(i, wordEnd - i);
				TemplateStatementKind kind = GetKindByWord(word);
				// 关键字后面必须是空白、分号或者脚本结束
				bool valid = kind != TemplateStatementKind.None
					&& (wordEnd >= masked.Length || char.IsWhiteSpace(masked[wordEnd]) || masked[wordEnd] == ';');
				if (!valid)
				{
					statementStart = false;
					i = wordEnd;
					continue;
				}

				TemplateStatementOccurrence occurrence = ParseStatement(script, masked, i, wordEnd, kind);
				result.Add(occurrence);
				i = occurrence.End;
				// 语句之后可以开始新的语句
				statementStart = true;
			}
			return result;
		}

		/// <summary>
		/// <para>取得脚本内容中作为语句关键字的位置</para>
		/// <para>只有 using 命名空间、parameter 变量名 类型、context 变量名 类型 这种形式才算语句关键字，</para>
		/// <para>其他情况（例如 using 是变量名）不算</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <returns>语句关键字在脚本内容中的起始位置</returns>
		public static HashSet<int> GetStatementKeywordPositions(string script)
		{
			var result = new HashSet<int>();
			foreach (TemplateStatementOccurrence statement in FindAll(script))
			{
				if (!HasDeclaredTarget(statement)) continue;
				result.Add(statement.Start);
			}
			return result;
		}

		/// <summary>
		/// <para>语句是否声明了对象</para>
		/// <para>using 之后要有命名空间，parameter、context 之后要有变量名</para>
		/// </summary>
		/// <param name="statement">语句</param>
		public static bool HasDeclaredTarget(TemplateStatementOccurrence statement)
		{
			if (statement == null) return false;
			if (statement.Kind == TemplateStatementKind.Using) return !string.IsNullOrEmpty(statement.Namespace);
			return !string.IsNullOrEmpty(statement.Name);
		}

		/// <summary>
		/// <para>取得脚本内容中 using 语句引入的命名空间</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		public static List<string> GetNamespaces(string script)
		{
			var result = new List<string>();
			foreach (TemplateStatementOccurrence statement in FindAll(script))
			{
				if (statement.Kind != TemplateStatementKind.Using) continue;
				if (string.IsNullOrEmpty(statement.Namespace)) continue;
				result.Add(statement.Namespace);
			}
			return result;
		}

		/// <summary>
		/// <para>取得脚本内容中所有 parameter / context 语句声明的变量</para>
		/// <para>一个脚本区域中可能有多个声明</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="names">声明的变量（变量名、类型名、语句种类）</param>
		public static void GetDeclarations(string script, List<Tuple<string, string, TemplateStatementKind>> names)
		{
			if (names == null) return;
			foreach (TemplateStatementOccurrence statement in FindAll(script))
			{
				if (statement.Kind != TemplateStatementKind.Parameter
					&& statement.Kind != TemplateStatementKind.Context) continue;
				if (string.IsNullOrEmpty(statement.Name)) continue;
				names.Add(Tuple.Create(statement.Name, statement.TypeName, statement.Kind));
			}
		}

		/// <summary>
		/// 某个单词是否是语句关键字的前缀
		/// </summary>
		/// <param name="word">单词</param>
		public static bool IsKeywordPrefix(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			foreach (string keyword in Keywords)
			{
				if (keyword.Length > word.Length && keyword.StartsWith(word, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// <para>把脚本内容中的语句替换成空格</para>
		/// <para>替换之后长度不变，位置仍然对得上；语句声明的变量不会被当作局部变量</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		public static string MaskStatements(string script)
		{
			if (string.IsNullOrEmpty(script)) return script;
			List<TemplateStatementOccurrence> statements = FindAll(script);
			if (statements.Count == 0) return script;

			var chars = script.ToCharArray();
			foreach (TemplateStatementOccurrence statement in statements)
			{
				// 只有声明了对象的语句才屏蔽，using 是变量名时不算语句
				if (!HasDeclaredTarget(statement)) continue;
				int end = Math.Min(chars.Length, statement.End + 1);
				for (int i = statement.Start; i < end; i++)
				{
					if (chars[i] == '\r' || chars[i] == '\n') continue;
					chars[i] = ' ';
				}
			}
			return new string(chars);
		}

		/// <summary>
		/// <para>解析一句语句</para>
		/// <para>using System.Text; / parameter name string; / context user UserInfo;</para>
		/// </summary>
		private static TemplateStatementOccurrence ParseStatement(string script, string masked, int keywordStart,
			int keywordEnd, TemplateStatementKind kind)
		{
			string name = null;
			int nameStart = -1;
			string typeName = null;
			int typeStart = -1;
			int typeExpressionStart = -1;
			string ns = null;
			int nsStart = -1;

			int i = keywordEnd;
			while (i < masked.Length && char.IsWhiteSpace(masked[i])) i++;

			if (kind == TemplateStatementKind.Using)
			{
				// using System.Text;
				if (i < masked.Length && IsIdentifierStart(masked[i]))
				{
					int start = i;
					int nsEnd = i;
					while (nsEnd < masked.Length && IsIdentifierChar(masked[nsEnd])) nsEnd++;
					// 命名空间的后续部分（System.Text）
					int segmentStart = start;
					while (nsEnd < masked.Length && masked[nsEnd] == '.')
					{
						int next = nsEnd + 1;
						if (next >= masked.Length || !IsIdentifierStart(masked[next])) break;
						int segmentEnd = next;
						while (segmentEnd < masked.Length && IsIdentifierChar(masked[segmentEnd])) segmentEnd++;
						segmentStart = next;
						nsEnd = segmentEnd;
					}
					ns = script.Substring(start, nsEnd - start);
					nsStart = segmentStart;
					i = nsEnd;
				}
			}
			else
			{
				// parameter name string; / context user UserInfo;
				if (i < masked.Length && IsIdentifierStart(masked[i]))
				{
					int nameEnd = i;
					while (nameEnd < masked.Length && IsIdentifierChar(masked[nameEnd])) nameEnd++;
					name = script.Substring(i, nameEnd - i);
					nameStart = i;
					i = nameEnd;

					// 类型名：类型名与变量名之间必须有空白
					int j = i;
					while (j < masked.Length && char.IsWhiteSpace(masked[j])) j++;
					if (j > i && j < masked.Length && IsIdentifierStart(masked[j]))
					{
						int typeBegin = j;
						int typeEnd = j;
						while (typeEnd < masked.Length && IsIdentifierChar(masked[typeEnd])) typeEnd++;
						// 命名空间限定的类型（System.Text.StringBuilder）
						int lastSegment = typeBegin;
						while (typeEnd < masked.Length && masked[typeEnd] == '.')
						{
							int next = typeEnd + 1;
							if (next >= masked.Length || !IsIdentifierStart(masked[next])) break;
							int segmentEnd = next;
							while (segmentEnd < masked.Length && IsIdentifierChar(masked[segmentEnd])) segmentEnd++;
							lastSegment = next;
							typeEnd = segmentEnd;
						}
						// 泛型参数（List<Order>）
						if (typeEnd < masked.Length && masked[typeEnd] == '<')
						{
							int close = FindMatchingAngle(masked, typeEnd);
							if (close > 0) typeEnd = close + 1;
						}
						// 数组标记（int[]）
						while (typeEnd < masked.Length && masked[typeEnd] == '[')
						{
							int close = masked.IndexOf(']', typeEnd);
							if (close < 0) break;
							typeEnd = close + 1;
						}
						typeName = script.Substring(typeBegin, typeEnd - typeBegin).Trim();
						typeStart = lastSegment;
						typeExpressionStart = typeBegin;
						i = typeEnd;
					}
				}
			}

			// 语句的结束位置：分号（没有分号时到行尾）
			int end = i;
			while (end < masked.Length && masked[end] != ';' && masked[end] != '\n' && masked[end] != '\r') end++;

			return new TemplateStatementOccurrence(keywordStart, keywordEnd - keywordStart, end, kind,
				name, nameStart, typeName, typeStart, typeExpressionStart, ns, nsStart);
		}

		/// <summary>
		/// 查找与 '&lt;' 配对的 '&gt;'，没有找到时返回 -1
		/// </summary>
		private static int FindMatchingAngle(string text, int start)
		{
			int depth = 0;
			for (int i = start; i < text.Length; i++)
			{
				if (text[i] == '<') depth++;
				else if (text[i] == '>')
				{
					depth--;
					if (depth == 0) return i;
				}
			}
			return -1;
		}

		private static bool IsIdentifierStart(char c)
		{
			return char.IsLetter(c) || c == '_';
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
