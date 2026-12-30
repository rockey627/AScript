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

			TemplateRegion first = document.FindRegion(s);
			TemplateRegion last = document.FindRegion(e - 1);
			if (first == null || last == null) return result;

			if (first.IsScript && last.IsScript)
			{
				// 脚本块内：逐行加 //
				var lines = new List<TemplateCommentLine>();
				foreach (TemplateRegion region in document.Regions)
				{
					if (!region.IsScript) continue;
					if (region.Start >= e || region.End <= s) continue;
					CollectLines(text, region, s, e, lines);
				}
				AddLineEdits(text, lines, true, result);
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

			TemplateRegion first = document.FindRegion(s);
			TemplateRegion last = document.FindRegion(e - 1);
			if (first == null || last == null) return result;

			if (first.IsScript && last.IsScript)
			{
				// 脚本块内：逐行去掉 //
				var lines = new List<TemplateCommentLine>();
				foreach (TemplateRegion region in document.Regions)
				{
					if (!region.IsScript) continue;
					if (region.Start >= e || region.End <= s) continue;
					CollectLines(text, region, s, e, lines);
				}
				AddLineEdits(text, lines, false, result);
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
		/// <para>每一行记录物理行的起始位置、行内第一个非空白字符的位置，</para>
		/// <para>以及该行允许的最小缩进（不能插到脚本内容之外）</para>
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
						// 物理行的起始位置，缩进以它为基准
						int lineStart = pos;
						while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;

						lines.Add(new TemplateCommentLine(lineStart, limit, insert,
							Math.Max(0, contentStart - lineStart)));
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
		/// <para>逐行处理脚本区域中的行</para>
		/// <para>加注释时在行首的非空白字符前插入 //，取消注释时去掉行首的 //</para>
		/// <para>多行一起注释时，所有行的注释符都按最小的缩进对齐</para>
		/// </summary>
		private static void AddLineEdits(string text, IList<TemplateCommentLine> lines,
			bool comment, IList<TemplateTextEdit> result)
		{
			if (lines.Count == 0) return;

			if (!comment)
			{
				foreach (TemplateCommentLine line in lines)
				{
					int insert = line.Insert;
					if (text[insert] == '/' && insert + 1 < line.Limit && text[insert + 1] == '/')
					{
						// 只去掉注释符本身，后面的空白保持原样
						result.Add(new TemplateTextEdit(insert, 2, string.Empty));
					}
				}
				return;
			}

			// 多行一起注释时取最小的缩进，所有行的注释符位置保持一致
			int column = int.MaxValue;
			foreach (TemplateCommentLine line in lines)
			{
				int current = line.Insert - line.Start;
				if (current < column) column = current;
			}
			foreach (TemplateCommentLine line in lines)
			{
				result.Add(new TemplateTextEdit(line.Start + Math.Max(column, line.MinColumn), 0, "//"));
			}
		}

		/// <summary>
		/// 参与注释的一行
		/// </summary>
		private sealed class TemplateCommentLine
		{
			/// <summary>
			/// 物理行的起始位置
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
			/// <summary>
			/// 该行允许的最小缩进
			/// </summary>
			public int MinColumn { get; private set; }

			public TemplateCommentLine(int start, int limit, int insert, int minColumn)
			{
				this.Start = start;
				this.Limit = limit;
				this.Insert = insert;
				this.MinColumn = minColumn;
			}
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
