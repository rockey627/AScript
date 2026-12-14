using System;
using System.Collections.Generic;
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
	/// <para>AScript 模板的快速提示（悬停）源</para>
	/// <para>对模板标记、模板指令、关键字、内置对象和变量给出说明</para>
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

			string description = GetDescription(point.Value);
			if (string.IsNullOrEmpty(description)) return Task.FromResult<QuickInfoItem>(null);

			ITextSnapshot snapshot = point.Value.Snapshot;
			int start = point.Value.Position;
			int length = 1;
			string word = GetWordAt(snapshot.GetText(), start);
			if (!string.IsNullOrEmpty(word))
			{
				int index = snapshot.GetText().IndexOf(word, start, StringComparison.Ordinal);
				if (index >= 0)
				{
					start = index;
					length = word.Length;
				}
			}

			ITrackingSpan span = snapshot.CreateTrackingSpan(start, length, SpanTrackingMode.EdgeInclusive);
			object content = new ContainerElement(ContainerElementStyle.Wrapped, ClassifiedTextElement.CreatePlainText(description));
			return Task.FromResult(new QuickInfoItem(span, content));
		}

		/// <summary>
		/// 获取光标位置的说明
		/// </summary>
		private static string GetDescription(SnapshotPoint point)
		{
			string text = point.Snapshot.GetText();
			var document = TemplateDocument.Parse(text);
			var region = document.FindRegion(point.Position);
			if (region == null) return null;

			switch (region.Type)
			{
				case TemplateRegionType.Comment:
					return "模板注释块：@* ... *@，注释块中的内容在生成代码时被丢弃";
				case TemplateRegionType.Expression:
					return "模板表达式：${ ... }，表达式的结果被写入输出流";
				case TemplateRegionType.ScriptBlock:
					return region.BlockEnd == ')'
						? "模板脚本块：@ ( ... )，括号内为 AScript 脚本"
						: "模板脚本块：@{ ... }，花括号内为 AScript 脚本";
				case TemplateRegionType.Directive:
					return GetDirectiveDescription(document, region);
			}

			// 脚本中的符号
			string word = GetWordAt(text, point.Position);
			if (string.IsNullOrEmpty(word)) return null;
			return GetSymbolDescription(document, region, point.Position, word);
		}

		private static string GetDirectiveDescription(TemplateDocument document, TemplateRegion region)
		{
			string content = document.GetScriptText(region);
			if (content.StartsWith("using", StringComparison.Ordinal))
				return "@using 引入命名空间，例如：@using System.Text;";
			if (content.StartsWith("parameter", StringComparison.Ordinal))
				return "@parameter 声明模板参数，例如：@parameter name string;";
			if (content.StartsWith("context", StringComparison.Ordinal))
				return "@context 声明模板上下文对象，例如：@context ctx MyContext;";
			return null;
		}

		private static string GetSymbolDescription(TemplateDocument document, TemplateRegion region, int position, string word)
		{
			foreach (var symbol in AScriptSymbols.Builtins)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return symbol.Description;
				}
			}
			foreach (var symbol in AScriptSymbols.Keywords)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return "关键字：" + symbol.Description;
				}
			}
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return "类型：" + symbol.Description;
				}
			}

			var variables = ScriptVariableScanner.ScanDirectives(document);
			if (region.Type == TemplateRegionType.ScriptBlock || region.Type == TemplateRegionType.ScriptLine)
			{
				variables.AddRange(ScriptVariableScanner.ScanLocals(document.GetScriptText(region), position - region.ContentStart));
			}
			foreach (var variable in variables)
			{
				if (!string.Equals(variable.Name, word, StringComparison.Ordinal)) continue;
				return variable.TypeName == null
					? variable.Description
					: variable.Description + "：" + variable.TypeName;
			}
			return null;
		}

		/// <summary>
		/// 获取指定位置所在的标识符
		/// </summary>
		private static string GetWordAt(string text, int position)
		{
			if (position < 0 || position >= text.Length) return null;
			if (!IsIdentifierChar(text[position]) && position > 0 && !IsIdentifierChar(text[position - 1])) return null;

			int start = position;
			while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
			int end = position;
			while (end < text.Length && IsIdentifierChar(text[end])) end++;
			if (end <= start) return null;
			return text.Substring(start, end - start);
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
