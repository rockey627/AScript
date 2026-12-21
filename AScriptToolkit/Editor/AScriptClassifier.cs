using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Threading;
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
		/// <summary>
		/// 同一个缓冲区只创建一个分类器，否则编辑器订阅的事件可能落在另一个实例上
		/// </summary>
		private readonly ConditionalWeakTable<ITextBuffer, AScriptClassifier> _classifiers =
			new ConditionalWeakTable<ITextBuffer, AScriptClassifier>();

		[Import]
		public IClassificationTypeRegistryService ClassificationTypeRegistryService { get; set; }

		public IClassifier GetClassifier(ITextBuffer buffer)
		{
			if (buffer == null) throw new ArgumentNullException("buffer");
			AScriptClassifier classifier = this._classifiers.GetValue(buffer,
				b => new AScriptClassifier(b, this.ClassificationTypeRegistryService));
			AScriptLog.Write("取得分类器，分类类型注册表 = " +
				(this.ClassificationTypeRegistryService == null ? "null" : "已加载"));
			return classifier;
		}
	}

	/// <summary>
	/// <para>AScript 脚本文件（.as）的分类器提供者</para>
	/// <para>着色行为与模板的脚本块中一致</para>
	/// </summary>
	[Export(typeof(IClassifierProvider))]
	[ContentType(AScriptContentTypes.Script)]
	[Name("AScript 脚本分类器")]
	internal sealed class AScriptScriptClassifierProvider : IClassifierProvider
	{
		/// <summary>
		/// 同一个缓冲区只创建一个分类器，否则编辑器订阅的事件可能落在另一个实例上
		/// </summary>
		private readonly ConditionalWeakTable<ITextBuffer, AScriptClassifier> _classifiers =
			new ConditionalWeakTable<ITextBuffer, AScriptClassifier>();

		[Import]
		public IClassificationTypeRegistryService ClassificationTypeRegistryService { get; set; }

		public IClassifier GetClassifier(ITextBuffer buffer)
		{
			if (buffer == null) throw new ArgumentNullException("buffer");
			return this._classifiers.GetValue(buffer,
				b => new AScriptClassifier(b, this.ClassificationTypeRegistryService));
		}
	}

	/// <summary>
	/// <para>AScript 模板的分类器</para>
	/// <para>脚本内容使用编辑器内置的分类类型（关键字、字符串、数字、注释、运算符、标识符、类型），</para>
	/// <para>因此颜色与 C# 代码保持一致；模板标记 @{ }、${ } 使用关键字类型，显示为蓝色</para>
	/// <para>控制流关键字（if、else、for、return 等）使用 C# 的 "keyword - control"，</para>
	/// <para>方法名使用 C# 的 "method name"，颜色随用户在 C# 颜色设置中的改动同步变化</para>
	/// </summary>
	internal sealed class AScriptClassifier : IAccurateClassifier
	{
		private readonly IClassificationTypeRegistryService _registry;
		private readonly Dictionary<TemplateClassificationKind, IClassificationType> _types =
			new Dictionary<TemplateClassificationKind, IClassificationType>();

		private readonly ITextBuffer _buffer;
		private readonly AScriptBraceMatchState _braceState;

		private ITextSnapshot _snapshot;
		private ITextVersion _snapshotVersion;
		private List<TemplateClassificationSpan> _spans;
		private TemplateDocument _document;
		private ITextVersion _documentVersion;
		private IClassificationType _braceMatchType;
		private bool _lastHasBrace;
		private int _lastBraceOpen = -1;
		private int _lastBraceClose = -1;
		private int _lastCaret = -2;
		private bool _braceTypeLogged;

		public AScriptClassifier(ITextBuffer buffer, IClassificationTypeRegistryService registry)
		{
			this._registry = registry;
			this._buffer = buffer;
			// 与视图共用同一份配对括号状态，光标移动时通知分类器重新着色
			this._braceState = AScriptBraceMatchStates.GetOrCreate(buffer);
			this._braceState.Attach(this);
		}

		/// <summary>
		/// <para>分类结果发生变化时通知编辑器重新着色</para>
		/// <para>文档变化由编辑器自行触发，光标移动（配对括号变化）需要主动通知</para>
		/// </summary>
		public event EventHandler<ClassificationChangedEventArgs> ClassificationChanged;

		/// <summary>
		/// 通知编辑器重新计算着色结果（配对括号随光标移动而变化）
		/// </summary>
		public void RaiseClassificationChanged()
		{
			EventHandler<ClassificationChangedEventArgs> handler = this.ClassificationChanged;
			if (handler == null) return;
			ITextSnapshot snapshot = this._buffer != null ? this._buffer.CurrentSnapshot : null;
			if (snapshot == null) return;
			handler(this, new ClassificationChangedEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
		}

		public IList<ClassificationSpan> GetClassificationSpans(SnapshotSpan span)
		{
			var result = new List<ClassificationSpan>();
			ITextSnapshot snapshot = span.Snapshot;
			if (snapshot == null) return result;

			this.AddSpans(result, snapshot, span.Start.Position, span.End.Position, false);
			return result;
		}

		/// <summary>
		/// <para>返回整个文档的着色结果</para>
		/// <para>编辑器使用这个接口获取全部着色结果，配对括号的位置不会被请求的范围限制</para>
		/// </summary>
		public IList<ClassificationSpan> GetAllClassificationSpans(SnapshotSpan span, CancellationToken cancellationToken)
		{
			var result = new List<ClassificationSpan>();
			ITextSnapshot snapshot = span.Snapshot;
			if (snapshot == null) return result;

			this.AddSpans(result, snapshot, 0, snapshot.Length, true);
			return result;
		}

		/// <summary>
		/// <para>计算着色结果</para>
		/// <para>配对括号的位置使用专门的分类类型着色</para>
		/// </summary>
		private void AddSpans(List<ClassificationSpan> result, ITextSnapshot snapshot, int start, int end, bool all)
		{
			List<TemplateClassificationSpan> spans = this.GetSpans(snapshot);

			// 光标所在括号的配对位置（两个位置都用专门的分类类型着色）
			int braceOpen = -1;
			int braceClose = -1;
			bool hasBrace = false;
			TemplateDocument document = this.GetDocument(snapshot);
			if (document != null && this._braceState != null)
			{
				hasBrace = ScriptBraceMatcher.TryFindMatch(document, this._braceState.CaretPosition,
					out braceOpen, out braceClose);
			}
			this.LogBraceMatch(hasBrace, braceOpen, braceClose);

			if (spans != null)
			{
				foreach (TemplateClassificationSpan item in spans)
				{
					if (!all)
					{
						if (item.Start + item.Length <= start) continue;
						if (item.Start >= end) continue;
					}
					if (item.Start < 0 || item.Length <= 0 || item.Start + item.Length > snapshot.Length) continue;
					// 配对括号的位置单独着色
					if (hasBrace && (item.Start == braceOpen || item.Start == braceClose)) continue;

					IClassificationType type = this.GetClassificationType(item.Kind);
					if (type == null) continue;

					result.Add(new ClassificationSpan(
						new SnapshotSpan(snapshot, item.Start, item.Length), type));
				}
			}

			if (hasBrace)
			{
				IClassificationType braceType = this.GetBraceMatchType();
				if (braceType != null)
				{
					AddBraceMatch(result, snapshot, braceOpen, braceType, all ? 0 : start, all ? snapshot.Length : end);
					AddBraceMatch(result, snapshot, braceClose, braceType, all ? 0 : start, all ? snapshot.Length : end);
				}
			}
		}

		/// <summary>
		/// <para>记录配对括号的变化，便于排查高亮是否生效</para>
		/// </summary>
		private void LogBraceMatch(bool hasBrace, int braceOpen, int braceClose)
		{
			int caret = this._braceState == null ? -1 : this._braceState.CaretPosition;
			if (this._lastCaret == caret && this._lastHasBrace == hasBrace
				&& this._lastBraceOpen == braceOpen && this._lastBraceClose == braceClose) return;
			this._lastCaret = caret;
			this._lastHasBrace = hasBrace;
			this._lastBraceOpen = braceOpen;
			this._lastBraceClose = braceClose;
			AScriptLog.Write("配对括号（着色）：" + (hasBrace ? braceOpen + " - " + braceClose : "无")
				+ "（光标 " + caret + "）");
		}

		/// <summary>
		/// 添加一个配对括号的着色跨度
		/// </summary>
		private static void AddBraceMatch(List<ClassificationSpan> result, ITextSnapshot snapshot, int position,
			IClassificationType type, int start, int end)
		{
			if (position < 0 || position >= snapshot.Length) return;
			if (position < start || position >= end) return;
			result.Add(new ClassificationSpan(new SnapshotSpan(snapshot, position, 1), type));
		}

		/// <summary>
		/// <para>获取配对括号的分类类型</para>
		/// <para>优先使用编辑器内置的「括号配对第一层」分类类型，</para>
		/// <para>这样配对括号的颜色与 C# 等语言保持一致；</para>
		/// <para>内置的分类类型不可用时，使用扩展自己的分类类型</para>
		/// <para>分类类型由编辑器注册，注册时机可能晚于分类器的创建，因此按需解析</para>
		/// </summary>
		private IClassificationType GetBraceMatchType()
		{
			if (this._braceMatchType != null) return this._braceMatchType;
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
						this._braceMatchType = type;
						AScriptLog.Write("配对括号使用的分类类型：" + name);
						return type;
					}
				}
				catch (Exception ex)
				{
					AScriptLog.Write("获取分类类型 " + name + " 失败：" + ex.Message);
				}
			}

			if (!this._braceTypeLogged)
			{
				this._braceTypeLogged = true;
				AScriptLog.Write("配对括号分类类型尚未注册");
			}
			return null;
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
				AScriptLog.Write("文档解析失败：" + ex.Message);
			}

			this._document = document;
			this._documentVersion = snapshot.Version;
			return document;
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
					var document = AScriptDocumentParser.Parse(this._buffer, text);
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
				case TemplateClassificationKind.LocalVariable:
					// C# 的局部变量：Roslyn 注册的分类类型名是 "local name"（浅蓝色）
					// 找不到时退回 "local variable"，再退回标识符
					return new[] { "local name", "local variable", PredefinedClassificationTypeNames.Identifier };
				case TemplateClassificationKind.Field:
					// C# 的字段与属性：field name、property name
					// 找不到时退回局部变量、标识符
					return new[] { "field name", "property name", "local name", PredefinedClassificationTypeNames.Identifier };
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
