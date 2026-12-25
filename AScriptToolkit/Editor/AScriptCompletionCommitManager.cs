using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Threading;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>补全项的提交管理者</para>
	/// <para>输入空格或者点号时，把补全列表中当前选中的项上屏</para>
	/// </summary>
	[Export(typeof(IAsyncCompletionCommitManagerProvider))]
	[Name("AScriptCompletionCommitManagerProvider")]
	[ContentType(AScriptContentTypes.Template)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptCompletionCommitManagerProvider : IAsyncCompletionCommitManagerProvider
	{
		public IAsyncCompletionCommitManager GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(() => new AScriptCompletionCommitManager(textView));
		}
	}

	/// <summary>
	/// <para>脚本文件（.as）的补全项提交管理者</para>
	/// <para>行为与模板中的脚本块一致</para>
	/// </summary>
	[Export(typeof(IAsyncCompletionCommitManagerProvider))]
	[Name("AScriptScriptCompletionCommitManagerProvider")]
	[ContentType(AScriptContentTypes.Script)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class AScriptScriptCompletionCommitManagerProvider : IAsyncCompletionCommitManagerProvider
	{
		public IAsyncCompletionCommitManager GetOrCreate(ITextView textView)
		{
			if (textView == null) return null;
			return textView.Properties.GetOrCreateSingletonProperty(() => new AScriptCompletionCommitManager(textView));
		}
	}

	/// <summary>
	/// <para>补全项的提交管理者</para>
	/// <para>输入空格、点号、运算符等不能作为变量名的字符时，</para>
	/// <para>如果正在输入的内容有匹配的补全项，就把补全列表中选中的项上屏，</para>
	/// <para>否则直接关闭补全列表</para>
	/// </summary>
	internal sealed class AScriptCompletionCommitManager : IAsyncCompletionCommitManager2
	{
		/// <summary>
		/// 当前的文本视图（用于判断是模板文件还是脚本文件）
		/// </summary>
		private readonly ITextView _textView;

		public AScriptCompletionCommitManager(ITextView textView)
		{
			this._textView = textView;
		}

		/// <summary>
		/// 可能提交补全项的字符
		/// </summary>
		public IEnumerable<char> PotentialCommitCharacters
		{
			get { return TemplateCompletionEngine.CommitCharacters; }
		}

		public void Initialize(IAsyncCompletionSession session)
		{
		}

		/// <summary>
		/// <para>处理用户输入的字符</para>
		/// <para>输入空格、点号、分号、运算符等字符时，</para>
		/// <para>有匹配的补全项时提交补全列表中选中的项，没有则关闭补全列表</para>
		/// </summary>
		public CompletionContinuation HandleTypedChar(IAsyncCompletionSession session, SnapshotPoint location,
			char typedChar, CancellationToken token)
		{
			if (session == null) return CompletionContinuation.Continue;
			// 补全列表已经关闭（补全项已经上屏）：不要再提交，否则会重复上屏
			if (session.IsDismissed) return CompletionContinuation.Continue;
			// 初始化器中按空格时弹出属性列表，不上屏当前的补全项，也不关闭补全列表
			if (typedChar == ' ' && IsInInitializerPropertyPosition(location))
			{
				return CompletionContinuation.Continue;
			}
			// 委托类型的参数中通常写的是 lambda 表达式（x => ...）：
			// lambda 参数的部分（箭头之前）不能把选中的补全项上屏，
			// 否则会覆盖用户自己写的参数名（箭头之后按正常逻辑处理）
			// 匿名对象的属性名同样是用户自己指定的（new { order }），也不能上屏
			bool suppressCommit = IsInDelegateArgument(location, typedChar)
				|| IsInAnonymousInitializerPropertyPosition(location);
			// 补全列表的行为由补全引擎统一决定（便于编写单元测试）
			CompletionCharAction action = TemplateCompletionEngine.GetCharAction(typedChar, true, suppressCommit);
			// 直接隐藏补全列表，选中的项不上屏
			if (action == CompletionCharAction.Dismiss) return CompletionContinuation.Dismiss;
			if (action != CompletionCharAction.Commit) return CompletionContinuation.Continue;
			// 没有匹配的补全项时直接关闭补全列表
			if (!HasMatch(location, typedChar)) return CompletionContinuation.Dismiss;
			// 记录补全项上屏：上屏时插入的文字会触发一次新的补全，要忽略掉
			TemplateCompletionEngine.MarkCommit();
			return CompletionContinuation.Commit;
		}

		/// <summary>
		/// <para>指定位置是不是委托类型参数中 lambda 参数的部分（=&gt; 之前）</para>
		/// <para>调用方法时如果参数是委托类型，通常会写 lambda 表达式，</para>
		/// <para>此时不能把补全项上屏（会覆盖用户自己写的参数名），</para>
		/// <para>箭头之后按正常逻辑处理</para>
		/// </summary>
		/// <param name="location">位置</param>
		/// <param name="typedChar">刚输入的字符</param>
		private bool IsInDelegateArgument(SnapshotPoint location, char typedChar)
		{
			try
			{
				ITextSnapshot snapshot = location.Snapshot;
				if (snapshot == null) return false;
				string text = snapshot.GetText();
				ITextBuffer buffer = this._textView != null ? this._textView.TextBuffer : null;
				var document = AScriptDocumentParser.Parse(buffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInDelegateArgumentParameter(document, location.Position, typedChar);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于委托参数中失败：" + ex.Message);
				return false;
			}
		}

		public bool ShouldCommitCompletion(IAsyncCompletionSession session, SnapshotPoint location, char typedChar,
			CancellationToken token)
		{
			return HandleTypedChar(session, location, typedChar, token) == CompletionContinuation.Commit;
		}

		/// <summary>
		/// <para>指定位置是不是匿名对象初始化器中属性名的位置</para>
		/// <para>new { | } 中的属性名由用户自己指定（可能是自定义的属性名），</para>
		/// <para>因此不能把选中的补全项上屏</para>
		/// </summary>
		/// <param name="location">位置</param>
		private bool IsInAnonymousInitializerPropertyPosition(SnapshotPoint location)
		{
			try
			{
				ITextSnapshot snapshot = location.Snapshot;
				if (snapshot == null) return false;
				string text = snapshot.GetText();
				ITextBuffer buffer = this._textView != null ? this._textView.TextBuffer : null;
				var document = AScriptDocumentParser.Parse(buffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInAnonymousInitializerPropertyPosition(document, location.Position);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于匿名对象初始化器中失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>提交补全项</para>
		/// <para>使用编辑器默认的提交方式</para>
		/// </summary>
		public CommitResult TryCommit(IAsyncCompletionSession session, ITextBuffer buffer, CompletionItem item,
			char typedChar, CancellationToken token)
		{
			return CommitResult.Unhandled;
		}

		/// <summary>
		/// <para>指定位置是否是对象初始化器中的属性名位置</para>
		/// </summary>
		/// <param name="location">位置</param>
		private bool IsInInitializerPropertyPosition(SnapshotPoint location)
		{
			try
			{
				ITextSnapshot snapshot = location.Snapshot;
				if (snapshot == null) return false;
				string text = snapshot.GetText();
				ITextBuffer buffer = this._textView != null ? this._textView.TextBuffer : null;
				var document = AScriptDocumentParser.Parse(buffer, text);
				if (document == null) return false;
				return TemplateCompletionEngine.IsInInitializerPropertyPosition(document, location.Position);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断是否处于初始化器中失败：" + ex.Message);
				return false;
			}
		}

		/// <summary>
		/// <para>正在输入的内容是否有匹配的补全项</para>
		/// <para>没有匹配项时输入的字符只会关闭补全列表</para>
		/// <para>输入分号等结束补全的字符时，正在输入的内容在刚输入的字符之前，</para>
		/// <para>因此按刚输入的字符之前的位置查询</para>
		/// </summary>
		private bool HasMatch(SnapshotPoint location, char typedChar)
		{
			try
			{
				ITextSnapshot snapshot = location.Snapshot;
				if (snapshot == null) return false;
				string text = snapshot.GetText();
				int caret = location.Position;
				if (caret < 0 || caret > text.Length) return false;

				// 刚输入的字符之前正在输入的标识符
				string prefix = TemplateCompletionEngine.GetPrefixBeforeTypedChar(text, caret, typedChar,
					out int position);
				if (prefix.Length == 0) return false;

				ITextBuffer buffer = this._textView != null ? this._textView.TextBuffer : null;
				var document = AScriptDocumentParser.Parse(buffer, text);
				if (document == null) return false;
				var result = TemplateCompletionEngine.GetCompletions(document, position);
				return result.HasMatches;
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断补全项是否需要上屏失败：" + ex.Message);
				return false;
			}
		}
	}
}
