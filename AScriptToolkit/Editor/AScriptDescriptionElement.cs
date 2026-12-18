using System;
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
		/// <para>生成说明文字对应的界面元素</para>
		/// <para>所有文字放在同一个元素里，各段之间不会换行或缩进</para>
		/// </summary>
		/// <param name="description">说明文字</param>
		public static object Create(string description)
		{
			if (string.IsNullOrEmpty(description)) return description;

			List<TemplateDescriptionPart> parts = TemplateDescription.Split(description);
			if (parts.Count == 0) return description;

			var runs = new List<ClassifiedTextRun>();
			foreach (TemplateDescriptionPart part in parts)
			{
				if (string.IsNullOrEmpty(part.Text)) continue;
				string classificationName = GetClassificationName(part.Kind);
				if (classificationName == null) classificationName = PredefinedClassificationTypeNames.Text;
				runs.Add(new ClassifiedTextRun(classificationName, part.Text));
			}
			if (runs.Count == 0) return description;
			if (runs.Count == 1 && string.Equals(runs[0].ClassificationTypeName,
				PredefinedClassificationTypeNames.Text, StringComparison.Ordinal))
			{
				return ClassifiedTextElement.CreatePlainText(runs[0].Text);
			}
			return new ClassifiedTextElement(runs);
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
