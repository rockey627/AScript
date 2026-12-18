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
		/// <summary>
		/// 文档工厂服务，用于取得当前文档的路径
		/// </summary>
		[Import]
		internal ITextDocumentFactoryService TextDocumentFactoryService { get; set; }

		public IAsyncQuickInfoSource TryCreateQuickInfoSource(ITextBuffer buffer)
		{
			if (buffer == null) return null;
			return new AScriptQuickInfoSource(buffer, this.TextDocumentFactoryService);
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
		/// <summary>
		/// 文档工厂服务，用于取得当前文档的路径
		/// </summary>
		[Import]
		internal ITextDocumentFactoryService TextDocumentFactoryService { get; set; }

		public IAsyncQuickInfoSource TryCreateQuickInfoSource(ITextBuffer buffer)
		{
			if (buffer == null) return null;
			return new AScriptQuickInfoSource(buffer, this.TextDocumentFactoryService);
		}
	}

	/// <summary>
	/// <para>AScript 模板的快速提示（悬停）源</para>
	/// <para>脚本块、表达式的说明只在停留在 @{ }、${ } 等标记上时提示，脚本内容中提示变量、类型等信息</para>
	/// </summary>
	internal sealed class AScriptQuickInfoSource : IAsyncQuickInfoSource
	{
		private readonly ITextBuffer _buffer;
		private readonly ITextDocumentFactoryService _documentFactoryService;
		private string _documentPath;

		public AScriptQuickInfoSource(ITextBuffer buffer, ITextDocumentFactoryService documentFactoryService)
		{
			this._buffer = buffer;
			this._documentFactoryService = documentFactoryService;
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

			// 解析文档与扫描项目都要花时间，放到后台线程执行，
			// 否则会占用 VS 的界面线程，表现为界面卡住
			return Task.Run(() => CreateQuickInfo(snapshot, snapshotPoint.Position, token));
		}

		/// <summary>
		/// <para>生成悬停提示</para>
		/// <para>整个过程都在后台线程中完成，任何异常都不会影响 VS</para>
		/// </summary>
		private QuickInfoItem CreateQuickInfo(ITextSnapshot snapshot, int position, CancellationToken token)
		{
			try
			{
				if (token.IsCancellationRequested) return null;
				string text = snapshot.GetText();
				if (string.IsNullOrEmpty(text)) return null;

				// 记录当前文档所属的项目：当前项目中的类型只有知道项目之后才能找到
				UpdateProjectInfo();

				var document = AScriptDocumentParser.Parse(this._buffer, text);
				if (document == null) return null;

				var hover = TemplateHover.GetHover(document, position);
				if (hover == null || string.IsNullOrEmpty(hover.Description)) return null;

				int start = hover.Start;
				int length = hover.Length;
				if (start < 0 || length <= 0 || start + length > snapshot.Length)
				{
					start = position;
					length = 1;
				}

				ITrackingSpan span = snapshot.CreateTrackingSpan(start, length, SpanTrackingMode.EdgeInclusive);
				object content = new ContainerElement(ContainerElementStyle.Wrapped,
					ClassifiedTextElement.CreatePlainText(hover.Description));
				return new QuickInfoItem(span, content);
			}
			catch (Exception ex)
			{
				// 悬停提示出错时不能影响 VS 的正常使用
				AScriptLog.Write("获取悬停提示失败：" + ex.Message);
				return null;
			}
		}

		/// <summary>
		/// <para>根据当前文档的路径确定所属项目</para>
		/// <para>悬停提示中当前项目的类型（例如 Order）需要用到项目中的源文件</para>
		/// </summary>
		private void UpdateProjectInfo()
		{
			try
			{
				if (this._buffer == null) return;
				if (this._documentFactoryService == null) return;
				ITextDocument document;
				if (!this._documentFactoryService.TryGetTextDocument(this._buffer, out document)) return;
				string path = document.FilePath;
				if (string.IsNullOrEmpty(path)) return;
				bool changed = !string.Equals(path, this._documentPath, StringComparison.OrdinalIgnoreCase);
				this._documentPath = path;
				// 每次都激活文档所属的项目范围：多个模板文件同时打开时，
				// 保证当前文档看到的是自己项目里的类型（不同项目可能有同名类型）
				TemplateProjectInfo.SetDocumentPath(path);
				if (changed)
				{
					// 只扫描源文件：悬停提示不需要磁盘上的程序集，
					// 加载程序集会占用 VS 进程的程序集加载锁，容易让界面卡住
					TemplateProjectInfo.WarmUpSource();
					AScriptLog.Write("悬停提示 - 当前文档：" + path);
				}
			}
			catch (Exception ex)
			{
				AScriptLog.Write("获取当前项目信息失败：" + ex.Message);
			}
		}
	}
}
