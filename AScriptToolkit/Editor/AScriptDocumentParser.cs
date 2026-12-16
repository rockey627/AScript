using System;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Text;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>根据文件的内容类型解析文档</para>
	/// <para>模板文件（.a3、.a4）按模板语法解析，脚本文件（.as）整个文件都是脚本</para>
	/// </summary>
	internal static class AScriptDocumentParser
	{
		/// <summary>
		/// 是否是脚本文件（.as）
		/// </summary>
		public static bool IsScript(ITextBuffer buffer)
		{
			if (buffer == null) return false;
			var contentType = buffer.ContentType;
			if (contentType == null) return false;
			return string.Equals(contentType.TypeName, AScriptContentTypes.Script, StringComparison.Ordinal);
		}

		/// <summary>
		/// <para>解析文档</para>
		/// <para>脚本文件按脚本解析，其他文件按模板解析</para>
		/// </summary>
		public static TemplateDocument Parse(ITextBuffer buffer, string text)
		{
			if (string.IsNullOrEmpty(text)) return null;
			return IsScript(buffer) ? TemplateDocument.ParseScript(text) : TemplateDocument.Parse(text);
		}
	}
}
