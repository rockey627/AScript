using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>文本编辑操作，描述对模板文本的一次插入或删除</para>
	/// <para>位置与长度都以模板文本中的字符偏移量表示</para>
	/// </summary>
	public sealed class TemplateTextEdit
	{
		/// <summary>
		/// 操作的位置
		/// </summary>
		public int Start { get; private set; }
		/// <summary>
		/// 被替换的文本长度，0 表示纯插入
		/// </summary>
		public int Length { get; private set; }
		/// <summary>
		/// 替换成的文本
		/// </summary>
		public string Text { get; private set; }

		public TemplateTextEdit(int start, int length, string text)
		{
			this.Start = start;
			this.Length = length;
			this.Text = text ?? string.Empty;
		}
	}

	/// <summary>
	/// <para>模板文本的注释与取消注释</para>
	/// <para>注释的规则：</para>
	/// <para>- 选区在脚本块（脚本行、表达式）内：给选区涉及的每一行加 // 前缀</para>
	/// <para>- 脚本块的结束符与脚本内容在同一行时：改用 /* *&#47; 包裹脚本内容，结束符留在注释之外</para>
	/// <para>- 单行选区且选中的文本长度小于该行在脚本内容中的长度（两端未选中的空白不算在内）：用 /* *&#47; 只包裹选中的文本</para>
	/// <para>- 没有选中文本时：光标落在脚本内容之内就按脚本处理，否则整行用 @* *@ 包裹</para>
	/// <para>- 选区首尾都在普通文本中：用 @* *@ 包裹选中的文本</para>
	/// <para>- 选区首尾一个在普通文本、一个在脚本块中：忽略</para>
	/// </summary>
	public static class TemplateComment
	{
		/// <summary>
		/// 给选中的文本加注释
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="start">选区起点</param>
		/// <param name="length">选区长度，0 表示没有选中文本（按当前行处理）</param>
		/// <returns>需要执行的编辑操作，不需要改动时返回空集合</returns>
		public static IList<TemplateTextEdit> Comment(TemplateDocument document, int start, int length)
		{
			var result = new List<TemplateTextEdit>();
			if (document == null) return result;

			string text = document.Text;
			int s, e;
			if (!GetRange(text, start, length, out s, out e)) return result;

			// 选区两端的空白不参与判断
			int selStart = SkipLeadingSpace(text, s, e);
			int selEnd = SkipTrailingSpace(text, s, e);
			bool blank = selStart >= selEnd;

			// 选中的文本全是空白符时不插入注释符
			if (blank && length > 0) return result;

			// 没有选中文本时，按光标所在的整行处理：
			// 光标必须落在脚本内容之内，而且这一行是纯粹的脚本行时才按脚本处理，
			// 其余情况（光标落在 @、@{ 这些标记上，或者脚本标记之前还有其他内容）整行按普通文本处理
			if (length == 0)
			{
				if (!IsInScriptContent(document, start)
					|| NeedsTextComment(document, text, start, s, e))
				{
					// 已经在注释块中的文本不再包裹
					if (FindCommentRegion(document, s, e) != null) return result;
					result.Add(new TemplateTextEdit(s, 0, "@*"));
					result.Add(new TemplateTextEdit(e, 0, "*@"));
					return result;
				}
			}

			// 选区从某个区域的起始位置开始，并且包含脚本区域的 @ 标记时，
			// 整段按普通文本处理，@ 标记被注释掉之后脚本区域就不再生效
			if (length > 0 && IsRegionStart(document, s) && ContainsScriptMarker(document, text, s, e))
			{
				// 已经在注释块中的文本不再包裹
				if (FindCommentRegion(document, s, e) != null) return result;
				result.Add(new TemplateTextEdit(s, 0, "@*"));
				result.Add(new TemplateTextEdit(e, 0, "*@"));
				return result;
			}

			TemplateRegion first;
			TemplateRegion last;
			if (length == 0)
			{
				// 没有选中文本时，按光标所在的脚本区域处理
				first = document.FindRegion(start);
				last = first;
			}
			else
			{
				first = document.FindRegion(blank ? s : selStart);
				last = document.FindRegion(blank ? e - 1 : selEnd - 1);
			}
			if (first == null || last == null) return result;

			if (first.IsScript && last.IsScript)
			{
				// 单行选区且选中的不是整行内容：用 /* */ 只包裹选中的文本
				if (!blank && length > 0 && !IsMultiLine(text, s, e))
				{
					TemplateRegion region = document.FindRegion(selStart);
					if (region != null && region.IsScript)
					{
						// 注释标记要落在脚本内容之内，结束符留在注释之外
						int wrapStart = Math.Max(s, region.ContentStart);
						int wrapEnd = Math.Min(e, region.ContentEnd);
						int lineLength = GetLineContentLength(text, region, selStart, e);
						if (wrapEnd > wrapStart && e - s < lineLength)
						{
							result.Add(new TemplateTextEdit(wrapStart, 0, "/*"));
							result.Add(new TemplateTextEdit(wrapEnd, 0, "*/"));
							return result;
						}
					}
				}

				// 脚本块内：逐行加 //，结束符所在的行改用 /* */ 包裹
				IList<TemplateCommentBlock> blocks = CollectBlocks(text, document, s, e);
				AddLineEdits(text, blocks, true, result);
				return result;
			}

			if (first.Type == TemplateRegionType.Text && last.Type == TemplateRegionType.Text)
			{
				// 已经在注释块中的文本不再包裹
				if (FindCommentRegion(document, s, e) != null) return result;
				result.Add(new TemplateTextEdit(s, 0, "@*"));
				result.Add(new TemplateTextEdit(e, 0, "*@"));
			}
			return result;
		}

		/// <summary>
		/// 取消选中文本的注释
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="start">选区起点</param>
		/// <param name="length">选区长度，0 表示没有选中文本（按当前行处理）</param>
		/// <returns>需要执行的编辑操作，不需要改动时返回空集合</returns>
		public static IList<TemplateTextEdit> Uncomment(TemplateDocument document, int start, int length)
		{
			var result = new List<TemplateTextEdit>();
			if (document == null) return result;

			string text = document.Text;
			int s, e;
			if (!GetRange(text, start, length, out s, out e)) return result;

			// 选区两端的空白不参与判断
			int selStart = SkipLeadingSpace(text, s, e);
			int selEnd = SkipTrailingSpace(text, s, e);
			bool blank = selStart >= selEnd;

			TemplateRegion first = document.FindRegion(blank ? s : selStart);
			TemplateRegion last = document.FindRegion(blank ? e - 1 : selEnd - 1);
			if (first == null || last == null) return result;

			if (first.IsScript && last.IsScript)
			{
				// 脚本块内：逐行去掉 //，或去掉 /* */
				IList<TemplateCommentBlock> blocks = CollectBlocks(text, document, s, e);
				AddLineEdits(text, blocks, false, result);
				return result;
			}

			// 普通文本：去掉注释块标记 @* 与 *@
			TemplateRegion comment = FindCommentRegion(document, s, e);
			if (comment != null)
			{
				result.Add(new TemplateTextEdit(comment.Start, 2, string.Empty));
				result.Add(new TemplateTextEdit(comment.ContentEnd, 2, string.Empty));
			}
			return result;
		}

		/// <summary>
		/// <para>收集脚本区域中与选区有交集的行</para>
		/// <para>每一行记录该行脚本内容的起始位置、行内第一个非空白字符的位置，</para>
		/// <para>以及该行内容的结束位置</para>
		/// </summary>
		private static void CollectLines(string text, TemplateRegion region, int s, int e,
			IList<TemplateCommentLine> lines)
		{
			int contentStart = Math.Max(0, Math.Min(region.ContentStart, text.Length));
			int contentEnd = Math.Max(contentStart, Math.Min(region.ContentEnd, text.Length));

			int pos = contentStart;
			while (pos < contentEnd)
			{
				int lineEnd = pos;
				while (lineEnd < text.Length && text[lineEnd] != '\n' && text[lineEnd] != '\r') lineEnd++;
				int limit = Math.Min(lineEnd, contentEnd);

				// 这一行与选区有交集，并且这一行有脚本内容
				if (limit > pos && limit > s && pos < e)
				{
					int insert = -1;
					for (int i = pos; i < limit; i++)
					{
						char c = text[i];
						if (c == ' ' || c == '\t') continue;
						insert = i;
						break;
					}
					if (insert >= 0)
					{
						// 这一行脚本内容的起始位置，缩进以它为基准
						lines.Add(new TemplateCommentLine(pos, limit, insert));
					}
				}

				int next = lineEnd;
				if (next < text.Length && text[next] == '\r') next++;
				if (next < text.Length && text[next] == '\n') next++;
				if (next <= pos) break;
				pos = next;
			}
		}

		/// <summary>
		/// <para>收集与选区有交集的脚本区域，以及每个区域中需要处理的行</para>
		/// </summary>
		private static IList<TemplateCommentBlock> CollectBlocks(string text, TemplateDocument document,
			int s, int e)
		{
			var blocks = new List<TemplateCommentBlock>();
			foreach (TemplateRegion region in document.Regions)
			{
				if (!region.IsScript) continue;
				if (region.Start >= e || region.End <= s) continue;
				var lines = new List<TemplateCommentLine>();
				CollectLines(text, region, s, e, lines);
				if (lines.Count > 0) blocks.Add(new TemplateCommentBlock(region, lines));
			}
			return blocks;
		}

		/// <summary>
		/// <para>逐行处理脚本区域中的行</para>
		/// <para>加注释时在行首的非空白字符前插入 //，取消注释时去掉行首的 //</para>
		/// <para>多行一起注释时，所有行的注释符都按最小的缩进对齐</para>
		/// <para>脚本块的结束符与脚本内容在同一行时，改用 /* */ 包裹脚本内容，
		/// 结束符留在注释之外，避免结束符被一起注释掉</para>
		/// </summary>
		private static void AddLineEdits(string text, IList<TemplateCommentBlock> blocks,
			bool comment, IList<TemplateTextEdit> result)
		{
			if (blocks.Count == 0) return;

			if (!comment)
			{
				foreach (TemplateCommentBlock block in blocks)
				{
					// 优先去掉 /* */ 包裹
					if (RemoveBlockComment(text, block, result)) continue;
					foreach (TemplateCommentLine line in block.Lines)
					{
						int insert = line.Insert;
						if (text[insert] == '/' && insert + 1 < line.Limit && text[insert + 1] == '/')
						{
							// 只去掉注释符本身，后面的空白保持原样
							result.Add(new TemplateTextEdit(insert, 2, string.Empty));
						}
					}
				}
				return;
			}

			var lines = new List<TemplateCommentLine>();
			foreach (TemplateCommentBlock block in blocks)
			{
				if (NeedsBlockComment(text, block))
				{
					// 用 /* */ 包裹脚本内容，结束符留在注释之外
					result.Add(new TemplateTextEdit(block.Lines[0].Insert, 0, "/*"));
					result.Add(new TemplateTextEdit(block.Region.ContentEnd, 0, "*/"));
					continue;
				}
				lines.AddRange(block.Lines);
			}

			// 多行一起注释时取最小的缩进列，所有行的注释符位置保持一致
			int column = int.MaxValue;
			foreach (TemplateCommentLine line in lines)
			{
				int current = GetColumn(text, line.Start, line.Insert);
				if (current < column) column = current;
			}
			foreach (TemplateCommentLine line in lines)
			{
				result.Add(new TemplateTextEdit(FindAlignedPosition(text, line.Start, line.Insert, column), 0, "//"));
			}
		}

		/// <summary>
		/// 制表符的宽度
		/// </summary>
		private const int TabSize = 4;

		/// <summary>
		/// <para>计算某个位置相对于行首的列号</para>
		/// <para>制表符会跳到下一个制表位</para>
		/// </summary>
		private static int GetColumn(string text, int start, int offset)
		{
			int column = 0;
			for (int i = start; i < offset; i++)
			{
				column = NextColumn(column, text[i]);
			}
			return column;
		}

		/// <summary>
		/// <para>找出该行中列号等于目标列的位置</para>
		/// <para>缩进中如果没有这一列（例如缩进用的是制表符），就保持该行原有的位置</para>
		/// </summary>
		private static int FindAlignedPosition(string text, int start, int insert, int column)
		{
			int current = 0;
			for (int i = start; i <= insert; i++)
			{
				if (current == column) return i;
				if (i == insert) break;
				current = NextColumn(current, text[i]);
			}
			return insert;
		}

		/// <summary>
		/// 下一个字符所在的列号
		/// </summary>
		private static int NextColumn(int column, char c)
		{
			if (c == '\t') return (column / TabSize + 1) * TabSize;
			return column + 1;
		}

		/// <summary>
		/// <para>是否需要用 /* */ 包裹</para>
		/// <para>脚本块的结束符与脚本内容在同一行时，行首的 // 会把结束符也注释掉，
		/// 这时改用 /* */ 包裹，结束符留在注释之外</para>
		/// </summary>
		private static bool NeedsBlockComment(string text, TemplateCommentBlock block)
		{
			char close = GetCloseChar(block.Region);
			if (close == '\0') return false;

			int contentEnd = block.Region.ContentEnd;
			if (contentEnd >= text.Length || text[contentEnd] != close) return false;

			foreach (TemplateCommentLine line in block.Lines)
			{
				// 这一行的内容一直延伸到结束符之前
				if (line.Limit == contentEnd) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>去掉 /* */ 包裹</para>
		/// <para>在脚本内容中查找成对的 /* 与 */，找到就一起去掉，
		/// 找不到就交给逐行去掉 // 的逻辑</para>
		/// </summary>
		private static bool RemoveBlockComment(string text, TemplateCommentBlock block,
			IList<TemplateTextEdit> result)
		{
			int contentStart = Math.Max(0, block.Region.ContentStart);
			int contentEnd = Math.Min(block.Region.ContentEnd, text.Length);
			if (contentEnd - contentStart < 4) return false;

			int open = text.IndexOf("/*", contentStart, contentEnd - contentStart);
			if (open < 0) return false;

			int close = text.IndexOf("*/", open + 2, contentEnd - open - 2);
			if (close < 0) return false;

			result.Add(new TemplateTextEdit(open, 2, string.Empty));
			result.Add(new TemplateTextEdit(close, 2, string.Empty));
			return true;
		}

		/// <summary>
		/// <para>脚本区域的结束符</para>
		/// <para>脚本块的结束符是 } 或 )，表达式的结束符是 }，脚本行没有结束符</para>
		/// </summary>
		private static char GetCloseChar(TemplateRegion region)
		{
			if (region.Type == TemplateRegionType.Expression) return '}';
			if (region.Type == TemplateRegionType.ScriptBlock) return region.BlockEnd;
			return '\0';
		}

		/// <summary>
		/// <para>参与注释的一组行，同属于一个脚本区域</para>
		/// </summary>
		private sealed class TemplateCommentBlock
		{
			/// <summary>
			/// 脚本区域
			/// </summary>
			public TemplateRegion Region { get; private set; }
			/// <summary>
			/// 需要处理的行
			/// </summary>
			public List<TemplateCommentLine> Lines { get; private set; }

			public TemplateCommentBlock(TemplateRegion region, List<TemplateCommentLine> lines)
			{
				this.Region = region;
				this.Lines = lines;
			}
		}

		/// <summary>
		/// 参与注释的一行
		/// </summary>
		private sealed class TemplateCommentLine
		{
			/// <summary>
			/// 该行脚本内容的起始位置
			/// </summary>
			public int Start { get; private set; }
			/// <summary>
			/// 行内容的结束位置（不包含）
			/// </summary>
			public int Limit { get; private set; }
			/// <summary>
			/// 行内第一个非空白字符的位置
			/// </summary>
			public int Insert { get; private set; }

			public TemplateCommentLine(int start, int limit, int insert)
			{
				this.Start = start;
				this.Limit = limit;
				this.Insert = insert;
			}
		}

		/// <summary>
		/// <para>选区中是否包含脚本区域的 @ 标记</para>
		/// <para>包含 @ 标记的选区不能按脚本处理，@ 被注释掉之后脚本区域就不再生效</para>
		/// </summary>
		private static bool ContainsScriptMarker(TemplateDocument document, string text, int s, int e)
		{
			// 脚本文件整个文档都是脚本，没有模板标记
			if (document.IsScript) return false;

			foreach (TemplateRegion region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptLine && region.Type != TemplateRegionType.ScriptBlock) continue;
				if (region.Start < s || region.Start >= e) continue;
				if (region.Start < text.Length && text[region.Start] == '@') return true;
			}
			return false;
		}

		/// <summary>
		/// <para>指定位置是否是某个区域的起始位置</para>
		/// <para>选区从区域的起始位置开始时，选区与区域的结构是对齐的</para>
		/// </summary>
		private static bool IsRegionStart(TemplateDocument document, int offset)
		{
			foreach (TemplateRegion region in document.Regions)
			{
				if (region.Start == offset) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>光标所在行是否需要按普通文本处理</para>
		/// <para>脚本标记之前还有其他内容、而且脚本区域没有跨行时，</para>
		/// <para>这一行不能单独作为脚本处理，只能整行按普通文本注释</para>
		/// </summary>
		private static bool NeedsTextComment(TemplateDocument document, string text, int caret,
			int lineStart, int lineEnd)
		{
			// 脚本文件整个文档都是脚本
			if (document.IsScript) return false;

			TemplateRegion region = document.FindRegion(caret);
			if (region == null || !region.IsScript) return false;

			// 脚本区域跨行时，光标所在行只是脚本区域的一部分，仍按脚本处理
			if (region.Start < lineStart || region.End > lineEnd) return false;

			// 脚本标记之前还有其他内容时，这一行不能单独作为脚本处理
			int first = lineStart;
			while (first < lineEnd && IsSpace(text[first])) first++;
			return region.Start != first;
		}

		/// <summary>
		/// <para>指定位置是否落在脚本内容之内</para>
		/// <para>落在 @、@{、} 这些标记上时不算在脚本内容之内</para>
		/// </summary>
		private static bool IsInScriptContent(TemplateDocument document, int offset)
		{
			TemplateRegion region = document.FindRegion(offset);
			if (region == null || !region.IsScript) return false;
			if (offset < region.ContentStart) return false;

			// 脚本块与表达式的结束符所在位置不算脚本内容
			char close = GetCloseChar(region);
			if (close != '\0' && offset == region.ContentEnd
				&& offset < document.Text.Length && document.Text[offset] == close) return false;

			return offset <= region.ContentEnd;
		}

		/// <summary>
		/// 查找包含选区的注释块（@*...*@）
		/// </summary>
		private static TemplateRegion FindCommentRegion(TemplateDocument document, int s, int e)
		{
			foreach (TemplateRegion region in document.Regions)
			{
				if (region.Type != TemplateRegionType.Comment) continue;
				if (region.Start <= s && e <= region.End) return region;
			}
			return null;
		}

		/// <summary>
		/// <para>跳过选区开头的空白，返回第一个非空白字符的位置</para>
		/// </summary>
		private static int SkipLeadingSpace(string text, int start, int end)
		{
			int i = start;
			while (i < end && IsSpace(text[i])) i++;
			return i;
		}

		/// <summary>
		/// <para>跳过选区末尾的空白，返回最后一个非空白字符之后的位置</para>
		/// </summary>
		private static int SkipTrailingSpace(string text, int start, int end)
		{
			int i = end;
			while (i > start && IsSpace(text[i - 1])) i--;
			return i;
		}

		/// <summary>
		/// 是否为空白字符
		/// </summary>
		private static bool IsSpace(char c)
		{
			return c == ' ' || c == '\t' || c == '\r' || c == '\n';
		}

		/// <summary>
		/// 范围是否跨了行
		/// </summary>
		private static bool IsMultiLine(string text, int start, int end)
		{
			for (int i = start; i < end; i++)
			{
				if (text[i] == '\n' || text[i] == '\r') return true;
			}
			return false;
		}

		/// <summary>
		/// <para>当前行在脚本内容中的文本长度</para>
		/// <para>行两端没有被选中的空白不计入长度，用来判断选中的文本是不是整行的内容</para>
		/// </summary>
		private static int GetLineContentLength(string text, TemplateRegion region, int selStart, int selEnd)
		{
			int contentStart = Math.Max(0, region.ContentStart);
			int contentEnd = Math.Min(region.ContentEnd, text.Length);
			if (contentEnd <= contentStart) return 0;

			int lineStart = selStart;
			while (lineStart > contentStart && text[lineStart - 1] != '\n') lineStart--;
			int lineEnd = selStart;
			while (lineEnd < contentEnd && text[lineEnd] != '\n' && text[lineEnd] != '\r') lineEnd++;
			if (lineStart < contentStart) lineStart = contentStart;
			if (lineEnd > contentEnd) lineEnd = contentEnd;

			// 行首未选中的空白不计入长度
			int head = lineStart;
			int headEnd = Math.Min(selStart, lineEnd);
			while (head < headEnd && IsSpace(text[head])) head++;

			// 行尾未选中的空白不计入长度
			int tail = lineEnd;
			int tailStart = Math.Max(selEnd, lineStart);
			while (tail > tailStart && IsSpace(text[tail - 1])) tail--;

			return tail - head;
		}

		/// <summary>
		/// <para>计算实际处理的范围</para>
		/// <para>没有选中文本时取光标所在的整行</para>
		/// </summary>
		private static bool GetRange(string text, int start, int length, out int s, out int e)
		{
			s = 0;
			e = 0;
			if (text == null) return false;

			int pos = Math.Max(0, Math.Min(start, text.Length));
			int end = Math.Max(pos, Math.Min(pos + Math.Max(0, length), text.Length));
			if (end > pos)
			{
				s = pos;
				e = end;
				return true;
			}

			int lineStart = pos;
			while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;
			int lineEnd = pos;
			while (lineEnd < text.Length && text[lineEnd] != '\n' && text[lineEnd] != '\r') lineEnd++;
			s = lineStart;
			e = lineEnd;
			return e > s;
		}
	}
}
