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
			ImmutableArray<CompletionItem> items = data != null
				? data.InitialSortedList
				: ImmutableArray<CompletionItem>.Empty;
			ImmutableArray<CompletionFilterWithState> filters = data != null
				? data.SelectedFilters
				: ImmutableArray<CompletionFilterWithState>.Empty;

			if (items.Length == 0)
			{
				return Task.FromResult(new FilteredCompletionModel(
					ImmutableArray<CompletionItemWithHighlight>.Empty, 0, filters,
					UpdateSelectionHint.Selected, false, null));
			}

			string prefix = GetTypedPrefix(data, items);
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
			ImmutableArray<CompletionItem> items)
		{
			ITextSnapshot snapshot = data != null ? data.Snapshot : null;
			if (snapshot == null) return string.Empty;
			string text = snapshot.GetText();
			int caret = GetCaretPosition();
			if (caret >= 0)
			{
				return TemplateCompletionEngine.GetIdentifierBefore(text, caret);
			}

			// 取不到光标位置时按补全项所替换的范围中的文字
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
