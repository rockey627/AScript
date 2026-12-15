using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 模板内容的着色种类
	/// </summary>
	public enum TemplateClassificationKind
	{
		/// <summary>关键字（含模板标记 @{ }、${ }）</summary>
		Keyword = 0,
		/// <summary>标识符</summary>
		Identifier = 1,
		/// <summary>字符串</summary>
		String = 2,
		/// <summary>数字</summary>
		Number = 3,
		/// <summary>注释</summary>
		Comment = 4,
		/// <summary>运算符</summary>
		Operator = 5,
		/// <summary>类型</summary>
		Type = 6,
		/// <summary>控制流关键字（if、else、for、return 等，与 C# 的 keyword - control 一致）</summary>
		ControlKeyword = 7,
		/// <summary>方法名（与 C# 的 method name 一致）</summary>
		Method = 8,
	}

	/// <summary>
	/// 一段需要着色的文本
	/// </summary>
	public sealed class TemplateClassificationSpan
	{
		/// <summary>起始位置</summary>
		public int Start { get; private set; }
		/// <summary>长度</summary>
		public int Length { get; private set; }
		/// <summary>着色种类</summary>
		public TemplateClassificationKind Kind { get; private set; }

		public TemplateClassificationSpan(int start, int length, TemplateClassificationKind kind)
		{
			this.Start = start;
			this.Length = length;
			this.Kind = kind;
		}
	}

	/// <summary>
	/// <para>模板的着色计算</para>
	/// <para>与编辑器无关，编辑器只负责把着色种类映射为编辑器的分类类型</para>
	/// </summary>
	public static class TemplateClassifier
	{
		/// <summary>
		/// 计算模板中需要着色的所有文本段
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <returns></returns>
		public static List<TemplateClassificationSpan> GetClassifications(TemplateDocument document)
		{
			var result = new List<TemplateClassificationSpan>();
			if (document == null) return result;

			string text = document.Text;
			foreach (var region in document.Regions)
			{
				switch (region.Type)
				{
					case TemplateRegionType.Comment:
						// 注释块整体按注释着色
						Add(result, region.Start, region.Length, TemplateClassificationKind.Comment);
						break;

					case TemplateRegionType.Expression:
						Add(result, region.Start, 2, TemplateClassificationKind.Keyword);
						if (IsClosed(text, region, '}'))
						{
							Add(result, region.End - 1, 1, TemplateClassificationKind.Keyword);
						}
						AddScriptSpans(result, document, region);
						break;

					case TemplateRegionType.ScriptBlock:
						Add(result, region.Start, 2, TemplateClassificationKind.Keyword);
						if (region.BlockEnd != '\0' && IsClosed(text, region, region.BlockEnd))
						{
							Add(result, region.End - 1, 1, TemplateClassificationKind.Keyword);
						}
						AddScriptSpans(result, document, region);
						break;

					case TemplateRegionType.Directive:
						Add(result, region.Start, 1 + GetDirectiveLength(document, region), TemplateClassificationKind.Keyword);
						AddScriptSpans(result, document, region);
						break;

					case TemplateRegionType.ScriptLine:
						Add(result, region.Start, 1, TemplateClassificationKind.Keyword);
						AddScriptSpans(result, document, region);
						break;
				}
			}
			return result;
		}

		/// <summary>
		/// 区域是否已闭合
		/// </summary>
		private static bool IsClosed(string text, TemplateRegion region, char close)
		{
			if (region.Length < 3) return false;
			if (region.End > text.Length) return false;
			return text[region.End - 1] == close;
		}

		/// <summary>
		/// 指令的长度（指令名）
		/// </summary>
		private static int GetDirectiveLength(TemplateDocument document, TemplateRegion region)
		{
			string content = document.GetScriptText(region);
			int i = 0;
			while (i < content.Length && !char.IsWhiteSpace(content[i]) && content[i] != ';') i++;
			return i;
		}

		/// <summary>
		/// 脚本内容的着色
		/// </summary>
		private static void AddScriptSpans(List<TemplateClassificationSpan> result, TemplateDocument document, TemplateRegion region)
		{
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return;
			List<ScriptToken> tokens = ScriptLexer.Tokenize(script, region.ContentStart);
			for (int i = 0; i < tokens.Count; i++)
			{
				ScriptToken token = tokens[i];
				TemplateClassificationKind kind = GetKind(token.Kind);
				int offset = token.Start - region.ContentStart;
				if (offset < 0 || offset + token.Length > script.Length) continue;
				string word = script.Substring(offset, token.Length);

				if (token.Kind == ScriptTokenKind.Keyword)
				{
					// 控制流关键字与 C# 一致，使用 keyword - control 着色
					if (AScriptSymbols.IsControlKeyword(word))
					{
						kind = TemplateClassificationKind.ControlKeyword;
					}
				}
				else if (token.Kind == ScriptTokenKind.Identifier)
				{
					if (AScriptSymbols.IsType(word))
					{
						kind = TemplateClassificationKind.Type;
					}
					else if (IsMethodCall(script, tokens, i, region.ContentStart))
					{
						kind = TemplateClassificationKind.Method;
					}
				}
				Add(result, token.Start, token.Length, kind);
			}
		}

		/// <summary>
		/// <para>判断标识符是否为方法名</para>
		/// <para>标识符后紧跟 '(' 时视为方法调用（new Foo() 中的 Foo 是类型，不算方法名）</para>
		/// </summary>
		private static bool IsMethodCall(string script, List<ScriptToken> tokens, int index, int contentStart)
		{
			ScriptToken token = tokens[index];
			int offset = token.Start - contentStart;
			int after = offset + token.Length;
			int i = after;
			while (i < script.Length && char.IsWhiteSpace(script[i])) i++;
			if (i >= script.Length || script[i] != '(') return false;

			// new Foo()：Foo 是类型
			if (index > 0)
			{
				ScriptToken previous = tokens[index - 1];
				int previousOffset = previous.Start - contentStart;
				if (previousOffset >= 0 && previousOffset + previous.Length <= script.Length
					&& string.Equals(script.Substring(previousOffset, previous.Length), "new", StringComparison.Ordinal))
				{
					return false;
				}
			}
			return true;
		}

		private static TemplateClassificationKind GetKind(ScriptTokenKind kind)
		{
			switch (kind)
			{
				case ScriptTokenKind.Keyword: return TemplateClassificationKind.Keyword;
				case ScriptTokenKind.Identifier: return TemplateClassificationKind.Identifier;
				case ScriptTokenKind.String: return TemplateClassificationKind.String;
				case ScriptTokenKind.Number: return TemplateClassificationKind.Number;
				case ScriptTokenKind.Comment: return TemplateClassificationKind.Comment;
				case ScriptTokenKind.Operator: return TemplateClassificationKind.Operator;
				default: return TemplateClassificationKind.Identifier;
			}
		}

		private static void Add(List<TemplateClassificationSpan> result, int start, int length, TemplateClassificationKind kind)
		{
			if (start < 0 || length <= 0) return;
			result.Add(new TemplateClassificationSpan(start, length, kind));
		}
	}
}
