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
		public IClassificationTypeRegistryService ClassificationRegistry { get; set; }

		public ITagger<T> CreateTagger<T>(ITextBuffer buffer) where T : ITag
		{
			if (buffer == null) throw new ArgumentNullException("buffer");
			if (typeof(T) == typeof(ClassificationTag))
			{
				AScriptLog.Write("创建分类器，分类类型注册表 = " + (this.ClassificationRegistry == null ? "null" : "已加载"));
				return (ITagger<T>)(object)new AScriptClassifier(buffer, this.ClassificationRegistry);
			}
			return null;
		}
	}

	/// <summary>
	/// <para>AScript 模板的分类器</para>
	/// <para>脚本内容使用编辑器内置的分类类型（关键字、字符串、数字、注释、运算符、标识符、类型），</para>
	/// <para>因此颜色与 C# 代码保持一致；模板标记 @{ }、${ } 使用关键字类型，显示为蓝色</para>
	/// </summary>
	internal sealed class AScriptClassifier : ITagger<ClassificationTag>
	{
		private readonly Dictionary<string, IClassificationType> _types = new Dictionary<string, IClassificationType>(StringComparer.Ordinal);
		private readonly IClassificationTypeRegistryService _registry;
		private ITextSnapshot _snapshot;
		private bool _logged;

		public AScriptClassifier(ITextBuffer buffer, IClassificationTypeRegistryService registry)
		{
			this._registry = registry;
		}

		/// <summary>
		/// <para>解析分类类型</para>
		/// <para>分类类型由编辑器注册，注册时机可能晚于分类器的创建，因此按需解析</para>
		/// </summary>
		private void EnsureTypes()
		{
			if (this._registry == null) return;
			foreach (TemplateClassificationKind kind in Enum.GetValues(typeof(TemplateClassificationKind)))
			{
				string name = GetClassificationName(kind);
				if (name == null || this._types.ContainsKey(name)) continue;
				try
				{
					IClassificationType type = this._registry.GetClassificationType(name);
					if (type != null) this._types[name] = type;
				}
				catch (Exception)
				{
					// 取不到分类类型时忽略，下次着色时重试
				}
			}
			if (!this._logged)
			{
				this._logged = true;
				AScriptLog.Write("已解析的分类类型：" + string.Join(",", this._types.Keys));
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

			ITextSnapshot snapshot = spans[0].Snapshot;
			this._snapshot = snapshot;
			this.EnsureTypes();
			string text = snapshot.GetText();
			if (string.IsNullOrEmpty(text)) yield break;

			var document = TemplateDocument.Parse(text);
			List<TemplateClassificationSpan> classifications;
			try
			{
				classifications = TemplateClassifier.GetClassifications(document);
			}
			catch (Exception ex)
			{
				AScriptLog.Write("着色计算失败：" + ex.Message);
				yield break;
			}

			foreach (var request in spans)
			{
				int start = request.Start.Position;
				int end = request.End.Position;

				foreach (var classification in classifications)
				{
					if (classification.Start + classification.Length <= start) continue;
					if (classification.Start >= end) continue;
					var tag = Tag(classification.Start, classification.Length, GetClassificationName(classification.Kind));
					if (tag != null) yield return tag;
				}
			}
		}

		/// <summary>
		/// 着色种类对应的编辑器分类类型
		/// </summary>
		private static string GetClassificationName(TemplateClassificationKind kind)
		{
			switch (kind)
			{
				case TemplateClassificationKind.Keyword: return PredefinedClassificationTypeNames.Keyword;
				case TemplateClassificationKind.Identifier: return PredefinedClassificationTypeNames.Identifier;
				case TemplateClassificationKind.String: return PredefinedClassificationTypeNames.String;
				case TemplateClassificationKind.Number: return PredefinedClassificationTypeNames.Number;
				case TemplateClassificationKind.Comment: return PredefinedClassificationTypeNames.Comment;
				case TemplateClassificationKind.Operator: return PredefinedClassificationTypeNames.Operator;
				case TemplateClassificationKind.Type: return PredefinedClassificationTypeNames.Type;
				default: return null;
			}
		}

		private ITagSpan<ClassificationTag> Tag(int start, int length, string classificationName)
		{
			if (classificationName == null) return null;
			IClassificationType type;
			if (!this._types.TryGetValue(classificationName, out type) || type == null) return null;
			ITextSnapshot snapshot = this._snapshot;
			if (snapshot == null) return null;
			if (start < 0 || length <= 0 || start + length > snapshot.Length) return null;
			return new TagSpan<ClassificationTag>(new SnapshotSpan(snapshot, start, length), new ClassificationTag(type));
		}
	}
}
