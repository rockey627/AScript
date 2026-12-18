using System;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>模板中的脚本关键字（例如 @lang）</para>
	/// <para>脚本关键字是脚本中的关键字，以 @ 开头；</para>
	/// <para>模板的脚本行本身也以 @ 开头，因此模板中写作 @@lang：第一个 @ 是脚本行的标记，@lang 才是关键字</para>
	/// </summary>
	public static class TemplateScriptKeyword
	{
		/// <summary>
		/// <para>脚本关键字：名称与说明</para>
		/// </summary>
		public static readonly string[][] Keywords = new[]
		{
			new[] { "@lang", "指定脚本语言" },
		};

		/// <summary>
		/// <para>查找脚本文本开头正在输入的关键字</para>
		/// <para>脚本文本以 @ 开头时，用户可能正在输入脚本关键字（例如 @@la）</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域（脚本行、脚本块）</param>
		/// <param name="start">关键字的起始位置（@ 的位置）</param>
		/// <param name="typed">已经输入的关键字内容（例如 @la）</param>
		/// <returns>脚本文本不是以 @ 开头时返回 false</returns>
		public static bool TryGetTyped(TemplateDocument document, TemplateRegion region, out int start, out string typed)
		{
			start = 0;
			typed = null;
			if (document == null || region == null) return false;
			string content = document.GetScriptText(region);
			int i = 0;
			while (i < content.Length && char.IsWhiteSpace(content[i])) i++;
			if (i >= content.Length || content[i] != '@') return false;
			int end = i + 1;
			while (end < content.Length && IsIdentifierChar(content[end])) end++;
			start = region.ContentStart + i;
			typed = content.Substring(i, end - i);
			return true;
		}

		/// <summary>
		/// <para>查找脚本关键字</para>
		/// <para>prefix 为 true 时只要输入的内容是关键字的前缀就算匹配（例如 @la）</para>
		/// </summary>
		/// <param name="typed">已经输入的内容</param>
		/// <param name="name">关键字的名称</param>
		/// <param name="description">关键字的说明</param>
		/// <param name="prefix">是否按前缀匹配</param>
		/// <returns>没有匹配的关键字时返回 false</returns>
		public static bool TryFind(string typed, out string name, out string description, bool prefix)
		{
			name = null;
			description = null;
			if (string.IsNullOrEmpty(typed)) return false;
			foreach (string[] keyword in Keywords)
			{
				if (prefix)
				{
					if (!keyword[0].StartsWith(typed, StringComparison.OrdinalIgnoreCase)) continue;
				}
				else if (!string.Equals(keyword[0], typed, StringComparison.OrdinalIgnoreCase)) continue;
				name = keyword[0];
				description = keyword[1];
				return true;
			}
			return false;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
