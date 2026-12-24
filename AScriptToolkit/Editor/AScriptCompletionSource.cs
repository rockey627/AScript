using System;
using System.Collections.Generic;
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

		/// <summary>
		/// 补全代理，用于在需要时重新触发一次补全
		/// </summary>
		[Import]
		internal IAsyncCompletionBroker CompletionBroker { get; set; }

		public IAsyncCompletionSource GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(
				() => new AScriptCompletionSource(textView, this.TextDocumentFactoryService, this.CompletionBroker));
		}
	}

	/// <summary>
	/// <para>AScript 脚本文件的补全源提供者（.as）</para>
	/// <para>脚本文件的整个内容都是脚本，补全行为与模板的脚本块中一致</para>
	/// </summary>
	[Export(typeof(IAsyncCompletionSourceProvider))]
	[Name("AScriptScriptCompletionSource")]
	[ContentType(AScriptContentTypes.Script)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptScriptCompletionSourceProvider : IAsyncCompletionSourceProvider
	{
		/// <summary>
		/// 文档工厂服务，用于取得当前文档的路径
		/// </summary>
		[Import]
		internal ITextDocumentFactoryService TextDocumentFactoryService { get; set; }

		/// <summary>
		/// 补全代理，用于在需要时重新触发一次补全
		/// </summary>
		[Import]
		internal IAsyncCompletionBroker CompletionBroker { get; set; }

		public IAsyncCompletionSource GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(
				() => new AScriptCompletionSource(textView, this.TextDocumentFactoryService, this.CompletionBroker));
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
		private readonly IAsyncCompletionBroker _broker;

		/// <summary>当前的补全会话（用于输入点号后重新计算补全内容）</summary>
		private IAsyncCompletionSession _session;

		/// <summary>当前文档的路径（用于判断是否需要重新扫描项目信息）</summary>
		private string _documentPath;

		/// <summary>
		/// <para>重新计算补全内容时使用的位置</para>
		/// <para>编辑器在文本变化的过程中还没有移动光标，光标位置是旧的，</para>
		/// <para>用它来查询会少一个字符，正在输入的内容与列表的顺序都不对</para>
		/// </summary>
		private int _queryPosition = -1;

		/// <summary>
		/// <para>是否要忽略下一次补全触发</para>
		/// <para>补全项上屏时会插入补全项的文字，编辑器会因此再触发一次补全，</para>
		/// <para>这一次补全中只剩下刚刚上屏的那一项，列表会再次弹出来，</para>
		/// <para>因此要把它忽略掉</para>
		/// </summary>
		private bool _suppressNextTrigger;

		/// <summary>
		/// <para>文本的版本号</para>
		/// <para>每次文本发生变化都加一：安排重新计算时记下当时的版本号，</para>
		/// <para>执行时版本号变了就说明文本已经变化，这次重新计算用的位置已经过时</para>
		/// </summary>
		private int _textVersion;

		public AScriptCompletionSource(ITextView textView, ITextDocumentFactoryService documentFactoryService,
			IAsyncCompletionBroker broker)
		{
			this._textView = textView;
			this._documentFactoryService = documentFactoryService;
			this._broker = broker;

			// 记录当前运行的版本，用来确认 VS 中装的是不是刚编译出来的版本
			AScriptLog.WriteVersion();

			if (textView != null && textView.TextBuffer != null)
			{
				textView.TextBuffer.Changed += OnTextBufferChanged;
			}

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

			// 补全项上屏之后编辑器会再触发一次补全（插入的文字触发的），
			// 这一次补全中只剩下刚刚上屏的那一项，列表会再次弹出来，因此忽略掉
			if (ShouldSuppressTrigger(trigger))
			{
				AScriptLog.Write("忽略补全项上屏之后触发的补全");
				return CompletionStartData.DoesNotParticipateInCompletion;
			}

			// 删除字符（Backspace 等）时不弹出补全列表
			// （之前已经弹出补全列表时，由正在显示的列表按新的内容重新计算）
			if (IsDeletion(trigger)) return CompletionStartData.DoesNotParticipateInCompletion;

			// 输入空格、=、; 等不能构成标识符的字符时，不再参与补全，补全列表随之隐藏
			// （初始化器中按空格或回车时除外，此时要弹出属性列表）
			if (!CanTrigger(trigger.Character)
				&& !IsInitializerPropertyTrigger(trigger.Character, triggerLocation.Position))
			{
				return CompletionStartData.DoesNotParticipateInCompletion;
			}

			string text = triggerLocation.Snapshot.GetText();
			if (string.IsNullOrEmpty(text)) return CompletionStartData.DoesNotParticipateInCompletion;

			var document = AScriptDocumentParser.Parse(this._textView != null ? this._textView.TextBuffer : null, text);
			if (document == null) return CompletionStartData.DoesNotParticipateInCompletion;

			// 触发位置落在刚输入的字符上：补全查询要用刚输入的字符之后的位置，
			// 否则正在输入的内容少一个字符，列表的顺序会停留在上一个前缀上
			int viewCaret = GetCaretPosition();
			// 自行重新计算时查询位置是准确的（编辑器在文本变化的过程中还没有移动光标，
			// 光标位置是旧的），直接用它
			int query = this._queryPosition;
			int baseCaret;
			int caret;
			if (query >= 0 && query <= text.Length)
			{
				baseCaret = query;
				caret = query;
			}
			else
			{
				// 主动触发（Ctrl+Space）与自行重新计算时，触发位置就是准确的位置：
				// 编辑器在文本变化的过程中还没有移动光标，光标位置是旧的
				baseCaret = trigger.Character == '\0'
					? GetQueryPosition(triggerLocation.Position)
					: (viewCaret >= 0 ? viewCaret : triggerLocation.Position);
				caret = TemplateCompletionEngine.GetEffectiveCaret(text, baseCaret,
					triggerLocation.Position, trigger.Character, IsDeletion(trigger));
			}

			var region = document.FindRegion(caret);
			// 只有脚本块、脚本行、表达式中才提供智能提示，模板的普通文本中不提供
			if (!TemplateCompletionEngine.CanComplete(region)) return CompletionStartData.DoesNotParticipateInCompletion;

			// 记录当前文档所属的项目，用于补全当前项目的命名空间与类型
			UpdateProjectInfo();

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			if (result.Items.Count == 0) return CompletionStartData.DoesNotParticipateInCompletion;

			SnapshotSpan span = GetApplicableSpan(triggerLocation, result);
			return new CompletionStartData(CompletionParticipation.ProvidesItems, span);
		}

		public Task<CompletionContext> GetCompletionContextAsync(IAsyncCompletionSession session, CompletionTrigger trigger,
			SnapshotPoint triggerLocation, SnapshotSpan applicableToSpan, CancellationToken token)
		{
			// 记录当前会话，输入点号后需要用它重新计算补全内容
			this._session = session;

			// 删除字符（Backspace、Delete）时保留正在显示的补全列表，
			// 按删除之后的内容重新计算；之前没有弹出补全列表时不会弹出补全列表
			bool deletion = IsDeletion(trigger);

			// 触发字符为空格、=、; 等时不再提供补全项，正在显示的补全列表随之消失
			// （初始化器中按空格或回车时除外，此时要弹出属性列表）
			if (!deletion && !CanTrigger(trigger.Character)
				&& !IsInitializerPropertyTrigger(trigger.Character, GetCaretPosition(), triggerLocation.Position))
			{
				return Task.FromResult(CompletionContext.Empty);
			}

			// 补全内容以当前光标位置为准，这样输入点号后重新计算时能拿到新的上下文
			SnapshotPoint location = ResolveLocation(session, triggerLocation, trigger.Character, deletion);

			// 查询位置用过之后就不再保留，避免影响之后的查询
			this._queryPosition = -1;

			string text = location.Snapshot.GetText();
			var document = AScriptDocumentParser.Parse(this._textView != null ? this._textView.TextBuffer : null, text);
			if (document == null) return Task.FromResult(CompletionContext.Empty);

			// 记录当前文档所属的项目，用于补全当前项目的命名空间与类型
			UpdateProjectInfo();

			var result = TemplateCompletionEngine.GetCompletions(document, location.Position);
			string typedPrefix = TemplateCompletionEngine.GetTypedPrefix(document, location.Position);

			// 正在输入的内容就是刚刚上屏的补全项：
			// 编辑器按这个文字过滤补全项，列表中只剩下刚刚上屏的那一项，
			// 列表会再次弹出来，因此不显示补全列表
			if (TemplateCompletionEngine.IsCommittedText(typedPrefix)
				|| TemplateCompletionEngine.IsCommittedTextPrefix(typedPrefix))
			{
				AScriptLog.Write("正在输入的内容就是刚刚上屏的补全项，关闭补全列表");
				DismissCompletion();
				return Task.FromResult(CompletionContext.Empty);
			}

			LogResult(location.Position, typedPrefix, result);
			LogExtensionMethods(document);
			if (!result.HasMatches)
			{
				// 没有与输入内容匹配的补全项，列表中是空的，直接关闭补全列表
				AScriptLog.Write("补全：位置 " + location.Position + " 没有匹配的内容，关闭补全列表");
				DismissCompletion();
				return Task.FromResult(CompletionContext.Empty);
			}

			// 补全项替换的范围：点号补全时只替换正在输入的标识符，不影响点号之前的名称
			SnapshotSpan itemSpan = GetApplicableSpan(location, result);

			// 与正在输入的内容最匹配的一项作为默认选中的项，
			// 输入空格或者点号时该项会被直接上屏。
			// 委托类型的参数中通常写的是 lambda 表达式，箭头之前不选中任何项：
			// 否则输入 => 时会把补全项上屏，覆盖用户自己写的参数名
			// （箭头之后按正常逻辑处理）
			bool suppressSelection = TemplateCompletionEngine.IsInDelegateArgumentParameter(document, location.Position);
			int preselectedIndex = TemplateCompletionEngine.GetPreselectedIndex(result, suppressSelection);

			var builder = ImmutableArray.CreateBuilder<CompletionItem>();
			for (int i = 0; i < result.Items.Count; i++)
			{
				var entry = result.Items[i];
				var item = new CompletionItem(
					displayText: entry.DisplayText,
					source: this,
					icon: GetIcon(entry.Kind),
					filters: ImmutableArray<CompletionFilter>.Empty,
					suffix: string.Empty,
					insertText: entry.InsertText,
					sortText: TemplateCompletionEngine.GetSortText(i, entry.DisplayText),
					filterText: entry.FilterText,
					automationText: entry.DisplayText,
					attributeIcons: ImmutableArray<ImageElement>.Empty,
					commitCharacters: ImmutableArray<Char>.Empty,
					applicableToSpan: itemSpan,
					isCommittedAsSnippet: false,
					isPreselected: i == preselectedIndex);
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
				// 说明中的类型名按类型着色（与编辑器中的类型颜色一致）
				return Task.FromResult<object>(AScriptDescriptionElement.Create(description));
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
				bool changed = !string.Equals(path, this._documentPath, StringComparison.OrdinalIgnoreCase);
				this._documentPath = path;
				// 每次都激活文档所属的项目范围：多个模板文件同时打开时，
				// 保证当前文档看到的是自己项目里的类型（不同项目可能有同名类型）
				TemplateProjectInfo.SetDocumentPath(path);
				if (changed)
				{
					AScriptLog.Write("当前文档：" + path);
				}
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取当前项目信息失败：" + ex.Message);
			}
		}

		/// <summary>
		/// <para>记录补全结果（排查补全列表中缺少内容、顺序不对时很有用）</para>
		/// <para>记录正在输入的内容、补全项数量、扩展方法数量以及补全引擎给出的顺序，</para>
		/// <para>这样就能区分「引擎没有给出扩展方法」与「编辑器过滤之后没有了」</para>
		/// </summary>
		/// <param name="position">补全的位置</param>
		/// <param name="prefix">正在输入的内容</param>
		/// <param name="result">补全结果</param>
		private static void LogResult(int position, string prefix, TemplateCompletionResult result)
		{
			if (!AScriptLog.Enabled || result == null) return;
			int extensionMethods = 0;
			foreach (var item in result.Items)
			{
				if (item.Kind == TemplateCompletionKind.ExtensionMethod) extensionMethods++;
			}
			AScriptLog.Write("补全：位置 " + position + "，正在输入「" + prefix + "」，补全项 "
				+ result.Items.Count + " 个（其中扩展方法 " + extensionMethods + " 个）");

			var names = new List<string>();
			for (int i = 0; i < result.Items.Count && i < 20; i++)
			{
				names.Add(result.Items[i].DisplayText);
			}
			if (names.Count > 0) AScriptLog.Write("补全顺序：" + string.Join(", ", names));
		}

		/// <summary>
		/// <para>记录可见命名空间中的扩展方法（排查扩展方法不出现时很有用）</para>
		/// <para>记录每个命名空间中的类型数量与扩展方法数量，</para>
		/// <para>这样就能区分「命名空间没有类型」与「扩展方法不适用」</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		private static void LogExtensionMethods(TemplateDocument document)
		{
			if (!AScriptLog.Enabled || document == null) return;
			try
			{
				var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
				var parts = new List<string>();
				foreach (string ns in namespaces)
				{
					int types = TemplateProjectInfo.GetClrTypesInNamespace(ns).Count;
					int methods = ScriptTypeResolver.GetExtensionMethods(ns).Count;
					if (types == 0 && methods == 0) continue;
					parts.Add(ns + "(" + types + " 个类型，" + methods + " 个扩展方法)");
				}
				if (parts.Count > 0) AScriptLog.Write("扩展方法：" + string.Join("，", parts));
			}
			catch (Exception ex)
			{
				AScriptLog.Write("记录扩展方法失败：" + ex.Message);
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
		/// 是否是删除字符引起的触发（删除时不显示补全列表）
		/// </summary>
		private static bool IsDeletion(CompletionTrigger trigger)
		{
			return trigger.Reason == CompletionTriggerReason.Deletion
				|| trigger.Reason == CompletionTriggerReason.Backspace;
		}

		/// <summary>
		/// <para>补全列表当前是否处于显示状态</para>
		/// <para>删除字符时，之前没有弹出补全列表就不弹出补全列表</para>
		/// </summary>
		private bool IsCompletionListOpen()
		{
			IAsyncCompletionSession session = this._session;
			return session != null && !session.IsDismissed;
		}

		/// <summary>
		/// <para>是否要忽略这一次补全触发</para>
		/// <para>补全项上屏时会插入补全项的文字，编辑器会因此再触发一次补全，</para>
		/// <para>这一次补全中只剩下刚刚上屏的那一项，列表会再次弹出来，因此要忽略</para>
		/// </summary>
		/// <param name="trigger">触发补全的信息</param>
		private bool ShouldSuppressTrigger(CompletionTrigger trigger)
		{
			// 自行重新计算时不能忽略
			if (this._queryPosition >= 0) return false;
			// 主动触发（Ctrl+Space）时不能忽略
			if (trigger.Reason == CompletionTriggerReason.Invoke
				|| trigger.Reason == CompletionTriggerReason.InvokeAndCommitIfUnique
				|| trigger.Reason == CompletionTriggerReason.InvokeMatchingType)
			{
				return false;
			}

			// 补全项上屏时插入的文字触发的补全
			if (this._suppressNextTrigger)
			{
				this._suppressNextTrigger = false;
				return true;
			}
			return TemplateCompletionEngine.IsRecentCommit();
		}

		/// <summary>
		/// <para>当前光标的位置</para>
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

		/// <summary>
		/// <para>是否是初始化器中应该弹出属性列表的触发</para>
		/// <para>初始化器中按空格或回车时都要弹出属性列表</para>
		/// </summary>
		/// <param name="triggerChar">触发补全的字符</param>
		/// <param name="positions">可能的光标位置（依次尝试）</param>
		private bool IsInitializerPropertyTrigger(char triggerChar, params int[] positions)
		{
			if (triggerChar != ' ' && triggerChar != '\r' && triggerChar != '\n') return false;
			if (positions == null) return false;
			foreach (int position in positions)
			{
				if (position >= 0 && IsInInitializerPropertyPosition(position)) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>指定位置是否是对象初始化器中的属性名位置</para>
		/// <para>初始化器中按空格或回车时要弹出属性列表</para>
		/// </summary>
		/// <param name="position">位置</param>
		private bool IsInInitializerPropertyPosition(int position)
		{
			if (position < 0) return false;
			try
			{
				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return false;
				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return false;
				if (position > snapshot.Length) return false;

				string text = snapshot.GetText();
				var document = AScriptDocumentParser.Parse(view.TextBuffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInInitializerPropertyPosition(document, position);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于初始化器中失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>取重新计算补全内容时使用的位置</para>
		/// <para>重新计算时编辑器给出的位置可能是旧的（文本变化时光标还没有移动），</para>
		/// <para>这时用文本变化之后的位置，否则正在输入的内容会少一个字符</para>
		/// </summary>
		/// <param name="fallback">编辑器给出的位置</param>
		private int GetQueryPosition(int fallback)
		{
			int position = this._queryPosition;
			if (position < 0) return fallback;
			return position;
		}

		/// <summary>
		/// <para>取当前光标所在的位置</para>
		/// <para>补全会话开始时传入的位置可能已经过时（例如输入点号之后），</para>
		/// <para>因此以光标位置为准，保证重新计算时拿到的是最新的上下文；</para>
		/// <para>编辑器在文本变化的过程中还没有移动光标，</para>
		/// <para>因此还要按触发位置修正光标的位置（刚输入的字符之后）</para>
		/// </summary>
		/// <param name="session">补全会话</param>
		/// <param name="fallback">触发补全的位置（触发位置不正确时用它）</param>
		/// <param name="triggerChar">触发补全的字符</param>
		/// <param name="deletion">是否是删除字符引起的触发</param>
		private SnapshotPoint ResolveLocation(IAsyncCompletionSession session, SnapshotPoint fallback, char triggerChar,
			bool deletion)
		{
			try
			{
				// 自行重新计算时记录了准确的查询位置：
				// 编辑器在文本变化的过程中还没有移动光标，光标位置是旧的，
				// 用它来查询会少一个字符，正在输入的内容与列表的顺序都不对
				int recorded = this._queryPosition;
				if (recorded >= 0)
				{
					ITextSnapshot recordedSnapshot = fallback.Snapshot;
					if (recordedSnapshot != null && recorded <= recordedSnapshot.Length)
					{
						return new SnapshotPoint(recordedSnapshot, recorded);
					}
				}

				// 自行重新计算时（触发字符为 '\0'），触发位置就是准确的位置：
				// 编辑器在文本变化的过程中还没有移动光标，光标位置是旧的，
				// 用它来查询会少一个字符，正在输入的内容与列表的顺序都不对
				if (triggerChar == '\0')
				{
					int query = GetQueryPosition(fallback.Position);
					if (query == fallback.Position) return fallback;
					ITextSnapshot querySnapshot = fallback.Snapshot;
					if (querySnapshot == null || query < 0 || query > querySnapshot.Length) return fallback;
					return new SnapshotPoint(querySnapshot, query);
				}

				ITextView view = session != null ? session.TextView : this._textView;
				if (view == null) return fallback;
				ITextBuffer buffer = view.TextBuffer;
				if (buffer == null) return fallback;
				ITextSnapshot snapshot = buffer.CurrentSnapshot;
				if (snapshot == null) return fallback;

				int offset = -1;
				if (view.Caret != null && view.Caret.Position != null)
				{
					offset = view.Caret.Position.BufferPosition.Position;
				}
				if (offset < 0 || offset > snapshot.Length) return fallback;

				// 刚输入的字符之后才是真正的光标位置
				offset = TemplateCompletionEngine.GetEffectiveCaret(snapshot.GetText(), offset,
					fallback.Position, triggerChar, deletion);
				if (offset < 0 || offset > snapshot.Length) return fallback;
				return new SnapshotPoint(snapshot, offset);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取光标位置失败：" + ex.Message);
				return fallback;
			}
		}

		/// <summary>
		/// <para>文本发生变化时的处理</para>
		/// <para>输入点号后，已经显示的补全列表需要按新的上下文重新计算，</para>
		/// <para>否则会一直停留在输入点号之前的补全内容上；</para>
		/// <para>删除字符时同样要按新的内容重新计算，否则列表中还是删除之前的内容</para>
		/// <para>（例如输入 @ 之后删除，列表中仍然显示 @lang）；</para>
		/// <para>输入空格、点号、运算符等字符时，把补全列表中当前选中的项上屏并关闭列表；</para>
		/// <para>输入分号时同样把选中的项上屏并关闭列表</para>
		/// </summary>
		private void OnTextBufferChanged(object sender, TextContentChangedEventArgs e)
		{
			// 文本变了，之前记录的查询位置不再有效
			this._queryPosition = -1;
			// 文本的版本号加一：已经安排好的重新计算在执行时会发现版本号变了，
			// 那次重新计算用的位置已经过时，不能再显示补全列表
			this._textVersion++;
			if (e == null || e.Changes.Count != 1) return;
			ITextChange change = e.Changes[0];
			if (change.OldLength != 0)
			{
				// 替换（补全项上屏）：
				// 插入的文字会触发一次新的补全，这一次补全中只剩下刚刚上屏的那一项，
				// 列表会再次弹出来，因此要忽略掉这一次触发
				if (change.NewLength != 0)
				{
					// 记录刚刚上屏的补全项的文字：
					// 上屏之后光标处的文字就是补全项的文字，编辑器按这个文字过滤补全项，
					// 列表中只剩下这一项，因此这时不能再显示补全列表
					if (TemplateCompletionEngine.IsRecentCommit())
					{
						TemplateCompletionEngine.MarkCommittedText(change.NewText);
					}
					this._suppressNextTrigger = true;
					return;
				}
				// 删除字符（Backspace、Delete）：
				// 之前已经弹出补全列表时保留列表，并按删除之后的内容重新计算；
				// 之前没有弹出补全列表时不弹出补全列表
				if (!IsCompletionListOpen()) return;
				ScheduleRecomputeCompletion('\0', change.NewEnd);
				return;
			}
			string newText = change.NewText;
			if (newText.Length == 0) return;

			// 初始化器中按回车：弹出属性列表补全提示
			// （不上屏当前的补全项，由补全源按新的位置重新计算）
			if (IsNewLine(newText) && IsInInitializerPropertyPosition(change.NewEnd))
			{
				ScheduleRecomputeCompletion('\0', change.NewEnd);
				return;
			}

			if (newText.Length != 1) return;

			// 初始化器中按空格：弹出属性列表补全提示
			// （不上屏当前的补全项，由补全源按新的位置重新计算）
			if (newText[0] == ' ' && IsInInitializerPropertyPosition(change.NewEnd)) return;

			// 类型后面一般是定义变量，此时不显示补全列表
			// （输入的内容变化时补全源不一定会被重新计算，这里主动关闭列表）
			// 点号除外：点号之后要重新计算成员补全
			if (newText[0] != '.' && IsTypeDeclarationPosition(change.NewEnd))
			{
				DismissCompletion();
				return;
			}

			// 光标进入字符串中时关闭补全列表（字符串内部不提供补全）
			if (IsInStringPosition(change.NewEnd))
			{
				DismissCompletion();
				return;
			}

			// 输入字符之后补全列表要做什么，由补全引擎统一决定（便于编写单元测试）：
			// 标识符字符 → 按新的前缀重新计算；
			// 空格、点号、分号等结束补全的字符 → 上屏选中的项并隐藏列表
			// 委托类型的参数中写的是 lambda 表达式时，箭头之前不能上屏选中的项
			bool suppressCommit = IsInDelegateArgument(change.NewEnd - 1, newText[0]);
			CompletionCharAction action = TemplateCompletionEngine.GetCharAction(newText[0],
				IsCompletionListOpen(), suppressCommit);

			// 输入标识符字符时，正在显示的补全列表要按新的前缀重新计算：
			// 编辑器只会过滤已经显示的列表，不会重新查询补全源，
			// 因此删除字符之后列表的顺序会停留在删除之前的状态
			// （例如输入 tem、删除、再输入 tem，列表的顺序就不对了）
			if (action == CompletionCharAction.Recompute)
			{
				// 以文本变化之后的位置重新计算：
				// 触发字符用刚输入的字符，查询位置用文本变化之后的位置
				// （编辑器在文本变化的过程中还没有移动光标）
				ScheduleRecomputeCompletion(newText[0], change.NewEnd);
				return;
			}

			// 直接隐藏补全列表，选中的补全项不上屏
			if (action == CompletionCharAction.Dismiss)
			{
				DismissCompletion();
				return;
			}

			if (action != CompletionCharAction.Commit) return;

			// 输入空格、点号、运算符等字符时，把当前选中的补全项上屏
			// （刚输入的字符所在的位置：编辑器在文本变化的过程中还没有移动光标）
			CommitSelectedItem(change.NewEnd - newText.Length);
			if (newText[0] == '.')
			{
				// 文本变化时界面上的光标可能还没有移动到新位置，
				// 因此把重新计算推迟到本次输入处理结束之后再做
				ScheduleRecomputeCompletion('\0', change.NewEnd);
			}
			else if (IsScriptKeywordValuePosition())
			{
				// 脚本关键字（例如 @@lang）之后要继续补全脚本语言，
				// 因此关闭旧的补全列表并重新计算，让列表显示脚本语言
				DismissCompletion();
				ScheduleRecomputeCompletion('\0', change.NewEnd);
			}
			else
			{
				// 关闭正在显示的补全列表
				// 补全项上屏是编辑器处理输入时完成的，
				// 因此要等编辑器处理完本次输入之后再关闭列表，否则列表会留在屏幕上
				DismissCompletion(System.Windows.Threading.DispatcherPriority.Background);
			}
		}

		/// <summary>
		/// <para>指定位置是否处于变量声明中（类型名之后）</para>
		/// <para>类型后面一般是定义变量，此时不显示补全列表</para>
		/// </summary>
		private bool IsTypeDeclarationPosition(int caret)
		{
			try
			{
				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return false;
				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return false;
				if (caret < 0 || caret > snapshot.Length) return false;

				string text = snapshot.GetText();
				var document = AScriptDocumentParser.Parse(view.TextBuffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInTypeDeclaration(document, caret);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于变量声明中失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>指定位置是否处于字符串（"..."）或字符（'...'）字面量中</para>
		/// <para>字符串内部不提供智能提示</para>
		/// </summary>
		private bool IsInStringPosition(int caret)
		{
			try
			{
				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return false;
				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return false;
				if (caret < 0 || caret > snapshot.Length) return false;

				string text = snapshot.GetText();
				var document = AScriptDocumentParser.Parse(view.TextBuffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInString(document, caret);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于字符串中失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>指定位置是不是委托类型参数中 lambda 参数的部分（=&gt; 之前）</para>
		/// <para>调用方法时如果参数是委托类型，通常会写 lambda 表达式，</para>
		/// <para>此时不能把补全项上屏（会覆盖用户自己写的参数名），</para>
		/// <para>箭头之后按正常逻辑处理</para>
		/// </summary>
		/// <param name="position">位置（刚输入的字符的位置）</param>
		/// <param name="typedChar">刚输入的字符</param>
		private bool IsInDelegateArgument(int position, char typedChar)
		{
			try
			{
				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return false;
				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return false;
				if (position < 0 || position > snapshot.Length) return false;

				string text = snapshot.GetText();
				var document = AScriptDocumentParser.Parse(view.TextBuffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInDelegateArgumentParameter(document, position, typedChar);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于委托参数中失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>光标处是否是脚本关键字之后（补全脚本语言）的位置</para>
		/// <para>例如 @@lang 之后（关键字与光标之间只有空白）</para>
		/// </summary>
		private bool IsScriptKeywordValuePosition()
		{
			try
			{
				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return false;
				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return false;
				int caret = view.Caret != null && view.Caret.Position != null
					? view.Caret.Position.BufferPosition.Position
					: -1;
				if (caret < 0 || caret > snapshot.Length) return false;

				string text = snapshot.GetText();
				var document = AScriptDocumentParser.Parse(view.TextBuffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsScriptKeywordValuePosition(document, caret);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否需要补全脚本语言失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>把补全列表中当前选中的项上屏</para>
		/// <para>如果编辑器已经提交了补全项（提交管理者处理了本次输入），这里什么也不做</para>
		/// </summary>
		/// <param name="insertPosition">刚输入的字符所在的位置（-1 表示用当前光标位置）</param>
		private void CommitSelectedItem(int insertPosition = -1)
		{
			try
			{
				IAsyncCompletionSession session = this._session;
				if (session == null || session.IsDismissed) return;

				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return;
				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return;

				// 刚输入的字符所在的位置：
				// 编辑器在文本变化的过程中还没有移动光标，光标位置是旧的，
				// 用它来算的话待替换的范围会被算成包含刚输入的字符，上屏就不会生效
				int insertedAt = insertPosition;
				if (insertedAt < 0)
				{
					insertedAt = view.Caret != null && view.Caret.Position != null
						? view.Caret.Position.BufferPosition.Position
						: -1;
				}
				if (insertedAt < 0 || insertedAt > snapshot.Length) return;

				// 待替换的范围不能包含刚输入的字符，否则提交时会把刚输入的字符替换掉
				ITrackingSpan tracking = session.ApplicableToSpan;
				if (tracking == null) return;
				SnapshotSpan span;
				try
				{
					span = tracking.GetSpan(snapshot);
				}
				catch (Exception)
				{
					return;
				}
				if (span.End.Position > insertedAt) return;

				// 上屏时插入的文字会触发一次新的补全，要忽略掉
				// （先记录再上屏，插入文字时触发的补全才会被忽略）
				TemplateCompletionEngine.MarkCommit();
				session.Commit('\0', CancellationToken.None);
				AScriptLog.Write("补全项已上屏");
			}
			catch (Exception ex)
			{
				AScriptLog.Write("补全项上屏失败：" + ex.Message);
			}
		}

		/// <summary>
		/// <para>关闭正在显示的补全列表</para>
		/// <para>输入分号或者没有匹配的补全项时，列表中的内容已经没有意义，直接关闭</para>
		/// </summary>
		/// <param name="priority">关闭的时机：
		/// 补全项上屏之后要关闭列表时用 Background（等编辑器处理完本次输入之后再关闭），
		/// 否则用 Input</param>
		private void DismissCompletion(System.Windows.Threading.DispatcherPriority priority =
			System.Windows.Threading.DispatcherPriority.Input)
		{
			try
			{
				IAsyncCompletionSession session = this._session;
				if (session == null) return;

				ITextView view = this._textView;
				var wpfView = view as IWpfTextView;
				if (wpfView != null && wpfView.VisualElement != null)
				{
					// 关闭补全列表需要在界面线程上执行
					wpfView.VisualElement.Dispatcher.BeginInvoke(
						priority,
						new Action(() => DismissSession(session)));
					return;
				}
				DismissSession(session);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("关闭补全列表失败：" + ex.Message);
			}
		}

		private static void DismissSession(IAsyncCompletionSession session)
		{
			try
			{
				if (session == null) return;
				// 会话可能已经被标记为关闭，但界面上的补全列表仍然显示着，
				// 因此照样再关闭一次
				session.Dismiss();
				AScriptLog.Write("已关闭补全列表");
			}
			catch (Exception ex)
			{
				AScriptLog.Write("关闭补全列表失败：" + ex.Message);
			}
		}

		/// <summary>
		/// 把重新计算补全内容的工作安排到界面线程上稍后执行
		/// <para>触发字符用 '\0' 表示「不是某个字符引起的触发」：</para>
		/// <para>此时补全查询直接以传入的位置为准，不会再猜测刚输入的字符在哪里</para>
		/// </summary>
		/// <param name="triggerCharacter">触发重新计算的字符（必须是能够触发补全的字符）</param>
		/// <param name="position">重新计算的位置（文本变化之后光标所在的位置，-1 表示用当前光标位置）</param>
		private void ScheduleRecomputeCompletion(char triggerCharacter = '\0', int position = -1)
		{
			try
			{
				ITextView view = this._textView;
				var wpfView = view as IWpfTextView;
				if (wpfView == null || wpfView.VisualElement == null) return;

				// 记下此时的补全项上屏次数与文本版本号：
				// 执行时两者变了就说明中间有补全项上屏或者文本发生了变化，
				// 这次重新计算的内容已经过期
				// （每一次安排都单独记下，否则后一次安排会覆盖前一次的记录，
				//   前一次安排的内容就会过期了也照样显示出来）
				int commitCount = TemplateCompletionEngine.CommitCount;
				int textVersion = this._textVersion;

				wpfView.VisualElement.Dispatcher.BeginInvoke(
					System.Windows.Threading.DispatcherPriority.Input,
					new Action(() => RecomputeCompletion(triggerCharacter, position, commitCount, textVersion)));
			}
			catch (Exception ex)
			{
				AScriptLog.Write("重新计算补全内容失败：" + ex.Message);
			}
		}

		/// <summary>
		/// <para>让当前的补全会话按新的位置重新计算补全内容</para>
		/// <para>重新计算时会再次调用补全源，从而得到点号之后的内容（成员、扩展方法等）</para>
		/// </summary>
		/// <param name="triggerCharacter">触发重新计算的字符（'\0' 表示以传入的位置为准）</param>
		/// <param name="position">重新计算的位置（-1 表示用当前光标位置）</param>
		/// <param name="scheduledCommitCount">安排这次重新计算时的补全项上屏次数</param>
		/// <param name="scheduledTextVersion">安排这次重新计算时的文本版本号</param>
		private void RecomputeCompletion(char triggerCharacter, int position, int scheduledCommitCount,
			int scheduledTextVersion)
		{
			try
			{
				// 安排这次重新计算之后有补全项上屏或者文本发生了变化：
				// 这次重新计算用的位置与正在输入的内容都已经过时，
				// 再显示补全列表的话，列表中只剩下刚刚上屏的那一项
				if (TemplateCompletionEngine.IsStaleRecompute(scheduledCommitCount, scheduledTextVersion,
					TemplateCompletionEngine.CommitCount, this._textVersion))
				{
					AScriptLog.Write("补全项上屏之后重新计算的内容已经过期，关闭补全列表");
					this._queryPosition = -1;
					// 关闭可能还显示着的补全列表（列表中只剩下刚刚上屏的那一项）
					DismissCompletion(System.Windows.Threading.DispatcherPriority.Background);
					return;
				}

				ITextView view = this._textView;
				if (view == null || view.TextBuffer == null) return;

				ITextSnapshot snapshot = view.TextBuffer.CurrentSnapshot;
				if (snapshot == null) return;

				// 以文本变化之后的位置为准：
				// 编辑器在文本变化的过程中还没有移动光标，光标位置是旧的
				int offset = position;
				if (offset < 0 || offset > snapshot.Length)
				{
					offset = -1;
					if (view.Caret != null && view.Caret.Position != null)
					{
						offset = view.Caret.Position.BufferPosition.Position;
					}
				}
				if (offset < 0 || offset > snapshot.Length) return;

				var location = new SnapshotPoint(snapshot, offset);
				var trigger = new CompletionTrigger(CompletionTriggerReason.Insertion, snapshot, triggerCharacter);

				// 记录查询位置：编辑器给出的位置可能是旧的，
				// 补全源被询问时用它来计算正在输入的内容
				this._queryPosition = offset;
				// 自行重新计算时不用忽略触发
				this._suppressNextTrigger = false;

				IAsyncCompletionSession session = this._session;
				if (session != null && !session.IsDismissed)
				{
					// 关闭正在显示的补全列表：
					// 编辑器只会过滤已经显示的列表，不会按新的前缀重新查询补全源，
					// 列表的顺序就会停留在上一个前缀上
					// （例如输入 tem 时 Template 排在 System 后面）
					try
					{
						session.Dismiss();
					}
					catch (Exception)
					{
						// 忽略关闭补全列表时的异常
					}
				}
				this._session = null;

				// 重新触发补全：编辑器按新的位置重新查询补全源，列表的内容与顺序才是对的
				if (this._broker == null) return;
				IAsyncCompletionSession newSession = this._broker.TriggerCompletion(view, trigger, location, CancellationToken.None);
				if (newSession == null) return;
				this._session = newSession;
				newSession.OpenOrUpdate(trigger, location, CancellationToken.None);
				AScriptLog.Write("重新触发补全，位置 " + offset);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("重新计算补全内容失败：" + ex.Message);
			}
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

		/// <summary>
		/// 插入的文字中是否包含换行（回车键）
		/// </summary>
		private static bool IsNewLine(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			foreach (char c in text)
			{
				if (c == '\r' || c == '\n') return true;
			}
			return false;
		}

		private static ImageElement GetIcon(TemplateCompletionKind kind)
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
