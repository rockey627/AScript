using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>配对括号高亮的视图标签器提供者</para>
	/// <para>视图标签器可以直接拿到文本视图，从而得到光标位置，</para>
	/// <para>因此不依赖视图创建监听器，光标停在括号上时一定能高亮配对的括号</para>
	/// </summary>
	[Export(typeof(IViewTaggerProvider))]
	[ContentType(AScriptContentTypes.Template)]
	[TagType(typeof(IClassificationTag))]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	[Name("AScriptBraceMatchTaggerProvider")]
	internal sealed class AScriptBraceMatchTaggerProvider : IViewTaggerProvider
	{
		[Import]
		public IClassificationTypeRegistryService ClassificationTypeRegistryService { get; set; }

		/// <summary>
		/// <para>创建标签器</para>
		/// <para>标签器的类型由导出的 TagType 指定，这里只处理分类标签</para>
		/// </summary>
		public ITagger<T> CreateTagger<T>(ITextView textView, ITextBuffer buffer) where T : ITag
		{
			if (typeof(T) != typeof(IClassificationTag)) return null;
			if (textView == null || buffer == null) return null;
			var tagger = new AScriptBraceMatchTagger(textView, buffer, this.ClassificationTypeRegistryService);
			return (ITagger<T>)(object)tagger;
		}
	}

	/// <summary>
	/// <para>脚本文件（.as）的配对括号高亮标签器提供者</para>
	/// <para>行为与模板的脚本块中一致</para>
	/// </summary>
	[Export(typeof(IViewTaggerProvider))]
	[ContentType(AScriptContentTypes.Script)]
	[TagType(typeof(IClassificationTag))]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	[Name("AScriptScriptBraceMatchTaggerProvider")]
	internal sealed class AScriptScriptBraceMatchTaggerProvider : IViewTaggerProvider
	{
		[Import]
		public IClassificationTypeRegistryService ClassificationTypeRegistryService { get; set; }

		/// <summary>
		/// <para>创建标签器</para>
		/// <para>标签器的类型由导出的 TagType 指定，这里只处理分类标签</para>
		/// </summary>
		public ITagger<T> CreateTagger<T>(ITextView textView, ITextBuffer buffer) where T : ITag
		{
			if (typeof(T) != typeof(IClassificationTag)) return null;
			if (textView == null || buffer == null) return null;
			var tagger = new AScriptBraceMatchTagger(textView, buffer, this.ClassificationTypeRegistryService);
			return (ITagger<T>)(object)tagger;
		}
	}

	/// <summary>
	/// <para>配对括号高亮的视图标签器</para>
	/// <para>光标位于括号上（或紧挨着括号）时，把配对的两个括号用「括号配对」分类类型着色</para>
	/// </summary>
	internal sealed class AScriptBraceMatchTagger : ITagger<IClassificationTag>
	{
		private readonly ITextView _view;
		private readonly ITextBuffer _buffer;
		private readonly IClassificationTypeRegistryService _registry;

		private IClassificationType _type;
		private bool _typeLogged;

		private int _caret = -1;
		private int _lastOpen = -1;
		private int _lastClose = -1;

		private TemplateDocument _document;
		private ITextVersion _documentVersion;

		public AScriptBraceMatchTagger(ITextView textView, ITextBuffer buffer,
			IClassificationTypeRegistryService registry)
		{
			this._view = textView;
			this._buffer = buffer;
			this._registry = registry;

			this.UpdateCaret();
			this.PublishCaret();

			try
			{
				textView.Caret.PositionChanged += (sender, args) => this.OnCaretMoved();
			}
			catch (Exception ex)
			{
				AScriptLog.Write("配对括号（标签）监听光标失败：" + ex.Message);
			}

			try
			{
				buffer.Changed += (sender, args) => this.OnBufferChanged();
			}
			catch (Exception ex)
			{
				AScriptLog.Write("配对括号（标签）监听文本变化失败：" + ex.Message);
			}

			AScriptLog.Write("配对括号（标签）：已创建，光标 " + this._caret);
		}

		/// <summary>
		/// 标签变化时通知编辑器重新着色
		/// </summary>
		public event EventHandler<SnapshotSpanEventArgs> TagsChanged;

		public IEnumerable<ITagSpan<IClassificationTag>> GetTags(NormalizedSnapshotSpanCollection spans)
		{
			var result = new List<ITagSpan<IClassificationTag>>();
			try
			{
				this.UpdateCaret();

				ITextSnapshot snapshot = this._buffer != null ? this._buffer.CurrentSnapshot : null;
				if (snapshot == null) return result;

				int open;
				int close;
				TemplateDocument document = this.GetDocument(snapshot);
				if (document == null) return result;
				if (!ScriptBraceMatcher.TryFindMatch(document, this._caret, out open, out close)) return result;

				IClassificationType type = this.GetType();
				if (type == null) return result;

				AddTag(result, snapshot, open, type);
				AddTag(result, snapshot, close, type);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("配对括号（标签）计算失败：" + ex.Message);
			}
			return result;
		}

		/// <summary>
		/// 添加一个括号的标签
		/// </summary>
		private static void AddTag(List<ITagSpan<IClassificationTag>> result, ITextSnapshot snapshot,
			int position, IClassificationType type)
		{
			if (position < 0 || position >= snapshot.Length) return;
			result.Add(new TagSpan<IClassificationTag>(
				new SnapshotSpan(snapshot, position, 1), new ClassificationTag(type)));
		}

		/// <summary>
		/// <para>读取当前光标位置</para>
		/// <para>读取失败时保持原值，不影响其他功能</para>
		/// </summary>
		private void UpdateCaret()
		{
			try
			{
				if (this._view == null || this._view.Caret == null || this._view.Caret.Position == null) return;
				this._caret = this._view.Caret.Position.BufferPosition.Position;
			}
			catch (Exception)
			{
				// 读取光标失败时忽略
			}
		}

		/// <summary>
		/// <para>把光标位置写入共享状态</para>
		/// <para>分类器着色与标签器高亮使用同一个光标位置，两者的结果保持一致</para>
		/// </summary>
		private void PublishCaret()
		{
			try
			{
				if (this._buffer == null) return;
				AScriptBraceMatchStates.GetOrCreate(this._buffer).Refresh(this._caret);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("配对括号（标签）更新共享状态失败：" + ex.Message);
			}
		}

		/// <summary>
		/// 光标移动后重新着色
		/// </summary>
		private void OnCaretMoved()
		{
			this.UpdateCaret();
			this.PublishCaret();
			AScriptLog.Write("配对括号（标签）：光标移动到 " + this._caret);
			this.RaiseTagsChanged();
		}

		/// <summary>
		/// 文本变化后重新着色
		/// </summary>
		private void OnBufferChanged()
		{
			this.UpdateCaret();
			this.PublishCaret();
			this.RaiseTagsChanged();
		}

		/// <summary>
		/// 通知编辑器重新计算标签
		/// </summary>
		private void RaiseTagsChanged()
		{
			EventHandler<SnapshotSpanEventArgs> handler = this.TagsChanged;
			if (handler == null) return;
			try
			{
				ITextSnapshot snapshot = this._buffer != null ? this._buffer.CurrentSnapshot : null;
				if (snapshot == null) return;
				handler(this, new SnapshotSpanEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
			}
			catch (Exception ex)
			{
				AScriptLog.Write("配对括号（标签）通知重新着色失败：" + ex.Message);
			}
		}

		/// <summary>
		/// <para>获取解析后的模板文档</para>
		/// <para>文档未变化时复用上一次的结果</para>
		/// </summary>
		private TemplateDocument GetDocument(ITextSnapshot snapshot)
		{
			if (this._document != null && this._documentVersion != null
				&& this._documentVersion.Equals(snapshot.Version))
			{
				return this._document;
			}

			TemplateDocument document = null;
			try
			{
				string text = snapshot.GetText();
				if (!string.IsNullOrEmpty(text))
				{
					document = AScriptDocumentParser.Parse(this._buffer, text);
				}
			}
			catch (Exception ex)
			{
				AScriptLog.Write("配对括号（标签）文档解析失败：" + ex.Message);
			}

			this._document = document;
			this._documentVersion = snapshot.Version;
			return document;
		}

		/// <summary>
		/// <para>获取配对括号的分类类型</para>
		/// <para>优先使用编辑器内置的「括号配对第一层」分类类型，</para>
		/// <para>这样配对括号的颜色与 C# 等语言保持一致；</para>
		/// <para>内置的分类类型不可用时，使用扩展自己的分类类型</para>
		/// </summary>
		private IClassificationType GetType()
		{
			if (this._type != null) return this._type;
			if (this._registry == null) return null;

			string[] names = new[]
			{
				AScriptBraceMatching.BuiltInClassificationTypeName,
				AScriptBraceMatching.ClassificationTypeName
			};
			foreach (string name in names)
			{
				try
				{
					IClassificationType type = this._registry.GetClassificationType(name);
					if (type != null)
					{
						this._type = type;
						AScriptLog.Write("配对括号（标签）使用的分类类型：" + name);
						return type;
					}
				}
				catch (Exception ex)
				{
					AScriptLog.Write("获取分类类型 " + name + " 失败：" + ex.Message);
				}
			}

			if (!this._typeLogged)
			{
				this._typeLogged = true;
				AScriptLog.Write("配对括号（标签）分类类型尚未注册");
			}
			return null;
		}
	}
}
