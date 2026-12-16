using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Adornments;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// AScript 模板快速提示源提供者
	/// </summary>
	[Export(typeof(IAsyncQuickInfoSourceProvider))]
	[Name("AScriptTemplateQuickInfoSource")]
	[ContentType(AScriptContentTypes.Template)]
	internal sealed class AScriptQuickInfoSourceProvider : IAsyncQuickInfoSourceProvider
	{
		public IAsyncQuickInfoSource TryCreateQuickInfoSource(ITextBuffer buffer)
		{
			if (buffer == null) return null;
			return new AScriptQuickInfoSource(buffer);
		}
	}

	/// <summary>
	/// <para>AScript 脚本文件（.as）的快速提示源提供者</para>
	/// <para>悬停提示的行为与模板的脚本块中一致</para>
	/// </summary>
	[Export(typeof(IAsyncQuickInfoSourceProvider))]
	[Name("AScriptScriptQuickInfoSource")]
	[ContentType(AScriptContentTypes.Script)]
	internal sealed class AScriptScriptQuickInfoSourceProvider : IAsyncQuickInfoSourceProvider
	{
		public IAsyncQuickInfoSource TryCreateQuickInfoSource(ITextBuffer buffer)
		{
			if (buffer == null) return null;
			return new AScriptQuickInfoSource(buffer);
		}
	}

	/// <summary>
	/// <para>AScript 模板的快速提示（悬停）源</para>
	/// <para>脚本块、表达式的说明只在停留在 @{ }、${ } 等标记上时提示，脚本内容中提示变量、类型等信息</para>
	/// </summary>
	internal sealed class AScriptQuickInfoSource : IAsyncQuickInfoSource
	{
		private readonly ITextBuffer _buffer;

		public AScriptQuickInfoSource(ITextBuffer buffer)
		{
			this._buffer = buffer;
		}

		public void Dispose()
		{
		}

		public Task<QuickInfoItem> GetQuickInfoItemAsync(IAsyncQuickInfoSession session, CancellationToken token)
		{
			ITrackingPoint trackingPoint = session.GetTriggerPoint(this._buffer);
			if (trackingPoint == null) return Task.FromResult<QuickInfoItem>(null);

			SnapshotPoint? point = trackingPoint.GetPoint(this._buffer.CurrentSnapshot);
			if (!point.HasValue) return Task.FromResult<QuickInfoItem>(null);

			SnapshotPoint snapshotPoint = point.Value;
			ITextSnapshot snapshot = snapshotPoint.Snapshot;
			string text = snapshot.GetText();

			var document = AScriptDocumentParser.Parse(this._buffer, text);
			if (document == null) return Task.FromResult<QuickInfoItem>(null);
			var hover = TemplateHover.GetHover(document, snapshotPoint.Position);
			if (hover == null || string.IsNullOrEmpty(hover.Description)) return Task.FromResult<QuickInfoItem>(null);

			int start = hover.Start;
			int length = hover.Length;
			if (start < 0 || length <= 0 || start + length > snapshot.Length)
			{
				start = snapshotPoint.Position;
				length = 1;
			}

			ITrackingSpan span = snapshot.CreateTrackingSpan(start, length, SpanTrackingMode.EdgeInclusive);
			object content = new ContainerElement(ContainerElementStyle.Wrapped, ClassifiedTextElement.CreatePlainText(hover.Description));
			return Task.FromResult(new QuickInfoItem(span, content));
		}
	}
}
