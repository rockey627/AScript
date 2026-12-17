using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>查找配对的括号</para>
	/// <para>光标位于括号上时，给出与之配对的括号的位置，编辑器据此高亮显示</para>
	/// <para>该类不依赖编辑器，可以在任何环境中使用</para>
	/// </summary>
	public static class ScriptBraceMatcher
	{
		/// <summary>
		/// <para>查找光标处括号的配对位置</para>
		/// <para>光标位于括号上或者紧挨着括号时都能找到配对的括号</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <param name="openPosition">开始括号的位置</param>
		/// <param name="closePosition">结束括号的位置</param>
		/// <returns>没有找到配对的括号时返回 false</returns>
		public static bool TryFindMatch(TemplateDocument document, int caret, out int openPosition, out int closePosition)
		{
			openPosition = -1;
			closePosition = -1;
			if (document == null) return false;
			string text = document.Text;
			if (caret < 0 || caret > text.Length) return false;

			// 光标处的字符，或者光标紧前面的字符
			int position = -1;
			if (caret < text.Length && IsBrace(text[caret])) position = caret;
			else if (caret > 0 && IsBrace(text[caret - 1])) position = caret - 1;
			if (position < 0) return false;

			int other;
			if (!BuildPairs(document).TryGetValue(position, out other)) return false;

			openPosition = Math.Min(position, other);
			closePosition = Math.Max(position, other);
			return true;
		}

		/// <summary>
		/// 是否是括号字符
		/// </summary>
		public static bool IsBrace(char c)
		{
			return c == '{' || c == '}' || c == '(' || c == ')';
		}

		/// <summary>
		/// <para>计算文档中所有配对的括号</para>
		/// <para>脚本中的括号与模板普通文本中的括号都参与配对；</para>
		/// <para>模板标记本身（@{ }、${ }）也是一对括号</para>
		/// </summary>
		private static Dictionary<int, int> BuildPairs(TemplateDocument document)
		{
			var pairs = new Dictionary<int, int>();
			// 脚本代码中的括号（可以跨脚本区域配对）
			var braces = new Stack<int>();
			var parens = new Stack<int>();
			// 模板普通文本中的括号（可以跨脚本区域配对）
			var textBraces = new Stack<int>();
			var textParens = new Stack<int>();
			string text = document.Text;

			foreach (var region in document.Regions)
			{
				switch (region.Type)
				{
					case TemplateRegionType.ScriptBlock:
					case TemplateRegionType.Expression:
					{
						// 模板标记 @{ }、${ } 本身也是一对括号，
						// 但不参与代码括号的配对（代码中的括号可以跨脚本区域配对）
						int open = region.Start + 1;
						if (open >= text.Length) break;
						// 脚本块没有闭合时没有配对的括号
						bool closed = region.End - 1 > open && region.End - 1 == region.ContentEnd;

						Scan(text, region.ContentStart, region.ContentEnd, braces, parens, pairs);

						if (closed)
						{
							int close = region.End - 1;
							pairs[open] = close;
							pairs[close] = open;
						}
						break;
					}

					case TemplateRegionType.ScriptLine:
					case TemplateRegionType.Directive:
						Scan(text, region.ContentStart, region.ContentEnd, braces, parens, pairs);
						break;

					case TemplateRegionType.Text:
						// 模板普通文本中的括号也配对，光标位于文本中的括号上时同样要高亮；
						// 文本中的括号与后面（中间可以隔多个脚本块）的文本括号配对
						ScanText(text, region.Start, region.End, textBraces, textParens, pairs);
						break;
				}
			}
			return pairs;
		}

		/// <summary>
		/// 扫描一段脚本内容，记录其中配对的括号
		/// </summary>
		private static void Scan(string text, int start, int end, Stack<int> braces, Stack<int> parens,
			Dictionary<int, int> pairs)
		{
			int i = start;
			while (i < end)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					// 字符串中的括号不配对
					i = SkipString(text, i, end);
					continue;
				}
				if (c == '/' && i + 1 < end && text[i + 1] == '/')
				{
					// 单行注释
					while (i < end && text[i] != '\r' && text[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < end && text[i + 1] == '*')
				{
					// 块注释
					i += 2;
					while (i + 1 < end && !(text[i] == '*' && text[i + 1] == '/')) i++;
					i = Math.Min(end, i + 2);
					continue;
				}
				switch (c)
				{
					case '{':
						braces.Push(i);
						break;
					case '}':
						if (braces.Count > 0) Pair(braces, i, pairs);
						break;
					case '(':
						parens.Push(i);
						break;
					case ')':
						if (parens.Count > 0) Pair(parens, i, pairs);
						break;
				}
				i++;
			}
		}

		private static void Pair(Stack<int> stack, int close, Dictionary<int, int> pairs)
		{
			int open = stack.Pop();
			pairs[open] = close;
			pairs[close] = open;
		}

		/// <summary>
		/// <para>扫描模板普通文本中的括号，记录其中配对的括号</para>
		/// <para>普通文本不是代码，其中的引号等字符没有特殊含义，因此只做括号的配对；</para>
		/// <para>文本中的括号可以跨脚本区域配对（中间隔多个脚本块也可以）</para>
		/// </summary>
		private static void ScanText(string text, int start, int end, Stack<int> braces, Stack<int> parens,
			Dictionary<int, int> pairs)
		{
			for (int i = start; i < end; i++)
			{
				switch (text[i])
				{
					case '{':
						braces.Push(i);
						break;
					case '}':
						if (braces.Count > 0) Pair(braces, i, pairs);
						break;
					case '(':
						parens.Push(i);
						break;
					case ')':
						if (parens.Count > 0) Pair(parens, i, pairs);
						break;
				}
			}
		}

		/// <summary>
		/// 跳过字符串字面量，返回字符串结束后的位置
		/// </summary>
		private static int SkipString(string text, int start, int end)
		{
			char quote = text[start];
			int i = start + 1;
			while (i < end)
			{
				char c = text[i];
				if (c == '\\')
				{
					i += 2;
					continue;
				}
				if (c == quote) return i + 1;
				i++;
			}
			return end;
		}
	}
}
