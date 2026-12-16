using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>可折叠的区域</para>
	/// <para>对应模板中的多行脚本块（@{ ... }、@( ... )）与表达式（${ ... }）</para>
	/// </summary>
	public sealed class TemplateFoldingRegion
	{
		/// <summary>区域的起始位置</summary>
		public int Start { get; private set; }
		/// <summary>区域的长度</summary>
		public int Length { get; private set; }
		/// <summary>折叠后显示的内容</summary>
		public string CollapsedForm { get; private set; }
		/// <summary>折叠标记的提示内容</summary>
		public string HintForm { get; private set; }

		public TemplateFoldingRegion(int start, int length, string collapsedForm, string hintForm)
		{
			this.Start = start;
			this.Length = length;
			this.CollapsedForm = collapsedForm;
			this.HintForm = hintForm;
		}

		/// <summary>区域的结束位置（不包含）</summary>
		public int End
		{
			get { return this.Start + this.Length; }
		}
	}

	/// <summary>
	/// <para>模板的折叠区域</para>
	/// <para>脚本块（@{ ... }、@( ... )）、表达式（${ ... }）与注释块（@* ... *@）跨多行时可以折叠，</para>
	/// <para>单行的脚本块不折叠，未闭合的脚本块也不折叠</para>
	/// </summary>
	public static class TemplateFolding
	{
		/// <summary>
		/// <para>获取文档中所有可以折叠的区域</para>
		/// <para>该方法不依赖编辑器，可以在任何环境中使用</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		public static IList<TemplateFoldingRegion> GetFoldingRegions(TemplateDocument document)
		{
			var result = new List<TemplateFoldingRegion>();
			if (document == null) return result;

			string text = document.Text;
			if (string.IsNullOrEmpty(text)) return result;

			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptBlock
					&& region.Type != TemplateRegionType.Expression
					&& region.Type != TemplateRegionType.Comment)
				{
					continue;
				}

				// 未闭合的脚本块不能折叠
				if (region.End <= region.ContentEnd) continue;

				// 只有跨多行的脚本块才折叠
				int lineCount = CountLines(text, region.Start, region.End);
				if (lineCount < 2) continue;

				string collapsedForm = GetCollapsedForm(text, region);
				string hintForm = GetHintForm(region, lineCount);
				result.Add(new TemplateFoldingRegion(region.Start, region.Length, collapsedForm, hintForm));
			}
			return result;
		}

		/// <summary>
		/// <para>折叠后显示的内容</para>
		/// <para>例如 "@{ ... }"、"${ ... }"</para>
		/// </summary>
		private static string GetCollapsedForm(string text, TemplateRegion region)
		{
			if (region.Type == TemplateRegionType.Expression) return "${ ... }";
			if (region.Type == TemplateRegionType.Comment) return "@* ... *@";
			// 脚本块：@{ ... } 或 @( ... )
			if (region.Start + 1 < text.Length)
			{
				char open = text[region.Start + 1];
				if (open == '(') return "@( ... )";
			}
			return "@{ ... }";
		}

		/// <summary>
		/// <para>折叠标记的提示内容</para>
		/// <para>例如 "脚本块（3 行）"</para>
		/// </summary>
		private static string GetHintForm(TemplateRegion region, int lineCount)
		{
			string name;
			switch (region.Type)
			{
				case TemplateRegionType.Expression: name = "表达式"; break;
				case TemplateRegionType.Comment: name = "注释块"; break;
				default: name = "脚本块"; break;
			}
			return name + "（" + lineCount + " 行）";
		}

		/// <summary>
		/// <para>统计一段文本占用的行数</para>
		/// <para>文本中包含换行符时行数大于 1</para>
		/// </summary>
		private static int CountLines(string text, int start, int end)
		{
			if (text == null) return 1;
			if (end > text.Length) end = text.Length;
			int lines = 1;
			for (int i = start; i < end; i++)
			{
				if (text[i] == '\n') lines++;
			}
			return lines;
		}
	}
}
