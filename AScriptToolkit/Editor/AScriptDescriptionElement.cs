using System.Collections.Generic;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.Language.StandardClassification;
using Microsoft.VisualStudio.Text.Adornments;

namespace AScriptToolkit.Editor
{
	/// <summary>
	/// <para>把说明文字变成可以着色的界面元素</para>
	/// <para>说明中的类型名使用与编辑器中相同的分类类型着色，</para>
	/// <para>因此智能提示中的类型名与代码中的类型名颜色一致</para>
	/// </summary>
	internal static class AScriptDescriptionElement
	{
		/// <summary>
		/// 生成说明文字对应的界面元素
		/// </summary>
		/// <param name="description">说明文字</param>
		public static object Create(string description)
		{
			if (string.IsNullOrEmpty(description)) return description;

			List<TemplateDescriptionPart> parts = TemplateDescription.Split(description);
			if (parts.Count == 0) return description;

			var elements = new List<object>();
			foreach (TemplateDescriptionPart part in parts)
			{
				if (string.IsNullOrEmpty(part.Text)) continue;
				if (part.Kind == TemplateDescriptionPartKind.Plain)
				{
					elements.Add(ClassifiedTextElement.CreatePlainText(part.Text));
					continue;
				}
				string classificationName = GetClassificationName(part.Kind);
				if (classificationName == null)
				{
					elements.Add(ClassifiedTextElement.CreatePlainText(part.Text));
					continue;
				}
				elements.Add(new ClassifiedTextElement(new ClassifiedTextRun(classificationName, part.Text)));
			}
			if (elements.Count == 0) return description;
			if (elements.Count == 1) return elements[0];
			return new ContainerElement(ContainerElementStyle.Wrapped, elements);
		}

		/// <summary>
		/// 分类类型名（与编辑器中的着色保持一致）
		/// </summary>
		private static string GetClassificationName(TemplateDescriptionPartKind kind)
		{
			switch (kind)
			{
				case TemplateDescriptionPartKind.Type:
					return PredefinedClassificationTypeNames.Type;
				case TemplateDescriptionPartKind.Keyword:
					return PredefinedClassificationTypeNames.Keyword;
				default:
					return null;
			}
		}
	}
}
