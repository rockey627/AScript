using System;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Adornments;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>配对括号的高亮格式</para>
	/// <para>光标位于括号上时，与之配对的括号用此格式高亮显示</para>
	/// </summary>
	[Export(typeof(EditorFormatDefinition))]
	[Name(AScriptBraceMatching.TagType)]
	[UserVisible(true)]
	internal sealed class AScriptBraceMatchFormat : MarkerFormatDefinition
	{
		public AScriptBraceMatchFormat()
		{
			this.DisplayName = "AScript 配对括号";
			// 背景色用于填充，前景色用于绘制边框
			this.BackgroundColor = Color.FromArgb(0x60, 0x80, 0xC0, 0xFF);
			this.ForegroundColor = Color.FromArgb(0xFF, 0x20, 0x50, 0x90);
			this.ZOrder = 5;
		}
	}

	/// <summary>
	/// <para>配对括号的状态</para>
	/// <para>同一个缓冲区只保留一份状态，视图与标记共用</para>
	/// </summary>
	internal sealed class AScriptBraceMatchState
	{
		private readonly ITextBuffer _buffer;
		private SimpleTagger<TextMarkerTag> _tagger;
		private int _caretPosition = -1;

		public AScriptBraceMatchState(ITextBuffer buffer)
		{
			this._buffer = buffer;
		}

		/// <summary>高亮标记</summary>
		public SimpleTagger<TextMarkerTag> Tagger
		{
			get { return this._tagger; }
			set { this._tagger = value; }
		}

		/// <summary>
		/// 光标位置
		/// </summary>
		public int CaretPosition
		{
			get { return this._caretPosition; }
			set
			{
				this._caretPosition = value;
				Update();
			}
		}

		/// <summary>
		/// 重新计算配对的括号并更新高亮
		/// </summary>
		public void Update()
		{
			if (this._tagger == null) return;
			try
			{
				ITextSnapshot snapshot = this._buffer.CurrentSnapshot;
				if (snapshot == null) return;
				string text = snapshot.GetText();
				var document = TemplateDocument.Parse(text);

				int open;
				int close;
				bool found = ScriptBraceMatcher.TryFindMatch(document, this._caretPosition, out open, out close);

				// 先清除上一次的标记
				this._tagger.RemoveTagSpans(tag => true);
				if (!found) return;

				using (this._tagger.Update())
				{
					this._tagger.CreateTagSpan(
						snapshot.CreateTrackingSpan(open, 1, SpanTrackingMode.EdgeInclusive),
						new TextMarkerTag(AScriptBraceMatching.TagType));
					this._tagger.CreateTagSpan(
						snapshot.CreateTrackingSpan(close, 1, SpanTrackingMode.EdgeInclusive),
						new TextMarkerTag(AScriptBraceMatching.TagType));
				}
			}
			catch (Exception ex)
			{
				AScriptLog.Write("计算配对括号失败：" + ex.Message);
			}
		}
	}

	/// <summary>
	/// 缓冲区与配对括号状态的对应关系
	/// </summary>
	internal static class AScriptBraceMatchStates
	{
		private static readonly ConditionalWeakTable<ITextBuffer, AScriptBraceMatchState> _states =
			new ConditionalWeakTable<ITextBuffer, AScriptBraceMatchState>();

		public static AScriptBraceMatchState GetOrCreate(ITextBuffer buffer)
		{
			return _states.GetValue(buffer, b => new AScriptBraceMatchState(b));
		}
	}

	/// <summary>
	/// <para>配对括号的高亮标记提供者</para>
	/// <para>文本标记层会使用此标记来高亮显示配对的括号</para>
	/// </summary>
	[Export(typeof(ITextMarkerProviderFactory))]
	internal sealed class AScriptBraceMatchMarkerFactory : ITextMarkerProviderFactory
	{
		public SimpleTagger<TextMarkerTag> GetTextMarkerTagger(ITextBuffer textBuffer)
		{
			if (textBuffer == null) return null;

			// 只有模板文件才需要配对括号的高亮
			if (textBuffer.ContentType == null
				|| textBuffer.ContentType.TypeName != AScriptContentTypes.Template)
			{
				return new SimpleTagger<TextMarkerTag>(textBuffer);
			}

			AScriptBraceMatchState state = AScriptBraceMatchStates.GetOrCreate(textBuffer);
			if (state.Tagger == null)
			{
				state.Tagger = new SimpleTagger<TextMarkerTag>(textBuffer);
			}
			state.Update();
			return state.Tagger;
		}
	}

	/// <summary>
	/// <para>跟踪光标位置的变化，重新计算配对的括号</para>
	/// </summary>
	[Export(typeof(IWpfTextViewCreationListener))]
	[ContentType(AScriptContentTypes.Template)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	[Name("AScriptBraceMatchListener")]
	internal sealed class AScriptBraceMatchViewListener : IWpfTextViewCreationListener
	{
		public void TextViewCreated(IWpfTextView textView)
		{
			if (textView == null || textView.TextBuffer == null) return;

			AScriptBraceMatchState state = AScriptBraceMatchStates.GetOrCreate(textView.TextBuffer);
			state.CaretPosition = GetCaretPosition(textView);

			textView.Caret.PositionChanged += (sender, args) =>
			{
				state.CaretPosition = GetCaretPosition(textView);
			};
			// 文本变化后配对的括号可能改变
			textView.TextBuffer.Changed += (sender, args) =>
			{
				state.Update();
			};
			textView.Closed += (sender, args) =>
			{
				state.CaretPosition = -1;
			};
		}

		private static int GetCaretPosition(IWpfTextView textView)
		{
			if (textView.Caret == null || textView.Caret.Position == null) return -1;
			return textView.Caret.Position.BufferPosition.Position;
		}
	}

	/// <summary>
	/// 配对括号高亮的相关常量
	/// </summary>
	internal static class AScriptBraceMatching
	{
		/// <summary>
		/// 高亮标记的类型名称，与格式定义的名称一致
		/// </summary>
		public const string TagType = "AScriptBraceMatch";
	}
}
