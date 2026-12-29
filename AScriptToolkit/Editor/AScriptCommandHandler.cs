using System;
using System.Collections.Generic;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>按模板的规则注释、取消注释</para>
	/// <para>脚本块内的文本每行前加 //，普通文本用 @* *@ 包裹</para>
	/// </summary>
	internal static class AScriptCommandHandler
{
		/// <summary>
		/// <para>注释或取消注释</para>
		/// <para>返回 true 表示命令已经处理，不再由 VS 做默认处理</para>
		/// </summary>
		public static bool ApplyComment(ITextView view, ITextBuffer buffer, bool comment)
		{
			if (view == null || buffer == null) return false;

			string text = buffer.CurrentSnapshot.GetText();
			TemplateDocument document = AScriptDocumentParser.Parse(buffer, text);
			if (document == null) return false;

			int start = 0;
			int length = 0;
			ITextSelection selection = view.Selection;
			if (selection != null && !selection.IsEmpty && selection.SelectedSpans.Count > 0)
			{
				SnapshotSpan span = selection.SelectedSpans[0];
				start = span.Start.Position;
				length = span.Length;
			}
			else if (selection != null)
			{
				start = selection.ActivePoint.Position;
			}

			IList<TemplateTextEdit> edits = comment
				? TemplateComment.Comment(document, start, length)
				: TemplateComment.Uncomment(document, start, length);
			if (edits.Count == 0) return true;

			// 编辑位置都是相对原始文本的偏移量，从后往前应用才不会错位
			var ordered = new List<TemplateTextEdit>(edits);
			ordered.Sort((x, y) => y.Start.CompareTo(x.Start));

			using (ITextEdit edit = buffer.CreateEdit())
			{
				foreach (TemplateTextEdit item in ordered)
				{
					if (item.Length <= 0)
					{
						edit.Insert(item.Start, item.Text);
					}
					else if (item.Text.Length == 0)
					{
						edit.Delete(new Span(item.Start, item.Length));
					}
					else
					{
						edit.Delete(new Span(item.Start, item.Length));
						edit.Insert(item.Start, item.Text);
					}
				}
				edit.Apply();
			}
			return true;
		}
	}
}
