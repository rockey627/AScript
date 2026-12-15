using System;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Core.Imaging;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Adornments;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// AScript 模板补全源提供者
	/// </summary>
	[Export(typeof(IAsyncCompletionSourceProvider))]
	[Name("AScriptTemplateCompletionSource")]
	[ContentType(AScriptContentTypes.Template)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptCompletionSourceProvider : IAsyncCompletionSourceProvider
	{
		/// <summary>
		/// 文档工厂服务，用于取得当前文档的路径
		/// </summary>
		[Import]
		internal ITextDocumentFactoryService TextDocumentFactoryService { get; set; }

		public IAsyncCompletionSource GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(
				() => new AScriptCompletionSource(textView, this.TextDocumentFactoryService));
		}
	}

	/// <summary>
	/// <para>AScript 模板的补全源</para>
	/// <para>在模板的脚本块（@{}、@()）、脚本行（@...）、表达式（${}）中提供关键字、类型、模板内置对象和局部变量的补全，</para>
	/// <para>模板的普通文本中不提供智能提示</para>
	/// </summary>
	internal sealed class AScriptCompletionSource : IAsyncCompletionSource
	{
		/// <summary>
		/// 补全项说明在属性表中的键
		/// </summary>
		private const string DescriptionProperty = "AScriptDescription";

		private readonly ITextView _textView;
		private readonly ITextDocumentFactoryService _documentFactoryService;

		/// <summary>当前文档的路径（用于判断是否需要重新扫描项目信息）</summary>
		private string _documentPath;

		public AScriptCompletionSource(ITextView textView, ITextDocumentFactoryService documentFactoryService)
		{
			this._textView = textView;
			this._documentFactoryService = documentFactoryService;

			// 打开文档时就开始扫描项目信息，让第一次补全时数据已经就绪
			_ = System.Threading.Tasks.Task.Run(() =>
			{
				try
				{
					UpdateProjectInfo();
					TemplateProjectInfo.WarmUp();
				}
				catch (Exception ex)
				{
					AScriptLog.Write("预热项目信息失败：" + ex.Message);
				}
			});
		}

		public CompletionStartData InitializeCompletion(CompletionTrigger trigger, SnapshotPoint triggerLocation, CancellationToken token)
		{
			if (triggerLocation.Snapshot == null) return CompletionStartData.DoesNotParticipateInCompletion;

			// 删除字符（Backspace 等）时不弹出补全列表
			if (trigger.Reason == CompletionTriggerReason.Deletion) return CompletionStartData.DoesNotParticipateInCompletion;

			// 输入空格、=、; 等不能构成标识符的字符时，不再参与补全，补全列表随之隐藏
			if (!CanTrigger(trigger.Character)) return CompletionStartData.DoesNotParticipateInCompletion;

			string text = triggerLocation.Snapshot.GetText();
			if (string.IsNullOrEmpty(text)) return CompletionStartData.DoesNotParticipateInCompletion;

			var document = TemplateDocument.Parse(text);
			var region = document.FindRegion(triggerLocation.Position);
			// 只有脚本块、脚本行、表达式中才提供智能提示，模板的普通文本中不提供
			if (!TemplateCompletionEngine.CanComplete(region)) return CompletionStartData.DoesNotParticipateInCompletion;

			// 记录当前文档所属的项目，用于补全当前项目的命名空间与类型
			UpdateProjectInfo();

			var result = TemplateCompletionEngine.GetCompletions(document, triggerLocation.Position);
			if (result.Items.Count == 0) return CompletionStartData.DoesNotParticipateInCompletion;

			SnapshotSpan span = GetApplicableSpan(triggerLocation, result);
			return new CompletionStartData(CompletionParticipation.ProvidesItems, span);
		}

		public Task<CompletionContext> GetCompletionContextAsync(IAsyncCompletionSession session, CompletionTrigger trigger,
			SnapshotPoint triggerLocation, SnapshotSpan applicableToSpan, CancellationToken token)
		{
			// 删除字符（Backspace 等）时不提供补全项，正在显示的补全列表随之消失
			if (trigger.Reason == CompletionTriggerReason.Deletion) return Task.FromResult(CompletionContext.Empty);

			// 触发字符为空格、=、; 等时不再提供补全项，正在显示的补全列表随之消失
			if (!CanTrigger(trigger.Character)) return Task.FromResult(CompletionContext.Empty);

			string text = triggerLocation.Snapshot.GetText();
			var document = TemplateDocument.Parse(text);

			// 记录当前文档所属的项目，用于补全当前项目的命名空间与类型
			UpdateProjectInfo();

			var result = TemplateCompletionEngine.GetCompletions(document, triggerLocation.Position);
			if (result.Items.Count == 0)
			{
				AScriptLog.Write("补全：位置 " + triggerLocation.Position + " 没有可补全的内容");
			}

			var builder = ImmutableArray.CreateBuilder<CompletionItem>();
			foreach (var entry in result.Items)
			{
				var item = new CompletionItem(
					displayText: entry.DisplayText,
					source: this,
					icon: GetIcon(entry.Kind),
					filters: ImmutableArray<CompletionFilter>.Empty,
					suffix: string.Empty,
					insertText: entry.InsertText,
					sortText: entry.DisplayText,
					filterText: entry.DisplayText,
					attributeIcons: ImmutableArray<ImageElement>.Empty);
				item.Properties.AddProperty(DescriptionProperty, entry.Description);
				builder.Add(item);
			}
			return Task.FromResult(new CompletionContext(builder.ToImmutable()));
		}

		public Task<object> GetDescriptionAsync(IAsyncCompletionSession session, CompletionItem item, CancellationToken token)
		{
			string description;
			if (item.Properties.TryGetProperty(DescriptionProperty, out description))
			{
				return Task.FromResult<object>(description);
			}
			return Task.FromResult<object>(null);
		}

		/// <summary>
		/// <para>根据当前文档的路径确定所属项目</para>
		/// <para>用于 @using 之后补全当前项目的命名空间、@parameter / @context 之后补全当前项目的类型</para>
		/// </summary>
		private void UpdateProjectInfo()
		{
			try
			{
				if (this._documentFactoryService == null || this._textView == null) return;
				ITextBuffer buffer = this._textView.TextBuffer;
				if (buffer == null) return;
				ITextDocument document;
				if (!this._documentFactoryService.TryGetTextDocument(buffer, out document)) return;
				if (document == null) return;
				string path = document.FilePath;
				if (string.IsNullOrEmpty(path)) return;
				if (string.Equals(path, this._documentPath, StringComparison.OrdinalIgnoreCase)) return;
				this._documentPath = path;
				TemplateProjectInfo.SetDocumentPath(path);
				AScriptLog.Write("当前文档：" + path);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取当前项目信息失败：" + ex.Message);
			}
		}

		/// <summary>
		/// <para>判断触发补全的字符是否有效</para>
		/// <para>只有标识符字符以及 . ? @ $ 等可能出现在表达式中的字符才继续显示补全列表</para>
		/// </summary>
		private static bool CanTrigger(char c)
		{
			// '\0' 表示主动触发（Ctrl+Space）与删除，删除时不显示补全列表
			if (c == '\0') return true;
			if (char.IsLetterOrDigit(c)) return true;
			return c == '_' || c == '.' || c == '?' || c == '@' || c == '$';
		}

		/// <summary>
		/// <para>补全项所替换的范围</para>
		/// <para>优先使用补全引擎计算出的范围（点号补全时范围为空，成员名插入到点号之后）</para>
		/// </summary>
		private static SnapshotSpan GetApplicableSpan(SnapshotPoint location, TemplateCompletionResult result)
		{
			string text = location.Snapshot.GetText();
			int start = result.ApplicableStart;
			int length = result.ApplicableLength;
			if (start < 0 || start > text.Length) return GetWordSpan(location);
			if (start + length > text.Length) length = text.Length - start;
			if (length < 0) length = 0;
			return new SnapshotSpan(location.Snapshot, start, length);
		}

		/// <summary>
		/// 光标处标识符的范围
		/// </summary>
		private static SnapshotSpan GetWordSpan(SnapshotPoint location)
		{
			string text = location.Snapshot.GetText();
			int caret = location.Position;
			int start = caret;
			while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
			int end = caret;
			while (end < text.Length && IsIdentifierChar(text[end])) end++;
			return new SnapshotSpan(location.Snapshot, start, end - start);
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		private static ImageElement GetIcon(TemplateCompletionKind kind)
		{
			ImageMoniker moniker;
			switch (kind)
			{
				case TemplateCompletionKind.Keyword: moniker = KnownMonikers.Constant; break;
				case TemplateCompletionKind.Type: moniker = KnownMonikers.Class; break;
				case TemplateCompletionKind.Method: moniker = KnownMonikers.Method; break;
				case TemplateCompletionKind.Property: moniker = KnownMonikers.Property; break;
				case TemplateCompletionKind.Variable: moniker = KnownMonikers.LocalVariable; break;
				default: moniker = KnownMonikers.Field; break;
			}
			return new ImageElement(moniker.ToImageId(), moniker.ToString());
		}
	}
}
