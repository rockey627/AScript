using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Language.StandardClassification;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// AScript 模板的分类器提供者
	/// </summary>
	[Export(typeof(ITaggerProvider))]
	[ContentType(AScriptContentTypes.Template)]
	[TagType(typeof(ClassificationTag))]
	[Name("AScript 模板分类器")]
	internal sealed class AScriptClassifierProvider : ITaggerProvider
	{
		[Import]
		internal IClassificationTypeRegistryService ClassificationRegistry { get; set; }

		public ITagger<T> CreateTagger<T>(ITextBuffer buffer) where T : ITag
		{
			if (buffer == null) throw new ArgumentNullException("buffer");
			if (typeof(T) == typeof(ClassificationTag))
			{
				return (ITagger<T>)(object)new AScriptClassifier(buffer, this.ClassificationRegistry);
			}
			return null;
		}
	}

	/// <summary>
	/// <para>AScript 模板的分类器</para>
	/// <para>模板标记（${}、@{}、@* *@、指令）使用自定义分类类型，脚本内容使用内置分类类型</para>
	/// </summary>
	internal sealed class AScriptClassifier : ITagger<ClassificationTag>
	{
		private readonly Dictionary<string, IClassificationType> _types = new Dictionary<string, IClassificationType>(StringComparer.Ordinal);
		private ITextSnapshot _snapshot;

		public AScriptClassifier(ITextBuffer buffer, IClassificationTypeRegistryService registry)
		{
			if (registry != null)
			{
				this._types[AScriptClassificationTypeNames.TemplateExpression] = registry.GetClassificationType(AScriptClassificationTypeNames.TemplateExpression);
				this._types[AScriptClassificationTypeNames.TemplateScriptBlock] = registry.GetClassificationType(AScriptClassificationTypeNames.TemplateScriptBlock);
				this._types[AScriptClassificationTypeNames.TemplateComment] = registry.GetClassificationType(AScriptClassificationTypeNames.TemplateComment);
				this._types[AScriptClassificationTypeNames.TemplateDirective] = registry.GetClassificationType(AScriptClassificationTypeNames.TemplateDirective);
				this._types[PredefinedClassificationTypeNames.Keyword] = registry.GetClassificationType(PredefinedClassificationTypeNames.Keyword);
				this._types[PredefinedClassificationTypeNames.Identifier] = registry.GetClassificationType(PredefinedClassificationTypeNames.Identifier);
				this._types[PredefinedClassificationTypeNames.String] = registry.GetClassificationType(PredefinedClassificationTypeNames.String);
				this._types[PredefinedClassificationTypeNames.Number] = registry.GetClassificationType(PredefinedClassificationTypeNames.Number);
				this._types[PredefinedClassificationTypeNames.Comment] = registry.GetClassificationType(PredefinedClassificationTypeNames.Comment);
				this._types[PredefinedClassificationTypeNames.Operator] = registry.GetClassificationType(PredefinedClassificationTypeNames.Operator);
			}
		}

		public event EventHandler<SnapshotSpanEventArgs> TagsChanged
		{
			add { }
			remove { }
		}

		public IEnumerable<ITagSpan<ClassificationTag>> GetTags(NormalizedSnapshotSpanCollection spans)

		{
			if (spans.Count == 0) yield break;

			SnapshotSpan request = spans[0];
			ITextSnapshot snapshot = request.Snapshot;
			this._snapshot = snapshot;
			string text = snapshot.GetText();
			if (string.IsNullOrEmpty(text)) yield break;

			var document = TemplateDocument.Parse(text);
			int start = request.Start.Position;
			int end = request.End.Position;

			foreach (var region in document.Regions)
			{
				if (region.End <= start || region.Start >= end) continue;

				switch (region.Type)
				{
					case TemplateRegionType.Comment:
						yield return Tag(region.Start, region.Length, AScriptClassificationTypeNames.TemplateComment);
						break;

					case TemplateRegionType.Expression:
						yield return Tag(region.Start, 2, AScriptClassificationTypeNames.TemplateExpression);
						if (region.Length > 2)
						{
							yield return Tag(region.End - 1, 1, AScriptClassificationTypeNames.TemplateExpression);
						}
						foreach (var tag in ScriptTags(document, region))
						{
							yield return tag;
						}
						break;

					case TemplateRegionType.ScriptBlock:
						yield return Tag(region.Start, 2, AScriptClassificationTypeNames.TemplateScriptBlock);
						if (region.Length > 2)
						{
							yield return Tag(region.End - 1, 1, AScriptClassificationTypeNames.TemplateScriptBlock);
						}
						foreach (var tag in ScriptTags(document, region))
						{
							yield return tag;
						}
						break;

					case TemplateRegionType.Directive:
						{
							int directiveLength = GetDirectiveLength(document, region);
							yield return Tag(region.Start, 1 + directiveLength, AScriptClassificationTypeNames.TemplateDirective);
							foreach (var tag in ScriptTags(document, region))
							{
								yield return tag;
							}
							break;
						}

					case TemplateRegionType.ScriptLine:
						yield return Tag(region.Start, 1, AScriptClassificationTypeNames.TemplateScriptBlock);
						foreach (var tag in ScriptTags(document, region))
						{
							yield return tag;
						}
						break;
				}
			}
		}

		/// <summary>
		/// 指令的长度（指令名及其后的空白）
		/// </summary>
		private static int GetDirectiveLength(TemplateDocument document, TemplateRegion region)
		{
			string content = document.GetScriptText(region);
			int i = 0;
			while (i < content.Length && !char.IsWhiteSpace(content[i]) && content[i] != ';') i++;
			return i;
		}

		private IEnumerable<ITagSpan<ClassificationTag>> ScriptTags(TemplateDocument document, TemplateRegion region)
		{
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) yield break;
			foreach (var token in ScriptLexer.Tokenize(script, region.ContentStart))
			{
				string name = GetClassificationName(token.Kind);
				if (name == null) continue;
				var tag = Tag(token.Start, token.Length, name);
				if (tag != null) yield return tag;
			}
		}

		private static string GetClassificationName(ScriptTokenKind kind)
		{
			switch (kind)
			{
				case ScriptTokenKind.Keyword: return PredefinedClassificationTypeNames.Keyword;
				case ScriptTokenKind.Identifier: return PredefinedClassificationTypeNames.Identifier;
				case ScriptTokenKind.String: return PredefinedClassificationTypeNames.String;
				case ScriptTokenKind.Number: return PredefinedClassificationTypeNames.Number;
				case ScriptTokenKind.Comment: return PredefinedClassificationTypeNames.Comment;
				case ScriptTokenKind.Operator: return PredefinedClassificationTypeNames.Operator;
				default: return null;
			}
		}

		private ITagSpan<ClassificationTag> Tag(int start, int length, string classificationName)
		{
			IClassificationType type;
			if (!this._types.TryGetValue(classificationName, out type) || type == null) return null;
			ITextSnapshot snapshot = this._snapshot;
			if (snapshot == null) return null;
			if (start < 0 || length <= 0 || start + length > snapshot.Length) return null;
			return new TagSpan<ClassificationTag>(new SnapshotSpan(snapshot, start, length), new ClassificationTag(type));
		}
	}
}
