using System;
using System.Collections.Generic;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Outlining;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>AScript 扩展的命令实现</para>
	/// <para>折叠、展开使用编辑器的折叠管理器，注释、取消注释按模板的规则处理</para>
	/// </summary>
	internal static class AScriptCommandHandler
	{
		/// <summary>
		/// 执行命令
		/// </summary>
		public static void Execute(uint commandId)
		{
			ITextView view = AScriptTextViewTracker.FocusedView;
			if (view == null) return;

			switch (commandId)
			{
				case AScriptCommandIds.FoldAll:
					CollapseAll(view);
					break;
				case AScriptCommandIds.UnfoldAll:
					ExpandAll(view);
					break;
				case AScriptCommandIds.Comment:
					ToggleComment(view, true);
					break;
				case AScriptCommandIds.Uncomment:
					ToggleComment(view, false);
					break;
			}
		}

		/// <summary>
		/// 折叠当前文档中所有可折叠的项
		/// </summary>
		private static void CollapseAll(ITextView view)
		{
			IOutliningManager manager = GetOutliningManager(view);
			if (manager == null) return;
			ITextSnapshot snapshot = view.TextSnapshot;
			manager.CollapseAll(new SnapshotSpan(snapshot, 0, snapshot.Length), c => true);
		}

		/// <summary>
		/// 展开当前文档中所有已折叠的项
		/// </summary>
		private static void ExpandAll(ITextView view)
		{
			IOutliningManager manager = GetOutliningManager(view);
			if (manager == null) return;
			ITextSnapshot snapshot = view.TextSnapshot;
			manager.ExpandAll(new SnapshotSpan(snapshot, 0, snapshot.Length), c => true);
		}

		/// <summary>
		/// <para>注释或取消注释</para>
		/// <para>只有 AScript 的模板文件与脚本文件才按模板的规则处理</para>
		/// </summary>
		private static void ToggleComment(ITextView view, bool comment)
		{
			ITextBuffer buffer = view.TextBuffer;
			if (buffer == null) return;

			string text = buffer.CurrentSnapshot.GetText();
			TemplateDocument document = AScriptDocumentParser.Parse(buffer, text);
			if (document == null) return;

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
			if (edits.Count == 0) return;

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
		}

		/// <summary>
		/// 获取视图的折叠管理器
		/// </summary>
		private static IOutliningManager GetOutliningManager(ITextView view)
		{
			IOutliningManagerService service = AScriptTextViewTracker.OutliningManagerService;
			if (service == null) return null;
			return service.GetOutliningManager(view);
		}
	}
}
