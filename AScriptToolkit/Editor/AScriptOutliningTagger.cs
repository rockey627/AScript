using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>折叠区域的标签器提供者</para>
	/// <para>编辑器通过 ITaggerProvider&lt;IOutliningRegionTag&gt; 收集可以折叠的区域，</para>
	/// <para>与编辑器自身的代码折叠（结构化标签）使用同一套机制</para>
	/// </summary>
	[Export(typeof(ITaggerProvider))]
	[ContentType(AScriptContentTypes.Template)]
	[TagType(typeof(IOutliningRegionTag))]
	[Name("AScriptOutliningTaggerProvider")]
	internal sealed class AScriptOutliningTaggerProvider : ITaggerProvider
	{
		/// <summary>
		/// <para>创建标签器</para>
		/// <para>标签器的类型由导出的 TagType 指定，这里只处理折叠区域标签</para>
		/// </summary>
		public ITagger<T> CreateTagger<T>(ITextBuffer buffer) where T : ITag
		{
			if (typeof(T) != typeof(IOutliningRegionTag)) return null;
			if (buffer == null) return null;
			var tagger = new AScriptOutliningTagger(buffer);
			return (ITagger<T>)(object)tagger;
		}
	}

	/// <summary>
	/// <para>AScript 脚本文件（.as）的折叠标签器提供者</para>
	/// <para>脚本文件中的注释与代码块同样可以折叠</para>
	/// </summary>
	[Export(typeof(ITaggerProvider))]
	[ContentType(AScriptContentTypes.Script)]
	[TagType(typeof(IOutliningRegionTag))]
	[Name("AScriptScriptOutliningTaggerProvider")]
	internal sealed class AScriptScriptOutliningTaggerProvider : ITaggerProvider
	{
		public ITagger<T> CreateTagger<T>(ITextBuffer buffer) where T : ITag
		{
			if (typeof(T) != typeof(IOutliningRegionTag)) return null;
			if (buffer == null) return null;
			var tagger = new AScriptOutliningTagger(buffer);
			return (ITagger<T>)(object)tagger;
		}
	}

	/// <summary>
	/// <para>折叠区域的标签器</para>
	/// <para>模板中的多行脚本块（@{ ... }、@( ... )）与表达式（${ ... }）可以折叠，</para>
	/// <para>脚本内容中的多行注释与代码块也可以折叠</para>
	/// </summary>
	internal sealed class AScriptOutliningTagger : ITagger<IOutliningRegionTag>
	{
		private readonly ITextBuffer _buffer;

		private TemplateDocument _document;
		private ITextVersion _documentVersion;

		public AScriptOutliningTagger(ITextBuffer buffer)
		{
			this._buffer = buffer;
			try
			{
				buffer.Changed += (sender, args) => this.RaiseTagsChanged();
			}
			catch (Exception)
			{
				// 监听文本变化失败时不影响其他功能
			}
		}

		/// <summary>
		/// 折叠区域变化时通知编辑器
		/// </summary>
		public event EventHandler<SnapshotSpanEventArgs> TagsChanged;

		public IEnumerable<ITagSpan<IOutliningRegionTag>> GetTags(NormalizedSnapshotSpanCollection spans)
		{
			var result = new List<ITagSpan<IOutliningRegionTag>>();
			try
			{
				ITextSnapshot snapshot = this._buffer != null ? this._buffer.CurrentSnapshot : null;
				if (snapshot == null) return result;

				TemplateDocument document = this.GetDocument(snapshot);
				if (document == null) return result;

				foreach (TemplateFoldingRegion region in TemplateFolding.GetFoldingRegions(document))
				{
					if (region.Start < 0 || region.Length <= 0) continue;
					if (region.Start + region.Length > snapshot.Length) continue;

					var tag = new OutliningRegionTag(region.CollapsedForm, region.HintForm);
					result.Add(new TagSpan<IOutliningRegionTag>(
						new SnapshotSpan(snapshot, region.Start, region.Length), tag));
				}
			}
			catch (Exception)
			{
				// 计算折叠区域失败时不影响编辑器的其他功能
			}
			return result;
		}

		/// <summary>
		/// <para>通知编辑器重新计算折叠区域</para>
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
			catch (Exception)
			{
				// 忽略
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
			catch (Exception)
			{
				// 解析失败时忽略
			}

			this._document = document;
			this._documentVersion = snapshot.Version;
			return document;
		}
	}
}
