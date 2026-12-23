using System;
using System.Collections.Generic;
using System.Text;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 单元测试的公共辅助方法
	/// </summary>
	internal static class TemplateTestHelper
	{
		/// <summary>
		/// 取指定单词的着色种类
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="word">单词</param>
		/// <param name="occurrence">第几次出现（从 1 开始）</param>
		public static string KindOf(TemplateDocument document, string word, int occurrence)
		{
			var spans = TemplateClassifier.GetClassifications(document);
			int index = 0;
			int position = -1;
			while (true)
			{
				position = document.Text.IndexOf(word, position + 1, StringComparison.Ordinal);
				if (position < 0) return "<none>";
				index++;
				if (index == occurrence) break;
			}
			foreach (var span in spans)
			{
				if (span.Start == position && span.Length == word.Length) return span.Kind.ToString();
			}
			return "<none>";
		}

		/// <summary>
		/// 补全列表中是否有指定名字的项
		/// </summary>
		public static bool HasItem(TemplateCompletionResult result, string name)
		{
			foreach (var item in result.Items)
			{
				if (string.Equals(item.DisplayText, name, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 取补全项的说明文字
		/// </summary>
		public static string GetDescription(TemplateCompletionResult result, string name)
		{
			foreach (var item in result.Items)
			{
				if (string.Equals(item.DisplayText, name, StringComparison.Ordinal)) return item.Description;
			}
			return "";
		}

		/// <summary>
		/// 补全项的序号（找不到时为 -1）
		/// </summary>
		public static int IndexOf(TemplateCompletionResult result, string name)
		{
			for (int i = 0; i < result.Items.Count; i++)
			{
				if (string.Equals(result.Items[i].DisplayText, name, StringComparison.Ordinal)) return i;
			}
			return -1;
		}

		/// <summary>
		/// 把补全项连接成字符串，便于比较
		/// </summary>
		public static string Join(IReadOnlyList<TemplateCompletionEntry> items)
		{
			var builder = new StringBuilder();
			for (int i = 0; i < items.Count; i++)
			{
				if (i > 0) builder.Append(",");
				builder.Append(items[i].DisplayText);
			}
			return builder.ToString();
		}

		/// <summary>
		/// 变量列表中是否有指定名字的变量
		/// </summary>
		public static bool HasVariable(List<ScriptVariable> variables, string name)
		{
			foreach (ScriptVariable variable in variables)
			{
				if (string.Equals(variable.Name, name, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 带作用域的参数列表中是否有指定名字的参数
		/// </summary>
		public static bool HasParameter(List<ScriptScopedParameter> parameters, string name)
		{
			return FindParameter(parameters, name) != null;
		}

		/// <summary>
		/// 取带作用域的参数列表中指定名字的参数（找不到时返回 null）
		/// </summary>
		public static ScriptScopedParameter FindParameter(List<ScriptScopedParameter> parameters, string name)
		{
			foreach (ScriptScopedParameter parameter in parameters)
			{
				if (string.Equals(parameter.Name, name, StringComparison.Ordinal)) return parameter;
			}
			return null;
		}

		/// <summary>
		/// 扫描脚本块中光标位置可见的局部变量
		/// </summary>
		public static List<ScriptVariable> ScanVariables(TemplateDocument document, int caret)
		{
			TemplateRegion region = document.FindRegion(caret);
			if (region == null) return new List<ScriptVariable>();
			return ScriptVariableScanner.ScanDocument(document, region, caret - region.ContentStart);
		}

		/// <summary>
		/// 扫描整个脚本块中的局部变量（不限定光标位置）
		/// </summary>
		public static List<ScriptVariable> ScanAllVariables(TemplateDocument document, int caret)
		{
			TemplateRegion region = document.FindRegion(caret);
			if (region == null) return new List<ScriptVariable>();
			return ScriptVariableScanner.ScanDocument(document, region, region.ContentLength);
		}
	}
}
