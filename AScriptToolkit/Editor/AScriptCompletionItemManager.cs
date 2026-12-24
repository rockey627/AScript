using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>AScript 模板的补全项管理者</para>
	/// <para>由补全列表自己过滤补全项，并明确选中第一项</para>
	/// </summary>
	[Export(typeof(IAsyncCompletionItemManagerProvider))]
	[Name("AScriptTemplateCompletionItemManagerProvider")]
	[ContentType(AScriptContentTypes.Template)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptTemplateCompletionItemManagerProvider : IAsyncCompletionItemManagerProvider
	{
		public IAsyncCompletionItemManager GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(
				() => new AScriptCompletionItemManager(textView));
		}
	}

	/// <summary>
	/// <para>AScript 脚本文件（.as）的补全项管理者</para>
	/// <para>行为与模板中的脚本块一致</para>
	/// </summary>
	[Export(typeof(IAsyncCompletionItemManagerProvider))]
	[Name("AScriptScriptCompletionItemManagerProvider")]
	[ContentType(AScriptContentTypes.Script)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptScriptCompletionItemManagerProvider : IAsyncCompletionItemManagerProvider
	{
		public IAsyncCompletionItemManager GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(
				() => new AScriptCompletionItemManager(textView));
		}
	}

	/// <summary>
	/// <para>补全项的管理者</para>
	/// <para>编辑器默认的补全项管理者在过滤之后会按匹配程度选中某一项，</para>
	/// <para>补全列表的滚动位置会停留在上一次的状态</para>
	/// <para>（输入 t、删除、再输入 t 时，滚动条停在下面而不是回到第一条记录），</para>
	/// <para>这里由补全列表自己过滤补全项，并明确选中第一项，</para>
	/// <para>这样列表每次都从第一条记录开始显示</para>
	/// </summary>
	internal sealed class AScriptCompletionItemManager : IAsyncCompletionItemManager
	{
		/// <summary>
		/// 当前的文本视图（用于取得光标的位置）
		/// </summary>
		private readonly ITextView _textView;

		public AScriptCompletionItemManager(ITextView textView)
		{
			this._textView = textView;
		}

		/// <summary>
		/// <para>补全项的顺序</para>
		/// <para>补全源已经按匹配程度排好了序，这里保持不变</para>
		/// </summary>
		public Task<ImmutableArray<CompletionItem>> SortCompletionListAsync(IAsyncCompletionSession session,
			AsyncCompletionSessionInitialDataSnapshot data, CancellationToken token)
		{
			ImmutableArray<CompletionItem> items = data != null
				? data.InitialList
				: ImmutableArray<CompletionItem>.Empty;
			return Task.FromResult(items);
		}

		/// <summary>
		/// <para>按正在输入的内容过滤补全项，并选中第一项</para>
		/// <para>选中第一项时列表会滚动到第一条记录处</para>
		/// </summary>
		public Task<FilteredCompletionModel> UpdateCompletionListAsync(IAsyncCompletionSession session,
			AsyncCompletionSessionDataSnapshot data, CancellationToken token)
		{
			ImmutableArray<CompletionFilterWithState> filters = data != null
				? data.SelectedFilters
				: ImmutableArray<CompletionFilterWithState>.Empty;

			// 重新查询补全内容：
			// 编辑器在继续输入时只过滤已经显示的列表，不会重新查询补全源，
			// 列表的顺序会停留在上一个前缀上（例如输入 tem 时 Template 排在 System 后面），
			// 补全列表也只能先关闭再重新打开（会闪烁）
			int position = GetQueryPosition(data);
			ImmutableArray<CompletionItem> items = GetCurrentItems(data, position);
			if (items.Length == 0)
			{
				return Task.FromResult(new FilteredCompletionModel(
					ImmutableArray<CompletionItemWithHighlight>.Empty, 0, filters,
					UpdateSelectionHint.Selected, false, null));
			}

			string prefix = GetTypedPrefix(data, items, position);
			var builder = ImmutableArray.CreateBuilder<CompletionItemWithHighlight>();
			// 补全源给出的默认选中项（在过滤后的列表中的序号）
			int preselectedIndex = -1;
			for (int i = 0; i < items.Length; i++)
			{
				CompletionItem item = items[i];
				if (!IsMatch(item, prefix)) continue;
				if (item.IsPreselected && preselectedIndex < 0) preselectedIndex = builder.Count;
				builder.Add(new CompletionItemWithHighlight(item));
			}

			if (builder.Count == 0)
			{
				// 没有与正在输入的内容匹配的补全项：交给编辑器处理（关闭补全列表）
				return Task.FromResult(new FilteredCompletionModel(
					ImmutableArray<CompletionItemWithHighlight>.Empty, 0, filters,
					UpdateSelectionHint.SoftSelected, false, null));
			}

			// 选中第一项：列表的滚动条才会回到第一条记录处
			int selectedIndex = preselectedIndex >= 0 ? preselectedIndex : 0;
			// 没有默认选中项时（委托类型的参数中）用软选中，输入空格时不会上屏
			UpdateSelectionHint hint = preselectedIndex >= 0
				? UpdateSelectionHint.Selected
				: UpdateSelectionHint.SoftSelected;
			return Task.FromResult(new FilteredCompletionModel(builder.ToImmutable(), selectedIndex, filters,
				hint, false, null));
		}

		/// <summary>
		/// <para>按当前的内容重新查询补全项</para>
		/// <para>取不到补全源时用已经显示出来的补全项</para>
		/// </summary>
		/// <param name="data">会话的数据</param>
		/// <param name="position">查询的位置</param>
		private ImmutableArray<CompletionItem> GetCurrentItems(AsyncCompletionSessionDataSnapshot data, int position)
		{
			try
			{
				ITextSnapshot snapshot = data != null ? data.Snapshot : null;
				if (snapshot == null || position < 0) return ImmutableArray<CompletionItem>.Empty;
				string text = snapshot.GetText();
				if (string.IsNullOrEmpty(text)) return ImmutableArray<CompletionItem>.Empty;

				var source = GetCompletionSource();
				if (source == null)
				{
					return data != null ? data.InitialSortedList : ImmutableArray<CompletionItem>.Empty;
				}

				var document = AScriptDocumentParser.Parse(GetTextBuffer(), text);
				if (document == null) return ImmutableArray<CompletionItem>.Empty;

				// 记录当前文档所属的项目，用于补全当前项目的命名空间与类型
				source.UpdateProjectInfo();

				var result = TemplateCompletionEngine.GetCompletions(document, position);
				if (!result.HasMatches) return ImmutableArray<CompletionItem>.Empty;
				return AScriptCompletionItems.Build(document, result, snapshot, position, source);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("重新查询补全内容失败：" + ex.Message);
				return ImmutableArray<CompletionItem>.Empty;
			}
		}

		/// <summary>
		/// <para>查询补全内容的位置</para>
		/// <para>编辑器在文本变化的过程中还没有移动光标，光标位置是旧的，</para>
		/// <para>要按刚输入的字符调整</para>
		/// </summary>
		/// <param name="data">会话的数据</param>
		private int GetQueryPosition(AsyncCompletionSessionDataSnapshot data)
		{
			ITextSnapshot snapshot = data != null ? data.Snapshot : null;
			if (snapshot == null) return -1;
			string text = snapshot.GetText();
			int caret = GetCaretPosition();
			if (caret < 0) return -1;
			if (caret > text.Length) caret = text.Length;

			char triggerChar = '\0';
			bool isDeletion = false;
			ITextSnapshot before = null;
			if (data != null && data.Trigger != null)
			{
				triggerChar = data.Trigger.Character;
				CompletionTriggerReason reason = data.Trigger.Reason;
				isDeletion = reason == CompletionTriggerReason.Backspace
					|| reason == CompletionTriggerReason.Deletion;
				before = data.Trigger.ViewSnapshotBeforeTrigger;
			}

			// 比较变化前后的文本，直接定位刚输入（或刚删除）的字符：
			// 编辑器在文本变化的过程中还没有移动光标，光标的位置不可靠
			string beforeText = before != null ? before.GetText() : null;
			return TemplateCompletionEngine.GetEffectiveCaretByChange(beforeText, text, caret, triggerChar,
				isDeletion);
		}

		/// <summary>
		/// 当前的补全源（用于取得补全项的说明）
		/// </summary>
		private AScriptCompletionSource GetCompletionSource()
		{
			try
			{
				ITextView view = this._textView;
				if (view == null) return null;
				return AScriptCompletionSource.Find(view);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取补全源失败：" + ex.Message);
				return null;
			}
		}

		/// <summary>
		/// 当前视图的文本缓冲区
		/// </summary>
		private ITextBuffer GetTextBuffer()
		{
			ITextView view = this._textView;
			return view != null ? view.TextBuffer : null;
		}

		/// <summary>
		/// <para>补全项是否与正在输入的内容匹配</para>
		/// <para>正在输入的内容只有一个字符时不过滤，与编辑器的行为一致</para>
		/// </summary>
		/// <param name="item">补全项</param>
		/// <param name="prefix">正在输入的内容</param>
		private static bool IsMatch(CompletionItem item, string prefix)
		{
			if (item == null) return false;
			if (string.IsNullOrEmpty(prefix)) return true;
			if (prefix.Length <= 1) return true;
			return TemplateCompletionEngine.IsMatch(GetFilterText(item), prefix);
		}

		/// <summary>
		/// <para>补全项用于过滤的文字</para>
		/// <para>变量的显示文字带有「(局部变量)」这样的前缀，过滤时用名字本身</para>
		/// </summary>
		private static string GetFilterText(CompletionItem item)
		{
			if (item == null) return string.Empty;
			if (!string.IsNullOrEmpty(item.FilterText)) return item.FilterText;
			return item.DisplayText ?? string.Empty;
		}

		/// <summary>
		/// <para>正在输入的内容</para>
		/// <para>取光标之前的标识符（与补全引擎排序时用的内容一致）</para>
		/// </summary>
		private string GetTypedPrefix(AsyncCompletionSessionDataSnapshot data,
			ImmutableArray<CompletionItem> items, int position)
		{
			ITextSnapshot snapshot = data != null ? data.Snapshot : null;
			if (snapshot == null) return string.Empty;
			string text = snapshot.GetText();
			if (position >= 0)
			{
				return TemplateCompletionEngine.GetIdentifierBefore(text, position);
			}

			// 取不到位置时按补全项所替换的范围中的文字
			foreach (CompletionItem item in items)
			{
				SnapshotSpan span = item.ApplicableToSpan;
				if (span.Snapshot == null) continue;
				return span.GetText().Trim();
			}
			return string.Empty;
		}

		/// <summary>
		/// 当前光标的位置
		/// </summary>
		private int GetCaretPosition()
		{
			try
			{
				ITextView view = this._textView;
				if (view == null || view.Caret == null || view.Caret.Position == null) return -1;
				return view.Caret.Position.BufferPosition.Position;
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取光标位置失败：" + ex.Message);
				return -1;
			}
		}
	}
}
