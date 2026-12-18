using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>读取 C# 源码中的 XML 文档注释（/// &lt;summary&gt;…&lt;/summary&gt;）</para>
	/// <para>项目自身的类型与成员在 VS 中往往加载不到程序集，</para>
	/// <para>因此它们的说明只能从源码里的文档注释中读取</para>
	/// </summary>
	public static class SourceDocReader
	{
		/// <summary>
		/// 一段文档注释：注释块的结束位置与其中的 summary
		/// </summary>
		public sealed class DocBlock
		{
			/// <summary>注释块结束的位置（其后可以紧跟成员声明）</summary>
			public int End;

			/// <summary>summary 的文本（没有 summary 时为 null）</summary>
			public string Summary;
		}

		private static readonly Regex _docLineRegex = new Regex(@"///[^\r\n]*", RegexOptions.Compiled);

		/// <summary>
		/// 注释行的标记（行首的 ///），取出注释内容时要去掉
		/// </summary>
		private static readonly Regex _docMarkerRegex = new Regex(@"^[ \t]*///[ \t]?",
			RegexOptions.Multiline | RegexOptions.Compiled);

		/// <summary>
		/// <para>summary 的内容</para>
		/// <para>没有写 &lt;/summary&gt; 时取到注释块的末尾</para>
		/// </summary>
		private static readonly Regex _summaryRegex = new Regex(@"<summary>(.*?)(?:</summary>|\z)",
			RegexOptions.Singleline | RegexOptions.Compiled);

		private static readonly Regex _tagRegex = new Regex(@"<[^>]+>", RegexOptions.Compiled);

		/// <summary>
		/// <para>解析源码中的文档注释块</para>
		/// <para>连续的 /// 行算作同一块注释</para>
		/// </summary>
		/// <param name="code">源码原文</param>
		public static List<DocBlock> Parse(string code)
		{
			var blocks = new List<DocBlock>();
			if (string.IsNullOrEmpty(code)) return blocks;

			var lines = new List<Match>();
			foreach (Match match in _docLineRegex.Matches(code)) lines.Add(match);

			int i = 0;
			while (i < lines.Count)
			{
				int j = i;
				while (j + 1 < lines.Count
					&& IsOnlyWhitespace(code, lines[j].Index + lines[j].Length, lines[j + 1].Index))
				{
					j++;
				}
				int start = lines[i].Index;
				int end = lines[j].Index + lines[j].Length;
				blocks.Add(new DocBlock { End = end, Summary = ExtractSummary(code.Substring(start, end - start)) });
				i = j + 1;
			}
			return blocks;
		}

		/// <summary>
		/// <para>找出紧挨在指定位置之前的文档注释的 summary</para>
		/// <para>注释块与声明之间只能有空白，否则认为没有注释</para>
		/// </summary>
		/// <param name="blocks">文档注释块</param>
		/// <param name="code">源码原文</param>
		/// <param name="index">声明的位置</param>
		public static string FindSummary(List<DocBlock> blocks, string code, int index)
		{
			if (blocks == null || blocks.Count == 0 || code == null) return null;

			string result = null;
			foreach (DocBlock block in blocks)
			{
				if (block.End > index) break;
				if (!IsOnlyWhitespaceOrAttributes(code, block.End, index)) continue;
				result = block.Summary;
			}
			return result;
		}

		/// <summary>
		/// <para>判断两个位置之间是否只有空白与特性（[Attribute]）</para>
		/// <para>文档注释与声明之间常常还隔着特性，此时注释仍然属于后面的声明</para>
		/// </summary>
		private static bool IsOnlyWhitespaceOrAttributes(string code, int start, int end)
		{
			int i = start;
			while (i < end && i < code.Length)
			{
				char c = code[i];
				if (char.IsWhiteSpace(c))
				{
					i++;
					continue;
				}
				if (c == '[')
				{
					int depth = 0;
					while (i < end && i < code.Length)
					{
						if (code[i] == '[') depth++;
						else if (code[i] == ']')
						{
							depth--;
							if (depth == 0)
							{
								i++;
								break;
							}
						}
						i++;
					}
					continue;
				}
				return false;
			}
			return true;
		}

		/// <summary>
		/// 取出文档注释中的 summary 文本（去掉标签、合并空白）
		/// </summary>
		private static string ExtractSummary(string docText)
		{
			// 去掉每行的注释标记，否则多行注释的内容里会带上 ///
			string content = _docMarkerRegex.Replace(docText, string.Empty);

			Match match = _summaryRegex.Match(content);
			if (!match.Success) return null;

			string text = _tagRegex.Replace(match.Groups[1].Value, " ");
			var builder = new StringBuilder();
			bool space = false;
			foreach (char c in text)
			{
				if (char.IsWhiteSpace(c))
				{
					space = true;
					continue;
				}
				if (space && builder.Length > 0) builder.Append(' ');
				space = false;
				builder.Append(c);
			}
			string result = builder.ToString().Trim();
			return result.Length == 0 ? null : result;
		}

		/// <summary>
		/// 判断两个位置之间是否只有空白字符
		/// </summary>
		private static bool IsOnlyWhitespace(string code, int start, int end)
		{
			for (int i = start; i < end && i < code.Length; i++)
			{
				if (!char.IsWhiteSpace(code[i])) return false;
			}
			return true;
		}
	}
}
