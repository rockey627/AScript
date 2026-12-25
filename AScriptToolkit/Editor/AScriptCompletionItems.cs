using System;
using System.Collections.Immutable;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Core.Imaging;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Adornments;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>补全项的生成</para>
	/// <para>补全源与补全项管理者都要用：</para>
	/// <para>1、补全源在打开补全列表时生成补全项；</para>
	/// <para>2、补全项管理者在列表更新时（继续输入字符）按新的内容重新查询并生成补全项。</para>
	/// </summary>
	internal static class AScriptCompletionItems
	{
		/// <summary>
		/// 补全项说明在属性表中的键
		/// </summary>
		internal const string DescriptionProperty = "AScriptDescription";

		/// <summary>
		/// <para>按补全引擎的计算结果生成补全项</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="result">补全引擎的计算结果</param>
		/// <param name="snapshot">补全项所在版本的文本</param>
		/// <param name="position">查询的位置</param>
		/// <param name="source">补全源（用于取得补全项的说明）</param>
		public static ImmutableArray<CompletionItem> Build(TemplateDocument document,
			TemplateCompletionResult result, ITextSnapshot snapshot, int position, IAsyncCompletionSource source)
		{
			if (result == null || result.Items.Count == 0) return ImmutableArray<CompletionItem>.Empty;

			// 补全项替换的范围：点号补全时只替换正在输入的标识符，不影响点号之前的名称
			SnapshotSpan span = GetApplicableSpan(snapshot, result, position);

			// 委托类型的参数中通常写的是 lambda 表达式，箭头之前不选中任何项：
			// 否则输入 => 时会把补全项上屏，覆盖用户自己写的参数名
			// （箭头之后按正常逻辑处理）
			// 匿名对象的属性名同样是用户自己指定的（new { order }），也不选中任何项
			bool suppressSelection = TemplateCompletionEngine.IsInDelegateArgumentParameter(document, position)
				|| TemplateCompletionEngine.IsInAnonymousInitializerPropertyPosition(document, position);
			int preselectedIndex = TemplateCompletionEngine.GetPreselectedIndex(result, suppressSelection);

			var builder = ImmutableArray.CreateBuilder<CompletionItem>();
			for (int i = 0; i < result.Items.Count; i++)
			{
				var entry = result.Items[i];
				var item = new CompletionItem(
					displayText: entry.DisplayText,
					source: source,
					icon: GetIcon(entry.Kind),
					filters: ImmutableArray<CompletionFilter>.Empty,
					suffix: string.Empty,
					insertText: entry.InsertText,
					sortText: TemplateCompletionEngine.GetSortText(i, entry.DisplayText),
					filterText: entry.FilterText,
					automationText: entry.DisplayText,
					attributeIcons: ImmutableArray<ImageElement>.Empty,
					commitCharacters: ImmutableArray<char>.Empty,
					applicableToSpan: span,
					isCommittedAsSnippet: false,
					isPreselected: i == preselectedIndex);
				item.Properties.AddProperty(DescriptionProperty, entry.Description);
				builder.Add(item);
			}
			return builder.ToImmutable();
		}

		/// <summary>
		/// <para>补全项所替换的范围</para>
		/// <para>优先使用补全引擎计算出的范围（点号补全时范围为空，成员名插入到点号之后）</para>
		/// </summary>
		/// <param name="snapshot">补全项所在版本的文本</param>
		/// <param name="result">补全引擎的计算结果</param>
		/// <param name="position">查询的位置</param>
		public static SnapshotSpan GetApplicableSpan(ITextSnapshot snapshot, TemplateCompletionResult result,
			int position)
		{
			string text = snapshot.GetText();
			int start = result.ApplicableStart;
			int length = result.ApplicableLength;
			if (start < 0 || start > text.Length) return GetWordSpan(snapshot, position);
			if (start + length > text.Length) length = text.Length - start;
			if (length < 0) length = 0;
			return new SnapshotSpan(snapshot, start, length);
		}

		/// <summary>
		/// 光标处标识符的范围
		/// </summary>
		private static SnapshotSpan GetWordSpan(ITextSnapshot snapshot, int position)
		{
			string text = snapshot.GetText();
			if (position < 0) position = 0;
			if (position > text.Length) position = text.Length;
			int start = position;
			while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
			int end = position;
			while (end < text.Length && IsIdentifierChar(text[end])) end++;
			return new SnapshotSpan(snapshot, start, end - start);
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		/// <summary>
		/// 补全项的图标
		/// </summary>
		public static ImageElement GetIcon(TemplateCompletionKind kind)
		{
			ImageMoniker moniker;
			switch (kind)
			{
				case TemplateCompletionKind.Keyword: moniker = KnownMonikers.Constant; break;
				case TemplateCompletionKind.Type: moniker = KnownMonikers.Class; break;
				// 命名空间使用与 C# 补全提示中相同的图标
				case TemplateCompletionKind.Namespace: moniker = KnownMonikers.Namespace; break;
				case TemplateCompletionKind.Method: moniker = KnownMonikers.Method; break;
				case TemplateCompletionKind.ExtensionMethod: moniker = KnownMonikers.ExtensionMethod; break;
				case TemplateCompletionKind.Property: moniker = KnownMonikers.Property; break;
				case TemplateCompletionKind.Variable: moniker = KnownMonikers.LocalVariable; break;
				default: moniker = KnownMonikers.Field; break;
			}
			return new ImageElement(moniker.ToImageId(), moniker.ToString());
		}
	}
}
