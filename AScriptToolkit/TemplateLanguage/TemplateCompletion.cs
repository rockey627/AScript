using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 智能提示项的种类
	/// </summary>
	public enum TemplateCompletionKind
	{
		/// <summary>关键字</summary>
		Keyword = 0,
		/// <summary>类型</summary>
		Type = 1,
		/// <summary>方法</summary>
		Method = 2,
		/// <summary>属性</summary>
		Property = 3,
		/// <summary>变量</summary>
		Variable = 4,
		/// <summary>代码片段</summary>
		Snippet = 5,
		/// <summary>普通文本</summary>
		Text = 6,
		/// <summary>命名空间</summary>
		Namespace = 7,
		/// <summary>扩展方法</summary>
		ExtensionMethod = 8,
	}

	/// <summary>
	/// 符号（关键字、类型、变量等）
	/// </summary>
	public sealed class TemplateSymbol
	{
		/// <summary>
		/// 名称
		/// </summary>
		public string Name { get; private set; }
		/// <summary>
		/// 说明
		/// </summary>
		public string Description { get; private set; }
		/// <summary>
		/// 种类
		/// </summary>
		public TemplateCompletionKind Kind { get; private set; }

		public TemplateSymbol(string name, string description, TemplateCompletionKind kind)
		{
			this.Name = name;
			this.Description = description;
			this.Kind = kind;
		}
	}

	/// <summary>
	/// 智能提示项
	/// </summary>
	public sealed class TemplateCompletionEntry
	{
		/// <summary>
		/// 显示文本
		/// </summary>
		public string DisplayText { get; private set; }
		/// <summary>
		/// 插入文本
		/// </summary>
		public string InsertText { get; private set; }
		/// <summary>
		/// 说明（智能提示窗口中显示的文档）
		/// </summary>
		public string Description { get; private set; }
		/// <summary>
		/// 种类
		/// </summary>
		public TemplateCompletionKind Kind { get; private set; }
		/// <summary>
		/// <para>用于过滤（匹配）的文本</para>
		/// <para>默认与显示文本相同；变量的显示文本带有「(局部变量)」这样的前缀，</para>
		/// <para>过滤时用名字本身，编辑器自身的匹配位置才与我们的排序一致</para>
		/// </summary>
		public string FilterText { get; private set; }

		public TemplateCompletionEntry(string displayText, string insertText, string description, TemplateCompletionKind kind)
			: this(displayText, insertText, description, kind, null)
		{
		}

		public TemplateCompletionEntry(string displayText, string insertText, string description, TemplateCompletionKind kind,
			string filterText)
		{
			this.DisplayText = displayText;
			this.InsertText = string.IsNullOrEmpty(insertText) ? displayText : insertText;
			this.Description = description;
			this.Kind = kind;
			this.FilterText = string.IsNullOrEmpty(filterText) ? displayText : filterText;
		}

		public TemplateCompletionEntry(TemplateSymbol symbol) : this(symbol.Name, symbol.Name, symbol.Description, symbol.Kind)
		{
		}
	}

	/// <summary>
	/// 智能提示结果
	/// </summary>
	public sealed class TemplateCompletionResult
	{
		/// <summary>
		/// 空结果
		/// </summary>
		public static readonly TemplateCompletionResult Empty = new TemplateCompletionResult(0, 0, new TemplateCompletionEntry[0]);

		/// <summary>
		/// 正在输入的标识符的起始位置
		/// </summary>
		public int ApplicableStart { get; private set; }
		/// <summary>
		/// 正在输入的标识符的长度
		/// </summary>
		public int ApplicableLength { get; private set; }
		/// <summary>
		/// 提示项
		/// </summary>
		public IReadOnlyList<TemplateCompletionEntry> Items { get; private set; }
		/// <summary>
		/// <para>是否有与正在输入的内容匹配的提示项</para>
		/// <para>没有匹配项时补全列表中什么也看不到，应当关闭补全列表</para>
		/// </summary>
		public bool HasMatches { get; private set; }

		public TemplateCompletionResult(int applicableStart, int applicableLength, IReadOnlyList<TemplateCompletionEntry> items)
			: this(applicableStart, applicableLength, items, items != null && items.Count > 0)
		{
		}

		public TemplateCompletionResult(int applicableStart, int applicableLength, IReadOnlyList<TemplateCompletionEntry> items,
			bool hasMatches)
		{
			this.ApplicableStart = applicableStart;
			this.ApplicableLength = applicableLength;
			this.Items = items ?? new TemplateCompletionEntry[0];
			this.HasMatches = hasMatches;
		}
	}
}
