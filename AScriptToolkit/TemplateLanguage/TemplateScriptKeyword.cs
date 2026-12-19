using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>脚本关键字的出现位置</para>
	/// <para>例如 @lang、@end 在模板中的位置</para>
	/// </summary>
	public sealed class ScriptKeywordOccurrence
	{
		/// <summary>起始位置</summary>
		public int Start { get; private set; }
		/// <summary>长度</summary>
		public int Length { get; private set; }
		/// <summary>关键字的名称（例如 @lang）</summary>
		public string Name { get; private set; }
		/// <summary>关键字的说明</summary>
		public string Description { get; private set; }
		/// <summary>关键字的示例</summary>
		public string Example { get; private set; }

		public ScriptKeywordOccurrence(int start, int length, string name, string description, string example)
		{
			this.Start = start;
			this.Length = length;
			this.Name = name;
			this.Description = description;
			this.Example = example;
		}
	}

	/// <summary>
	/// <para>模板中的脚本关键字（例如 @lang、@end）</para>
	/// <para>脚本关键字是脚本中的关键字，以 @ 开头；</para>
	/// <para>模板的脚本行本身也以 @ 开头，因此模板中写作 @@lang：第一个 @ 是脚本行的标记，@lang 才是关键字</para>
	/// <para>关键字出现在脚本区域中每行的行首（前面可以有空白），脚本块的中间同样可以出现</para>
	/// </summary>
	public static class TemplateScriptKeyword
	{
		/// <summary>
		/// <para>脚本关键字：名称、说明、示例</para>
		/// </summary>
		public static readonly string[][] Keywords = new[]
		{
			new[] { "@lang", "指定脚本语言", "@lang csharp;（可选 csharp、js、go、lua）" },
			new[] { "@end", "结束脚本语言", "@end（与 @lang 配对）" },
		};

		/// <summary>
		/// <para>查找光标所在行中正在输入的脚本关键字</para>
		/// <para>脚本文本以 @ 开头时，用户可能正在输入脚本关键字（例如 @@la）；</para>
		/// <para>脚本块中间的行同样可以输入脚本关键字</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域（脚本行、脚本块）</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <param name="start">关键字的起始位置（@ 的位置）</param>
		/// <param name="typed">已经输入的关键字内容（例如 @la）</param>
		/// <returns>光标所在行不是以 @ 开头时返回 false</returns>
		public static bool TryGetTyped(TemplateDocument document, TemplateRegion region, int caret,
			out int start, out string typed)
		{
			start = 0;
			typed = null;
			if (document == null || region == null) return false;
			string content = document.GetScriptText(region);
			if (string.IsNullOrEmpty(content)) return false;

			int offset = caret - region.ContentStart;
			if (offset < 0) offset = 0;
			if (offset > content.Length) offset = content.Length;

			// 光标所在行的行首
			int lineStart = FindLineStart(content, offset);
			int i = lineStart;
			while (i < content.Length && content[i] != '\n' && char.IsWhiteSpace(content[i])) i++;
			if (i >= content.Length || content[i] != '@') return false;
			// 关键字必须在光标之前（或者正好在光标处）
			if (i > offset) return false;

			int end = i + 1;
			while (end < content.Length && IsIdentifierChar(content[end])) end++;
			start = region.ContentStart + i;
			typed = content.Substring(i, end - i);
			return true;
		}

		/// <summary>
		/// <para>查找区域中所有完整的脚本关键字</para>
		/// <para>关键字出现在行首（前面可以有空白），脚本块的中间同样可以出现</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域（脚本行、脚本块）</param>
		public static IList<ScriptKeywordOccurrence> FindAll(TemplateDocument document, TemplateRegion region)
		{
			var result = new List<ScriptKeywordOccurrence>();
			if (document == null || region == null) return result;
			string content = document.GetScriptText(region);
			if (string.IsNullOrEmpty(content)) return result;

			int i = 0;
			while (i < content.Length)
			{
				// 关键字出现在行首
				if (i == 0 || content[i - 1] == '\n')
				{
					int j = i;
					while (j < content.Length && content[j] != '\n' && char.IsWhiteSpace(content[j])) j++;
					if (j < content.Length && content[j] == '@')
					{
						int end = j + 1;
						while (end < content.Length && IsIdentifierChar(content[end])) end++;
						string word = content.Substring(j, end - j);
						if (TryFind(word, out string name, out string description, out string example, false))
						{
							result.Add(new ScriptKeywordOccurrence(region.ContentStart + j, word.Length,
								name, description, example));
						}
						i = end;
						continue;
					}
				}
				i++;
			}
			return result;
		}

		/// <summary>
		/// <para>查找脚本关键字</para>
		/// <para>prefix 为 true 时只要输入的内容是关键字的前缀就算匹配（例如 @la）</para>
		/// </summary>
		/// <param name="typed">已经输入的内容</param>
		/// <param name="name">关键字的名称</param>
		/// <param name="description">关键字的说明</param>
		/// <param name="example">关键字的示例</param>
		/// <param name="prefix">是否按前缀匹配</param>
		/// <returns>没有匹配的关键字时返回 false</returns>
		public static bool TryFind(string typed, out string name, out string description, out string example, bool prefix)
		{
			name = null;
			description = null;
			example = null;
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
				example = keyword[2];
				return true;
			}
			return false;
		}

		/// <summary>
		/// <para>查找脚本关键字</para>
		/// <para>prefix 为 true 时只要输入的内容是关键字的前缀就算匹配（例如 @la）</para>
		/// </summary>
		public static bool TryFind(string typed, out string name, out string description, bool prefix)
		{
			string example;
			return TryFind(typed, out name, out description, out example, prefix);
		}

		/// <summary>
		/// 查找行首的位置
		/// </summary>
		private static int FindLineStart(string content, int offset)
		{
			int i = offset;
			if (i > content.Length) i = content.Length;
			while (i > 0 && content[i - 1] != '\n') i--;
			return i;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
