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
		/// <para>输入空格、点号、运算符等字符时，</para>
		/// <para>有匹配的补全项时提交补全列表中选中的项，没有则关闭补全列表</para>
		/// </summary>
		public CompletionContinuation HandleTypedChar(IAsyncCompletionSession session, SnapshotPoint location,
			char typedChar, CancellationToken token)
		{
			if (session == null) return CompletionContinuation.Continue;
			// 初始化器中按空格时弹出属性列表，不上屏当前的补全项，也不关闭补全列表
			if (typedChar == ' ' && IsInInitializerPropertyPosition(location))
			{
				return CompletionContinuation.Continue;
			}
			if (!TemplateCompletionEngine.IsCommitCharacter(typedChar)) return CompletionContinuation.Continue;
			// 有匹配的补全项时把选中的项上屏，否则直接关闭补全列表
			return HasMatch(location)
				? CompletionContinuation.Commit
				: CompletionContinuation.Dismiss;
		}

		public bool ShouldCommitCompletion(IAsyncCompletionSession session, SnapshotPoint location, char typedChar,
			CancellationToken token)
		{
			return HandleTypedChar(session, location, typedChar, token) == CompletionContinuation.Commit;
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
		/// </summary>
		private bool HasMatch(SnapshotPoint location)
		{
			try
			{
				ITextSnapshot snapshot = location.Snapshot;
				if (snapshot == null) return false;
				string text = snapshot.GetText();
				int caret = location.Position;
				if (caret < 0 || caret > text.Length) return false;

				// 光标之前正在输入的标识符
				int start = caret;
				while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
				string prefix = text.Substring(start, caret - start);
				if (prefix.Length == 0) return false;

				ITextBuffer buffer = this._textView != null ? this._textView.TextBuffer : null;
				var document = AScriptDocumentParser.Parse(buffer, text);
				if (document == null) return false;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				return result.HasMatches;
			}
			catch (Exception ex)
			{
				AScriptLog.Write("判断补全项是否需要上屏失败：" + ex.Message);
				return false;
			}
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
