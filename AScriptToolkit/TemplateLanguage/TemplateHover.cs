using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 悬停提示的内容和范围
	/// </summary>
	public sealed class TemplateHoverInfo
	{
		/// <summary>提示内容</summary>
		public string Description { get; private set; }
		/// <summary>提示对应的文本范围起点</summary>
		public int Start { get; private set; }
		/// <summary>提示对应的文本范围长度</summary>
		public int Length { get; private set; }

		public TemplateHoverInfo(string description, int start, int length)
		{
			this.Description = description;
			this.Start = start;
			this.Length = length;
		}
	}

	/// <summary>
	/// <para>模板的悬停提示</para>
	/// <para>脚本块、表达式、注释块的说明只在鼠标停留在 @{ }、${ }、@* *@ 等标记上时给出；</para>
	/// <para>脚本内容中则给出变量（含类型）、内置对象、类型和关键字的信息</para>
	/// </summary>
	public static class TemplateHover
	{
		/// <summary>
		/// 获取指定位置的悬停提示
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="position">位置（文档偏移）</param>
		/// <returns>没有提示时返回 null</returns>
		public static TemplateHoverInfo GetHover(TemplateDocument document, int position)
		{
			if (document == null) return null;
			var region = document.FindRegion(position);
			if (region == null) return null;

			switch (region.Type)
			{
				case TemplateRegionType.Comment:
					if (IsOnMarker(document, region, position, out int commentStart, out int commentLength))
					{
						return new TemplateHoverInfo("模板注释块：@* ... *@，注释块中的内容在生成代码时被丢弃", commentStart, commentLength);
					}
					return null;

				case TemplateRegionType.Expression:
					if (IsOnMarker(document, region, position, out int expressionStart, out int expressionLength))
					{
						return new TemplateHoverInfo("模板表达式：${ ... }，表达式的结果被写入输出流", expressionStart, expressionLength);
					}
					break;

				case TemplateRegionType.ScriptBlock:
					if (IsOnMarker(document, region, position, out int blockStart, out int blockLength))
					{
						string description = region.BlockEnd == ')'
							? "模板脚本块：@ ( ... )，括号内为 AScript 脚本"
							: "模板脚本块：@{ ... }，花括号内为 AScript 脚本";
						return new TemplateHoverInfo(description, blockStart, blockLength);
					}
					break;

				case TemplateRegionType.Directive:
					if (IsOnDirectiveName(document, region, position, out int directiveStart, out int directiveLength))
					{
						return new TemplateHoverInfo(GetDirectiveDescription(document, region), directiveStart, directiveLength);
					}
					break;
			}

			// 脚本内容：变量、内置对象、类型、关键字（模板的普通文本中不提供）
			if (region.Type == TemplateRegionType.Text)
			{
				return null;
			}
			// 注释中不提供悬停提示
			if (TemplateScript.IsInComment(document, region, position))
			{
				return null;
			}
			string word = GetWordAt(document.Text, position);
			if (string.IsNullOrEmpty(word)) return null;
			string symbolDescription = GetSymbolDescription(document, region, word);
			if (symbolDescription == null) return null;
			int wordStart = document.Text.LastIndexOf(word, position, StringComparison.Ordinal);
			if (wordStart < 0) wordStart = position;
			return new TemplateHoverInfo(symbolDescription, wordStart, word.Length);
		}

		/// <summary>
		/// 判断位置是否在标记字符上（@{、${、@* 以及对应的结束符）
		/// </summary>
		private static bool IsOnMarker(TemplateDocument document, TemplateRegion region, int position,
			out int start, out int length)
		{
			start = position;
			length = 1;

			// 开始标记：@ { $ * 中的两个字符
			if (position == region.Start || position == region.Start + 1)
			{
				start = region.Start;
				length = 2;
				return true;
			}

			string text = document.Text;
			if (region.Type == TemplateRegionType.Comment)
			{
				// 结束标记：* @
				if (region.End >= 2 && text[region.End - 2] == '*' && text[region.End - 1] == '@'
					&& (position == region.End - 2 || position == region.End - 1))
				{
					start = region.End - 2;
					length = 2;
					return true;
				}
			}
			else if (region.Type == TemplateRegionType.Expression)
			{
				// 结束标记：}
				if (region.End >= 1 && text[region.End - 1] == '}' && position == region.End - 1)
				{
					start = region.End - 1;
					length = 1;
					return true;
				}
			}
			else if (region.Type == TemplateRegionType.ScriptBlock)
			{
				// 结束标记：} 或 )
				if (region.BlockEnd != '\0' && region.End >= 1 && text[region.End - 1] == region.BlockEnd && position == region.End - 1)
				{
					start = region.End - 1;
					length = 1;
					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// 判断位置是否在指令名上（例如 @using 中的 using）
		/// </summary>
		private static bool IsOnDirectiveName(TemplateDocument document, TemplateRegion region, int position,
			out int start, out int length)
		{
			string content = document.GetScriptText(region);
			int nameLength = 0;
			while (nameLength < content.Length && !char.IsWhiteSpace(content[nameLength]) && content[nameLength] != ';')
			{
				nameLength++;
			}
			start = region.Start + 1;
			length = nameLength;
			return position >= start && position < start + length;
		}

		private static string GetDirectiveDescription(TemplateDocument document, TemplateRegion region)
		{
			string content = document.GetScriptText(region);
			if (content.StartsWith("using", StringComparison.Ordinal))
			{
				return "@using 引入命名空间，例如：@using System.Text;";
			}
			if (content.StartsWith("parameter", StringComparison.Ordinal))
			{
				return "@parameter 声明模板参数，例如：@parameter name string;";
			}
			if (content.StartsWith("context", StringComparison.Ordinal))
			{
				return "@context 声明模板上下文对象，例如：@context ctx MyContext;";
			}
			return null;
		}

		/// <summary>
		/// <para>获取符号（内置对象、类型、关键字、变量）的说明</para>
		/// <para>变量按「类别 类型 变量名」的格式给出，例如：局部变量 int total</para>
		/// </summary>
		private static string GetSymbolDescription(TemplateDocument document, TemplateRegion region, string word)
		{
			foreach (var symbol in AScriptSymbols.OutputMembers)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return "方法 output." + symbol.Name + "(...)";
				}
			}
			foreach (var symbol in AScriptSymbols.Builtins)
			{
				if (!string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase)) continue;
				switch (symbol.Kind)
				{
					case TemplateCompletionKind.Variable:
						// 模板内置对象（output、model）相当于模板的字段
						return "字段 " + symbol.Name;
					case TemplateCompletionKind.Method:
						return "方法 " + symbol.Name + "(...)";
					default:
						return symbol.Description;
				}
			}
			foreach (var symbol in AScriptSymbols.Keywords)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return "关键字：" + symbol.Description;
				}
			}
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return "类型：" + symbol.Description;
				}
			}

			// 悬停时扫描整个脚本区域，变量在光标之后声明也能提示；
			// 之前的脚本块中声明的变量同样可以提示
			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength);
			foreach (var variable in variables)
			{
				if (!string.Equals(variable.Name, word, StringComparison.Ordinal)) continue;
				return variable.DisplayText;
			}
			return null;
		}

		/// <summary>
		/// 获取指定位置所在的标识符
		/// </summary>
		private static string GetWordAt(string text, int position)
		{
			if (text == null) return null;
			if (position < 0 || position >= text.Length) return null;
			if (!IsIdentifierChar(text[position]) && position > 0 && !IsIdentifierChar(text[position - 1])) return null;

			int start = position;
			while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
			int end = position;
			while (end < text.Length && IsIdentifierChar(text[end])) end++;
			if (end <= start) return null;
			return text.Substring(start, end - start);
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
