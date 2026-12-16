using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Utilities;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// AScript 模板文件的内容类型
	/// </summary>
	public static class AScriptContentTypes
	{
		/// <summary>
		/// 模板文件的内容类型名称
		/// </summary>
		public const string Template = "AScriptTemplate";
	}

	/// <summary>
	/// <para>AScript 模板内容类型的注册</para>
	/// <para>ContentTypeDefinition、FileExtensionToContentTypeDefinition 都是密封类，只能导出静态字段</para>
	/// </summary>
	internal static class AScriptContentTypeDefinitions
	{
#pragma warning disable 649 // 导出的静态字段由 MEF 赋值
		/// <summary>
		/// 把 AScript 模板内容类型注册到文本内容类型
		/// </summary>
		[Export]
		[Name(AScriptContentTypes.Template)]
		[BaseDefinition(StandardContentTypeNames.Text)]
		internal static ContentTypeDefinition TemplateContentType;

		/// <summary>
		/// 把 .a3 文件关联到 AScript 模板内容类型
		/// </summary>
		[Export]
		[FileExtension(".a3")]
		[ContentType(AScriptContentTypes.Template)]
		internal static FileExtensionToContentTypeDefinition TemplateFileExtension;

		/// <summary>
		/// 把 .a4 文件关联到 AScript 模板内容类型
		/// </summary>
		[Export]
		[FileExtension(".a4")]
		[ContentType(AScriptContentTypes.Template)]
		internal static FileExtensionToContentTypeDefinition TemplateFileExtensionA4;
#pragma warning restore 649
	}
}
