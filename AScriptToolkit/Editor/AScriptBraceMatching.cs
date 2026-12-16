using System;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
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
			// 标记的填充与边框（没有设置时标记不会显示出来）
			this.Fill = new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0xC0, 0xFF));
			this.Border = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x20, 0x50, 0x90)), 1);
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
		/// 是否由装饰层来高亮（装饰层可用时不再使用文本标记）
		/// </summary>
		public bool UseAdornment { get; set; }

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
				// 先清除上一次的标记
				this._tagger.RemoveTagSpans(tag => true);
				// 装饰层已经在高亮配对的括号，文本标记不再重复处理
				if (this.UseAdornment) return;

				ITextSnapshot snapshot = this._buffer.CurrentSnapshot;
				if (snapshot == null) return;
				string text = snapshot.GetText();
				var document = TemplateDocument.Parse(text);

				int open;
				int close;
				bool found = ScriptBraceMatcher.TryFindMatch(document, this._caretPosition, out open, out close);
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
	/// <para>优先使用装饰层高亮，装饰层不可用时退回文本标记</para>
	/// </summary>
	[Export(typeof(IWpfTextViewCreationListener))]
	[ContentType(AScriptContentTypes.Template)]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	[Name("AScriptBraceMatchListener")]
	internal sealed class AScriptBraceMatchViewListener : IWpfTextViewCreationListener
	{
		/// <summary>
		/// <para>配对括号高亮所使用的装饰层</para>
		/// <para>装饰层中的内容显示在文字之下，用方框标出配对的括号</para>
		/// </summary>
		[Export(typeof(AdornmentLayerDefinition))]
		[Name(AScriptBraceMatching.LayerName)]
		[Order(After = PredefinedAdornmentLayers.Selection, Before = PredefinedAdornmentLayers.Text)]
		public AdornmentLayerDefinition BraceMatchLayer = new AdornmentLayerDefinition();

		public void TextViewCreated(IWpfTextView textView)
		{
			if (textView == null || textView.TextBuffer == null) return;

			AScriptBraceMatchState state = AScriptBraceMatchStates.GetOrCreate(textView.TextBuffer);

			// 装饰层可用时由装饰层高亮
			if (AScriptBraceMatchAdornment.TryCreate(textView, state)) return;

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
	/// <para>用装饰层高亮配对的括号</para>
	/// <para>在配对的括号位置放一个半透明的方框</para>
	/// </summary>
	internal sealed class AScriptBraceMatchAdornment
	{
		private readonly IWpfTextView _view;
		private readonly IAdornmentLayer _layer;

		private AScriptBraceMatchAdornment(IWpfTextView view, IAdornmentLayer layer)
		{
			this._view = view;
			this._layer = layer;
		}

		/// <summary>
		/// 创建装饰层的高亮，装饰层不可用时返回 false
		/// </summary>
		public static bool TryCreate(IWpfTextView textView, AScriptBraceMatchState state)
		{
			if (textView == null) return false;

			IAdornmentLayer layer = null;
			try
			{
				layer = textView.GetAdornmentLayer(AScriptBraceMatching.LayerName);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取配对括号装饰层失败：" + ex.Message);
			}
			if (layer == null) return false;

			var adornment = new AScriptBraceMatchAdornment(textView, layer);
			if (state != null) state.UseAdornment = true;

			textView.Caret.PositionChanged += (sender, args) => adornment.Update();
			// 文本变化后配对的括号可能改变
			textView.TextBuffer.Changed += (sender, args) => adornment.Update();
			// 滚动或者改变窗口大小时位置会变化，需要重新计算
			textView.LayoutChanged += (sender, args) => adornment.Update();

			adornment.Update();
			return true;
		}

		/// <summary>
		/// 重新计算配对的括号并更新高亮
		/// </summary>
		private void Update()
		{
			try
			{
				this._layer.RemoveAllAdornments();

				ITextBuffer buffer = this._view.TextBuffer;
				if (buffer == null) return;
				ITextSnapshot snapshot = buffer.CurrentSnapshot;
				if (snapshot == null) return;

				var document = TemplateDocument.Parse(snapshot.GetText());

				int caret = this._view.Caret != null && this._view.Caret.Position != null
					? this._view.Caret.Position.BufferPosition.Position
					: -1;

				int open;
				int close;
				if (!ScriptBraceMatcher.TryFindMatch(document, caret, out open, out close)) return;

				AddHighlight(snapshot, open);
				AddHighlight(snapshot, close);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("计算配对括号失败：" + ex.Message);
			}
		}

		/// <summary>
		/// 在指定位置放置一个高亮的方框
		/// </summary>
		private void AddHighlight(ITextSnapshot snapshot, int position)
		{
			if (position < 0 || position >= snapshot.Length) return;

			SnapshotSpan span = new SnapshotSpan(snapshot, position, 1);

			// 方框的大小与字符在界面上的大小一致
			Geometry geometry = null;
			IWpfTextViewLineCollection lines = this._view.TextViewLines;
			if (lines != null) geometry = lines.GetTextMarkerGeometry(span);
			if (geometry == null) return;

			Rect bounds = geometry.Bounds;
			if (bounds.Width <= 0 || bounds.Height <= 0) return;

			var element = new Rectangle
			{
				Width = bounds.Width,
				Height = bounds.Height,
				Fill = new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0xC0, 0xFF)),
				Stroke = new SolidColorBrush(Color.FromArgb(0xFF, 0x20, 0x50, 0x90)),
				StrokeThickness = 1,
				IsHitTestVisible = false,
			};

			this._layer.AddAdornment(span, null, element);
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

		/// <summary>
		/// 高亮使用的装饰层名称
		/// </summary>
		public const string LayerName = "AScriptBraceMatchLayer";
	}
}
