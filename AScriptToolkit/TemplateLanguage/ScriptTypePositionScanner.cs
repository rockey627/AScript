using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>查找脚本中作为类型使用的名称</para>
	/// <para>包括：new 之后的对象类型、泛型类型及其类型参数、语句中声明的类型</para>
	/// <para>名称可以是命名空间限定的（System.Text.StringBuilder），</para>
	/// <para>返回的是名称的起始位置，由着色时再拆成命名空间与类型两部分：</para>
	/// <para>最后一段是类型，前面各段是命名空间，命名空间不按类型着色</para>
	/// <para>与编辑器无关，编辑器只负责把找到的位置按类型着色</para>
	/// </summary>
	public static class ScriptTypePositionScanner
	{
		/// <summary>
		/// new 之后的对象类型（可以是命名空间限定的）
		/// </summary>
		private static readonly Regex _newRegex = new Regex(
			@"(?<![A-Za-z0-9_])new\s+(?<name>[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*)",
			RegexOptions.Compiled);

		/// <summary>
		/// 泛型的类型参数列表（List&lt;string&gt;、Dictionary&lt;string, Order&gt;）
		/// </summary>
		private static readonly Regex _typeListRegex = new Regex(
			@"^\s*[A-Za-z_][A-Za-z0-9_\.]*(\s*<[^<>]*>)?(\s*\[\s*\])?"
			+ @"(\s*,\s*[A-Za-z_][A-Za-z0-9_\.]*(\s*<[^<>]*>)?(\s*\[\s*\])?)*\s*$",
			RegexOptions.Compiled);

		/// <summary>
		/// <para>收集脚本中作为类型使用的名称的起始位置</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <returns>名称在文档中的起始位置</returns>
		public static List<int> Collect(string script, int contentStart)
		{
			var result = new List<int>();
			if (string.IsNullOrEmpty(script)) return result;

			// new 之后的对象类型
			foreach (Match match in _newRegex.Matches(script))
			{
				result.Add(contentStart + match.Groups["name"].Index);
			}

			// 泛型类型及其类型参数
			CollectGenericTypes(script, contentStart, result);

			// 语句中声明的类型（parameter name Type;、context name Type;）
			foreach (TemplateStatementOccurrence statement in TemplateStatement.FindAll(script))
			{
				if (statement.TypeExpressionStart < 0) continue;
				result.Add(contentStart + statement.TypeExpressionStart);
			}

			return result;
		}

		/// <summary>
		/// <para>收集泛型类型及其类型参数的位置</para>
		/// <para>例如 List&lt;Order&gt; 中的 List 与 Order 都是类型</para>
		/// </summary>
		private static void CollectGenericTypes(string script, int contentStart, List<int> result)
		{
			for (int i = 0; i < script.Length; i++)
			{
				if (!IsIdentifierStart(script[i])) continue;
				// 标识符的开头（前面不是标识符字符）
				if (i > 0 && IsIdentifierChar(script[i - 1])) continue;

				// 类型名（可能是命名空间限定的：System.Collections.Generic.List）
				int nameStart = i;
				int end = i;
				while (end < script.Length && IsIdentifierChar(script[end])) end++;
				int lastSegmentStart = nameStart;
				while (end < script.Length && script[end] == '.' && end + 1 < script.Length
					&& IsIdentifierStart(script[end + 1]))
				{
					end++;
					lastSegmentStart = end;
					while (end < script.Length && IsIdentifierChar(script[end])) end++;
				}
				string name = script.Substring(lastSegmentStart, end - lastSegmentStart);
				if (!IsTypeName(name)) continue;

				// 泛型：类型名之后是 '<'
				int j = end;
				while (j < script.Length && char.IsWhiteSpace(script[j])) j++;
				if (j >= script.Length || script[j] != '<') continue;

				int close = FindMatchingAngle(script, j);
				if (close < 0) continue;

				string args = script.Substring(j + 1, close - j - 1);
				// 泛型的类型参数不会跨行，跨行时多半是比较表达式（例如 if (A < B)）
				if (args.IndexOf('\n') >= 0 || args.IndexOf('\r') >= 0) continue;
				// 类型参数必须都是类型，否则说明这是比较表达式
				if (!_typeListRegex.IsMatch(args)) continue;

				result.Add(contentStart + nameStart);
				foreach (int argStart in FindNameStarts(args))
				{
					result.Add(contentStart + j + 1 + argStart);
				}
				i = close;
			}
		}

		/// <summary>
		/// <para>找出文字中各个名称的起始位置</para>
		/// <para>名称可以是命名空间限定的（AScript.Test.Consoles.Order），</para>
		/// <para>此时只返回第一段的位置</para>
		/// </summary>
		/// <param name="text">文字</param>
		/// <returns>名称的起始位置</returns>
		private static List<int> FindNameStarts(string text)
		{
			var result = new List<int>();
			if (string.IsNullOrEmpty(text)) return result;
			int i = 0;
			while (i < text.Length)
			{
				if (!IsIdentifierStart(text[i])) { i++; continue; }
				// 名称的开头：前面不是标识符字符，也不是点号
				if (i > 0 && (IsIdentifierChar(text[i - 1]) || text[i - 1] == '.')) { i++; continue; }
				result.Add(i);
				// 跳过整个名称
				while (i < text.Length && (IsIdentifierChar(text[i]) || text[i] == '.')) i++;
			}
			return result;
		}

		/// <summary>
		/// 查找与 '&lt;' 配对的 '&gt;'，没有找到时返回 -1
		/// </summary>
		private static int FindMatchingAngle(string text, int start)
		{
			int depth = 0;
			for (int i = start; i < text.Length; i++)
			{
				if (text[i] == '<')
				{
					depth++;
				}
				else if (text[i] == '>')
				{
					depth--;
					if (depth == 0) return i;
				}
			}
			return -1;
		}

		/// <summary>
		/// 名称是否可能是类型名
		/// </summary>
		private static bool IsTypeName(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			if (AScriptSymbols.IsType(name)) return true;
			// 类型名以大写字母开头
			return char.IsUpper(name[0]);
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
