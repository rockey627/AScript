using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>模板文档，把模板文本切分为若干区域</para>
	/// <para>区域的切分规则与 AScript.Readers.TemplateTokenReader 保持一致：</para>
	/// <para>- @{...}、@(...)：脚本块，块内为脚本</para>
	/// <para>- ${...}：表达式</para>
	/// <para>- @*...*@：注释块</para>
	/// <para>- @ 开头（后面不是 { ( *）：脚本行，到行尾结束</para>
	/// <para>- 其他：静态文本，文本中的 \ 可以转义 \ @ $ 三个字符</para>
	/// </summary>
	public sealed class TemplateDocument
	{
		private readonly List<TemplateRegion> _regions;

		/// <summary>
		/// 模板文本
		/// </summary>
		public string Text { get; private set; }
		/// <summary>
		/// 模板的所有区域
		/// </summary>
		public IReadOnlyList<TemplateRegion> Regions
		{
			get { return this._regions; }
		}

		/// <summary>
		/// <para>是否是脚本文件</para>
		/// <para>脚本文件（.as）整个文档都是脚本，没有模板标记</para>
		/// </summary>
		public bool IsScript { get; private set; }

		private TemplateDocument(string text, List<TemplateRegion> regions, bool isScript)
		{
			this.Text = text;
			this._regions = regions;
			this.IsScript = isScript;
		}

		/// <summary>
		/// 解析模板文本
		/// </summary>
		/// <param name="text"></param>
		/// <returns></returns>
		public static TemplateDocument Parse(string text)
		{
			if (text == null) text = string.Empty;
			return new TemplateDocument(text, Scan(text), false);
		}

		/// <summary>
		/// <para>解析脚本文件的内容</para>
		/// <para>整个文件都是一个脚本区域，脚本内容从文件开头开始，没有开始标记与结束标记</para>
		/// </summary>
		/// <param name="text"></param>
		/// <returns></returns>
		public static TemplateDocument ParseScript(string text)
		{
			if (text == null) text = string.Empty;
			var regions = new List<TemplateRegion>();
			regions.Add(new TemplateRegion(TemplateRegionType.ScriptBlock, 0, text.Length, 0, text.Length));
			return new TemplateDocument(text, regions, true);
		}

		/// <summary>
		/// 查找指定位置所在的区域
		/// </summary>
		/// <param name="offset"></param>
		/// <returns></returns>
		public TemplateRegion FindRegion(int offset)
		{
			if (offset < 0) return null;
			// 脚本文件：整个文档都是脚本区域（光标在文件末尾时也在区域内）
			if (this.IsScript)
			{
				return offset <= this.Text.Length && this._regions.Count > 0 ? this._regions[0] : null;
			}
			foreach (var region in this._regions)
			{
				if (region.Contains(offset)) return region;
				// 脚本行、指令没有结束符，光标位于行尾时仍属于该区域
				if (region.IsLine && offset == region.End) return region;
				if (region.Start > offset) break;
			}
			return null;
		}

		/// <summary>
		/// 获取区域的文本
		/// </summary>
		/// <param name="region"></param>
		/// <returns></returns>
		public string GetRegionText(TemplateRegion region)
		{
			if (region == null) return string.Empty;
			return this.Text.Substring(region.Start, region.Length);
		}

		/// <summary>
		/// 获取区域中脚本内容的文本
		/// </summary>
		/// <param name="region"></param>
		/// <returns></returns>
		public string GetScriptText(TemplateRegion region)
		{
			if (region == null) return string.Empty;
			int length = Math.Max(0, Math.Min(region.ContentLength, this.Text.Length - region.ContentStart));
			return this.Text.Substring(region.ContentStart, length);
		}

		#region 扫描

		private static List<TemplateRegion> Scan(string text)
		{
			var regions = new List<TemplateRegion>();
			int i = 0;
			int textStart = 0;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '\\')
				{
					// 转义字符，\ 后面紧跟的字符不会被当作模板标记
					i += 2;
					continue;
				}
				if (c == '$' && i + 1 < text.Length && text[i + 1] == '{')
				{
					// 表达式 ${...}
					AddText(regions, text, textStart, i);
					int contentStart = i + 2;
					int closeIndex = FindBlockEnd(text, contentStart, '{', '}');
					int end = closeIndex >= 0 ? closeIndex + 1 : text.Length;
					regions.Add(new TemplateRegion(TemplateRegionType.Expression, i, end - i, contentStart, closeIndex >= 0 ? closeIndex - contentStart : text.Length - contentStart));
					i = end;
					textStart = i;
					continue;
				}
				if (c == '@')
				{
					char next = i + 1 < text.Length ? text[i + 1] : '\0';
					if (next == '{' || next == '(')
					{
						// 脚本块 @{...} 或 @(...)
						AddText(regions, text, textStart, i);
						char open = next;
						char close = next == '{' ? '}' : ')';
						int contentStart = i + 2;
						int closeIndex = FindBlockEnd(text, contentStart, open, close);
						int end = closeIndex >= 0 ? closeIndex + 1 : text.Length;
						regions.Add(new TemplateRegion(TemplateRegionType.ScriptBlock, i, end - i, contentStart, closeIndex >= 0 ? closeIndex - contentStart : text.Length - contentStart, close));
						i = end;
						textStart = i;
						continue;
					}
					if (next == '*')
					{
						// 注释块 @*...*@
						AddText(regions, text, textStart, i);
						int contentStart = i + 2;
						int closeIndex = FindCommentEnd(text, contentStart);
						int end = closeIndex >= 0 ? closeIndex + 2 : text.Length;
						regions.Add(new TemplateRegion(TemplateRegionType.Comment, i, end - i, contentStart, closeIndex >= 0 ? closeIndex - contentStart : text.Length - contentStart));
						i = end;
						textStart = i;
						continue;
					}
					// 脚本行 @...
					AddText(regions, text, textStart, i);
					int lineEnd = i;
					while (lineEnd < text.Length && text[lineEnd] != '\r' && text[lineEnd] != '\n') lineEnd++;
					int contentStart2 = i + 1;
					int contentLength = lineEnd - contentStart2;
					var directive = GetDirective(text, contentStart2, contentLength);
					regions.Add(new TemplateRegion(
						directive == TemplateDirectiveType.None ? TemplateRegionType.ScriptLine : TemplateRegionType.Directive,
						i, lineEnd - i, contentStart2, contentLength, '\0', directive));
					i = lineEnd;
					textStart = i;
					continue;
				}
				i++;
			}
			AddText(regions, text, textStart, text.Length);
			return regions;
		}

		private static void AddText(List<TemplateRegion> regions, string text, int start, int end)
		{
			if (end > start)
			{
				regions.Add(new TemplateRegion(TemplateRegionType.Text, start, end - start, start, end - start));
			}
		}

		/// <summary>
		/// 查找脚本块的结束符位置，返回 -1 表示未闭合
		/// </summary>
		/// <param name="text"></param>
		/// <param name="start">脚本内容的起始位置</param>
		/// <param name="open">开始符</param>
		/// <param name="close">结束符</param>
		/// <returns></returns>
		private static int FindBlockEnd(string text, int start, char open, char close)
		{
			int depth = 1;
			int i = start;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '\'' || c == '"')
				{
					i = SkipString(text, i);
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
				{
					// 单行注释
					i += 2;
					while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
				{
					// 块注释
					i += 2;
					while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
					i = Math.Min(text.Length, i + 2);
					continue;
				}
				if (c == open)
				{
					depth++;
				}
				else if (c == close)
				{
					depth--;
					if (depth <= 0) return i;
				}
				i++;
			}
			return -1;
		}

		/// <summary>
		/// 跳过字符串字面量，返回字符串结束后的位置
		/// </summary>
		private static int SkipString(string text, int start)
		{
			char quote = text[start];
			int i = start + 1;
			while (i < text.Length)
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
			return text.Length;
		}

		/// <summary>
		/// 查找注释块的结束符 *@ 的位置，返回 -1 表示未闭合
		/// </summary>
		private static int FindCommentEnd(string text, int start)
		{
			for (int i = start; i + 1 < text.Length; i++)
			{
				if (text[i] == '*' && text[i + 1] == '@') return i;
			}
			return -1;
		}

		/// <summary>
		/// 判断脚本行的内容是否为模板指令
		/// </summary>
		private static TemplateDirectiveType GetDirective(string text, int start, int length)
		{
			int i = start;
			int end = start + length;
			while (i < end && char.IsWhiteSpace(text[i])) i++;
			if (i >= end) return TemplateDirectiveType.None;
			if (Match(text, i, end, "using")) return TemplateDirectiveType.Using;
			if (Match(text, i, end, "parameter")) return TemplateDirectiveType.Parameter;
			if (Match(text, i, end, "context")) return TemplateDirectiveType.Context;
			return TemplateDirectiveType.None;
		}

		private static bool Match(string text, int start, int end, string word)
		{
			if (start + word.Length > end) return false;
			for (int i = 0; i < word.Length; i++)
			{
				if (text[start + i] != word[i]) return false;
			}
			int next = start + word.Length;
			if (next < end && !char.IsWhiteSpace(text[next])) return false;
			return true;
		}

		#endregion
	}
}
