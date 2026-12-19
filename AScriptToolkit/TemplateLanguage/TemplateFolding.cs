using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>可折叠的区域</para>
	/// <para>对应模板中的多行脚本块（@{ ... }、@( ... )）与表达式（${ ... }）</para>
	/// </summary>
	public sealed class TemplateFoldingRegion
	{
		/// <summary>区域的起始位置</summary>
		public int Start { get; private set; }
		/// <summary>区域的长度</summary>
		public int Length { get; private set; }
		/// <summary>折叠后显示的内容</summary>
		public string CollapsedForm { get; private set; }
		/// <summary>折叠标记的提示内容</summary>
		public string HintForm { get; private set; }

		public TemplateFoldingRegion(int start, int length, string collapsedForm, string hintForm)
		{
			this.Start = start;
			this.Length = length;
			this.CollapsedForm = collapsedForm;
			this.HintForm = hintForm;
		}

		/// <summary>区域的结束位置（不包含）</summary>
		public int End
		{
			get { return this.Start + this.Length; }
		}
	}

	/// <summary>
	/// <para>模板的折叠区域</para>
	/// <para>脚本块（@{ ... }、@( ... )）、表达式（${ ... }）与注释块（@* ... *@）跨多行时可以折叠，</para>
	/// <para>单行的脚本块不折叠，未闭合的脚本块也不折叠</para>
	/// </summary>
	public static class TemplateFolding
	{
		/// <summary>
		/// <para>获取文档中所有可以折叠的区域</para>
		/// <para>该方法不依赖编辑器，可以在任何环境中使用</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		public static IList<TemplateFoldingRegion> GetFoldingRegions(TemplateDocument document)
		{
			var result = new List<TemplateFoldingRegion>();
			if (document == null) return result;

			string text = document.Text;
			if (string.IsNullOrEmpty(text)) return result;

			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptBlock
					&& region.Type != TemplateRegionType.Expression
					&& region.Type != TemplateRegionType.Comment)
				{
					continue;
				}

				// 未闭合的脚本块不能折叠
				if (region.End <= region.ContentEnd) continue;

				// 只有跨多行的脚本块才折叠
				int lineCount = CountLines(text, region.Start, region.End);
				if (lineCount < 2) continue;

				string collapsedForm = GetCollapsedForm(text, region);
				string hintForm = GetHintForm(region, lineCount);
				result.Add(new TemplateFoldingRegion(region.Start, region.Length, collapsedForm, hintForm));
			}

			// 脚本区域内部的注释与代码块也可以折叠
			AddScriptFoldingRegions(result, text, document);
			// @lang 与 @end 配对，中间的内容可以折叠
			AddLangFoldingRegions(result, text, document);
			return result;
		}

		/// <summary>
		/// <para>添加 @lang ... @end 的折叠区域</para>
		/// <para>@lang 与之后的 @end 配对，两者之间的内容可以折叠；</para>
		/// <para>折叠后显示的内容中带上脚本语言（例如 @lang js ... @end）</para>
		/// </summary>
		private static void AddLangFoldingRegions(List<TemplateFoldingRegion> result, string text, TemplateDocument document)
		{
			var pending = new Stack<ScriptKeywordOccurrence>();
			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptLine && region.Type != TemplateRegionType.ScriptBlock) continue;
				foreach (var keyword in TemplateScriptKeyword.FindAll(document, region))
				{
					if (string.Equals(keyword.Name, "@lang", StringComparison.Ordinal))
					{
						pending.Push(keyword);
						continue;
					}
					if (!string.Equals(keyword.Name, "@end", StringComparison.Ordinal)) continue;
					if (pending.Count == 0) continue;

					ScriptKeywordOccurrence start = pending.Pop();
					// @lang 之后填写的脚本语言（例如 js）
					string language = GetLanguage(text, start);
					// 区域从 @lang 开始（不包含行首的缩进），折叠后缩进保持不变
					int regionStart = start.Start;
					int regionEnd = GetLineEnd(text, keyword.Start + keyword.Length);
					int lines = CountLines(text, regionStart, regionEnd);
					// 单行时没有可折叠的内容
					if (lines < 2) continue;
					string collapsedForm = "@lang" + (language.Length > 0 ? " " + language : "") + " ... @end";
					string hintForm = "脚本语言" + (language.Length > 0 ? "（" + language + "）" : "")
						+ "（" + lines + " 行）";
					result.Add(new TemplateFoldingRegion(regionStart, regionEnd - regionStart,
						collapsedForm, hintForm));
				}
			}
		}

		/// <summary>
		/// <para>获取 @lang 之后填写的脚本语言</para>
		/// <para>例如 "@lang js" 中的 js；没有填写语言时返回空字符串</para>
		/// </summary>
		private static string GetLanguage(string text, ScriptKeywordOccurrence keyword)
		{
			int start = keyword.Start + keyword.Length;
			if (start > text.Length) return string.Empty;
			int end = GetLineEnd(text, start);
			string language = text.Substring(start, end - start).Trim();
			if (language.Length == 0) return string.Empty;
			// 只取第一个单词（语言名），后面的内容（注释等）不显示
			int space = language.IndexOfAny(new[] { ' ', '\t' });
			if (space > 0) language = language.Substring(0, space);
			// 后面是注释时没有语言
			if (language.StartsWith("//", StringComparison.Ordinal)
				|| language.StartsWith("/*", StringComparison.Ordinal))
			{
				return string.Empty;
			}
			return language;
		}

		/// <summary>
		/// <para>查找指定位置所在行的行尾（不包含换行符）</para>
		/// </summary>
		private static int GetLineEnd(string text, int position)
		{
			if (position < 0) position = 0;
			int i = position;
			while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
			return i;
		}

		/// <summary>
		/// <para>是否是代码区域（脚本块、脚本行、脚本文件）</para>
		/// <para>模板普通文本中的括号不是代码，不产生折叠区域</para>
		/// </summary>
		private static bool IsCodeRegion(TemplateRegion region)
		{
			return region.Type == TemplateRegionType.ScriptBlock
				|| region.Type == TemplateRegionType.ScriptLine;
		}

		/// <summary>
		/// <para>添加脚本区域内部的折叠区域</para>
		/// <para>跨多行的 /* ... */ 注释与 { ... } 代码块可以折叠；</para>
		/// <para>脚本行中的 { 与后面脚本行中的 } 配对时（与括号高亮一致），中间跨多行也可以折叠</para>
		/// </summary>
		private static void AddScriptFoldingRegions(List<TemplateFoldingRegion> result, string text, TemplateDocument document)
		{
			// 括号在脚本区域之间是配对的（与括号高亮一致），因此栈在整个文档中共享
			var braces = new Stack<int>();
			foreach (var region in document.Regions)
			{
				if (!IsCodeRegion(region)) continue;

				int start = region.ContentStart;
				int end = region.ContentEnd;
				if (end > text.Length) end = text.Length;
				if (end <= start) continue;

				int i = start;
				while (i < end)
				{
					char c = text[i];
					if (c == '"' || c == '\'')
					{
						// 字符串中的括号与注释标记没有意义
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
						// 块注释：跨多行时可以折叠
						int commentStart = i;
						i += 2;
						while (i + 1 < end && !(text[i] == '*' && text[i + 1] == '/')) i++;
						i = Math.Min(end, i + 2);
						int commentEnd = i;
						int commentLines = CountLines(text, commentStart, commentEnd);
						if (commentLines >= 2)
						{
							result.Add(new TemplateFoldingRegion(commentStart, commentEnd - commentStart,
								"/* ... */", "注释（" + commentLines + " 行）"));
						}
						continue;
					}
					if (c == '{')
					{
						braces.Push(i);
						i++;
						continue;
					}
					if (c == '}')
					{
						if (braces.Count > 0)
						{
							int open = braces.Pop();
							int blockLines = CountLines(text, open, i + 1);
							if (blockLines >= 2)
							{
								result.Add(new TemplateFoldingRegion(open, i + 1 - open,
									"{ ... }", "代码块（" + blockLines + " 行）"));
							}
						}
						i++;
						continue;
					}
					i++;
				}
			}
		}

		/// <summary>
		/// <para>跳过字符串字面量，返回字符串结束后的位置</para>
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

		/// <summary>
		/// <para>折叠后显示的内容</para>
		/// <para>例如 "@{ ... }"、"${ ... }"</para>
		/// </summary>
		private static string GetCollapsedForm(string text, TemplateRegion region)
		{
			if (region.Type == TemplateRegionType.Expression) return "${ ... }";
			if (region.Type == TemplateRegionType.Comment) return "@* ... *@";
			// 脚本块：@{ ... } 或 @( ... )
			if (region.Start + 1 < text.Length)
			{
				char open = text[region.Start + 1];
				if (open == '(') return "@( ... )";
			}
			return "@{ ... }";
		}

		/// <summary>
		/// <para>折叠标记的提示内容</para>
		/// <para>例如 "脚本块（3 行）"</para>
		/// </summary>
		private static string GetHintForm(TemplateRegion region, int lineCount)
		{
			string name;
			switch (region.Type)
			{
				case TemplateRegionType.Expression: name = "表达式"; break;
				case TemplateRegionType.Comment: name = "注释块"; break;
				default: name = "脚本块"; break;
			}
			return name + "（" + lineCount + " 行）";
		}

		/// <summary>
		/// <para>统计一段文本占用的行数</para>
		/// <para>文本中包含换行符时行数大于 1</para>
		/// </summary>
		private static int CountLines(string text, int start, int end)
		{
			if (text == null) return 1;
			if (end > text.Length) end = text.Length;
			int lines = 1;
			for (int i = start; i < end; i++)
			{
				if (text[i] == '\n') lines++;
			}
			return lines;
		}
	}
}
