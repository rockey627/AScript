using System.ComponentModel.Composition;
using System.Windows.Media;
using Microsoft.VisualStudio.Language.StandardClassification;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// AScript 模板的分类类型名称
	/// </summary>
	public static class AScriptClassificationTypeNames
	{
		/// <summary>表达式 ${...}</summary>
		public const string TemplateExpression = "AScript.TemplateExpression";
		/// <summary>脚本块 @{...}、@(...)</summary>
		public const string TemplateScriptBlock = "AScript.TemplateScriptBlock";
		/// <summary>注释块 @*...*@</summary>
		public const string TemplateComment = "AScript.TemplateComment";
		/// <summary>模板指令 @using、@parameter、@context</summary>
		public const string TemplateDirective = "AScript.TemplateDirective";
	}

	/// <summary>
	/// <para>AScript 模板分类类型的注册</para>
	/// <para>ClassificationTypeDefinition 是密封类，只能导出静态字段</para>
	/// </summary>
	internal static class AScriptClassificationTypeDefinitions
	{
#pragma warning disable 649 // 导出的静态字段由 MEF 赋值
		/// <summary>
		/// 表达式 ${...} 的分类类型
		/// </summary>
		[Export]
		[Name(AScriptClassificationTypeNames.TemplateExpression)]
		[BaseDefinition(PredefinedClassificationTypeNames.Punctuation)]
		internal static ClassificationTypeDefinition TemplateExpression;

		/// <summary>
		/// 脚本块 @{...}、@(...) 的分类类型
		/// </summary>
		[Export]
		[Name(AScriptClassificationTypeNames.TemplateScriptBlock)]
		[BaseDefinition(PredefinedClassificationTypeNames.Punctuation)]
		internal static ClassificationTypeDefinition TemplateScriptBlock;

		/// <summary>
		/// 注释块 @*...*@ 的分类类型
		/// </summary>
		[Export]
		[Name(AScriptClassificationTypeNames.TemplateComment)]
		[BaseDefinition(PredefinedClassificationTypeNames.Comment)]
		internal static ClassificationTypeDefinition TemplateComment;

		/// <summary>
		/// 模板指令的分类类型
		/// </summary>
		[Export]
		[Name(AScriptClassificationTypeNames.TemplateDirective)]
		[BaseDefinition(PredefinedClassificationTypeNames.Keyword)]
		internal static ClassificationTypeDefinition TemplateDirective;
#pragma warning restore 649
	}

	/// <summary>
	/// 表达式的显示格式
	/// </summary>
	[Export(typeof(ClassificationFormatDefinition))]
	[ClassificationType(ClassificationTypeNames = AScriptClassificationTypeNames.TemplateExpression)]
	[Name(AScriptClassificationTypeNames.TemplateExpression)]
	internal sealed class AScriptTemplateExpressionFormat : ClassificationFormatDefinition
	{
		public AScriptTemplateExpressionFormat()
		{
			this.DisplayName = "AScript 模板表达式";
			this.ForegroundColor = Color.FromRgb(0x00, 0x70, 0xC0);
			this.IsBold = true;
		}
	}

	/// <summary>
	/// 脚本块的显示格式
	/// </summary>
	[Export(typeof(ClassificationFormatDefinition))]
	[ClassificationType(ClassificationTypeNames = AScriptClassificationTypeNames.TemplateScriptBlock)]
	[Name(AScriptClassificationTypeNames.TemplateScriptBlock)]
	internal sealed class AScriptTemplateScriptBlockFormat : ClassificationFormatDefinition
	{
		public AScriptTemplateScriptBlockFormat()
		{
			this.DisplayName = "AScript 模板脚本块";
			this.ForegroundColor = Color.FromRgb(0xA0, 0x30, 0xD0);
			this.IsBold = true;
		}
	}

	/// <summary>
	/// 注释块的显示格式
	/// </summary>
	[Export(typeof(ClassificationFormatDefinition))]
	[ClassificationType(ClassificationTypeNames = AScriptClassificationTypeNames.TemplateComment)]
	[Name(AScriptClassificationTypeNames.TemplateComment)]
	internal sealed class AScriptTemplateCommentFormat : ClassificationFormatDefinition
	{
		public AScriptTemplateCommentFormat()
		{
			this.DisplayName = "AScript 模板注释";
			this.ForegroundColor = Color.FromRgb(0x60, 0x80, 0x60);
		}
	}

	/// <summary>
	/// 模板指令的显示格式
	/// </summary>
	[Export(typeof(ClassificationFormatDefinition))]
	[ClassificationType(ClassificationTypeNames = AScriptClassificationTypeNames.TemplateDirective)]
	[Name(AScriptClassificationTypeNames.TemplateDirective)]
	internal sealed class AScriptTemplateDirectiveFormat : ClassificationFormatDefinition
	{
		public AScriptTemplateDirectiveFormat()
		{
			this.DisplayName = "AScript 模板指令";
			this.ForegroundColor = Color.FromRgb(0x00, 0x80, 0x00);
			this.IsBold = true;
		}
	}
}
