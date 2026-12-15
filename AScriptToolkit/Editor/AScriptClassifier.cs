using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Language.StandardClassification;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>AScript 模板的分类器提供者</para>
	/// <para>编辑器的着色管线通过 IClassifierProvider 获取分类器，
	/// 由平台的 ClassifierTaggerProvider 汇总后再转换为 ClassificationTag 上色</para>
	/// </summary>
	[Export(typeof(IClassifierProvider))]
	[ContentType(AScriptContentTypes.Template)]
	[Name("AScript 模板分类器")]
	internal sealed class AScriptClassifierProvider : IClassifierProvider
	{
		[Import]
		public IClassificationTypeRegistryService ClassificationTypeRegistryService { get; set; }

		public IClassifier GetClassifier(ITextBuffer buffer)
		{
			if (buffer == null) throw new ArgumentNullException("buffer");
			AScriptLog.Write("创建分类器，分类类型注册表 = " +
				(this.ClassificationTypeRegistryService == null ? "null" : "已加载"));
			return new AScriptClassifier(buffer, this.ClassificationTypeRegistryService);
		}
	}

	/// <summary>
	/// <para>AScript 模板的分类器</para>
	/// <para>脚本内容使用编辑器内置的分类类型（关键字、字符串、数字、注释、运算符、标识符、类型），</para>
	/// <para>因此颜色与 C# 代码保持一致；模板标记 @{ }、${ } 使用关键字类型，显示为蓝色</para>
	/// <para>控制流关键字（if、else、for、return 等）使用 C# 的 "keyword - control"，</para>
	/// <para>方法名使用 C# 的 "method name"，颜色随用户在 C# 颜色设置中的改动同步变化</para>
	/// </summary>
	internal sealed class AScriptClassifier : IClassifier
	{
		private readonly IClassificationTypeRegistryService _registry;
		private readonly Dictionary<TemplateClassificationKind, IClassificationType> _types =
			new Dictionary<TemplateClassificationKind, IClassificationType>();

		private ITextSnapshot _snapshot;
		private ITextVersion _snapshotVersion;
		private List<TemplateClassificationSpan> _spans;

		public AScriptClassifier(ITextBuffer buffer, IClassificationTypeRegistryService registry)
		{
			this._registry = registry;
		}

		/// <summary>
		/// 文档变化时由编辑器重新请求分类结果，因此不需要主动触发事件
		/// </summary>
		public event EventHandler<ClassificationChangedEventArgs> ClassificationChanged
		{
			add { }
			remove { }
		}

		public IList<ClassificationSpan> GetClassificationSpans(SnapshotSpan span)
		{
			var result = new List<ClassificationSpan>();
			ITextSnapshot snapshot = span.Snapshot;
			if (snapshot == null) return result;

			List<TemplateClassificationSpan> spans = this.GetSpans(snapshot);
			if (spans == null) return result;

			int start = span.Start.Position;
			int end = span.End.Position;

			foreach (TemplateClassificationSpan item in spans)
			{
				if (item.Start + item.Length <= start) continue;
				if (item.Start >= end) continue;
				if (item.Start < 0 || item.Length <= 0 || item.Start + item.Length > snapshot.Length) continue;

				IClassificationType type = this.GetClassificationType(item.Kind);
				if (type == null) continue;

				result.Add(new ClassificationSpan(
					new SnapshotSpan(snapshot, item.Start, item.Length), type));
			}

			return result;
		}

		/// <summary>
		/// <para>计算整篇文档的着色跨度</para>
		/// <para>文档未变化时复用上一次的结果</para>
		/// </summary>
		private List<TemplateClassificationSpan> GetSpans(ITextSnapshot snapshot)
		{
			if (this._snapshot != null && this._snapshotVersion != null
				&& this._snapshotVersion.Equals(snapshot.Version)
				&& this._spans != null)
			{
				return this._spans;
			}

			List<TemplateClassificationSpan> spans = null;
			try
			{
				string text = snapshot.GetText();
				if (!string.IsNullOrEmpty(text))
				{
					var document = TemplateDocument.Parse(text);
					spans = TemplateClassifier.GetClassifications(document);
				}
			}
			catch (Exception ex)
			{
				AScriptLog.Write("着色计算失败：" + ex.Message);
			}

			this._snapshot = snapshot;
			this._snapshotVersion = snapshot.Version;
			this._spans = spans;
			return spans;
		}

		/// <summary>
		/// <para>获取分类类型</para>
		/// <para>分类类型由编辑器注册，注册时机可能晚于分类器的创建，因此按需解析</para>
		/// </summary>
		private IClassificationType GetClassificationType(TemplateClassificationKind kind)
		{
			IClassificationType type;
			if (this._types.TryGetValue(kind, out type)) return type;

			type = null;
			string[] names = GetClassificationNames(kind);
			if (names != null && this._registry != null)
			{
				foreach (string name in names)
				{
					try
					{
						type = this._registry.GetClassificationType(name);
					}
					catch (Exception ex)
					{
						AScriptLog.Write("获取分类类型失败：" + name + "，" + ex.Message);
					}
					if (type != null) break;
				}
			}
			if (type != null) this._types[kind] = type;
			return type;
		}

		/// <summary>
		/// <para>着色种类对应的编辑器分类类型</para>
		/// <para>控制流关键字与方法名使用 Roslyn（C# 编译器）的分类类型，</para>
		/// <para>这样颜色与用户在「工具 &gt; 选项 &gt; 文本编辑器 &gt; C#」中设置的完全一致</para>
		/// </summary>
		private static string[] GetClassificationNames(TemplateClassificationKind kind)
		{
			switch (kind)
			{
				case TemplateClassificationKind.Keyword:
					return new[] { PredefinedClassificationTypeNames.Keyword };
				case TemplateClassificationKind.ControlKeyword:
					// C# 的控制流关键字：keyword - control（找不到时退回普通关键字）
					return new[] { "keyword - control", PredefinedClassificationTypeNames.Keyword };
				case TemplateClassificationKind.Method:
					// C# 的方法名：method name（找不到时退回标识符）
					return new[] { "method name", PredefinedClassificationTypeNames.Identifier };
				case TemplateClassificationKind.Identifier:
					return new[] { PredefinedClassificationTypeNames.Identifier };
				case TemplateClassificationKind.String:
					return new[] { PredefinedClassificationTypeNames.String };
				case TemplateClassificationKind.Number:
					return new[] { PredefinedClassificationTypeNames.Number };
				case TemplateClassificationKind.Comment:
					return new[] { PredefinedClassificationTypeNames.Comment };
				case TemplateClassificationKind.Operator:
					return new[] { PredefinedClassificationTypeNames.Operator };
				case TemplateClassificationKind.Type:
					return new[] { PredefinedClassificationTypeNames.Type };
				default:
					return null;
			}
		}
	}
}
