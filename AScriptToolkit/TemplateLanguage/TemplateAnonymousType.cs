using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>匿名对象（new { ... }）的类型信息</para>
	/// <para>匿名对象的属性名是用户自己指定的，只能从脚本中分析出来：</para>
	/// <para><c>var a = new { Age = 18, Name = "x" }</c> → a 的类型有 Age、Name 两个属性</para>
	/// <para>该类不依赖编辑器，可以在任何环境中使用。</para>
	/// </summary>
	public static class TemplateAnonymousType
	{
		/// <summary>
		/// 匿名对象的一个属性
		/// </summary>
		public sealed class Property
		{
			/// <summary>属性名</summary>
			public string Name { get; set; }

			/// <summary>属性的类型（按值的写法推断），推断不出时为 null</summary>
			public string TypeName { get; set; }

			/// <summary>属性的值（原始文本）</summary>
			public string ValueText { get; set; }

			/// <summary>
			/// 显示文本（例如 int Age）
			/// </summary>
			public string DisplayText
			{
				get
				{
					return string.IsNullOrEmpty(TypeName) ? Name : TypeName + " " + Name;
				}
			}
		}

		/// <summary>
		/// 匿名对象变量的声明
		/// </summary>
		public sealed class Declaration
		{
			/// <summary>变量的名字</summary>
			public string VariableName { get; set; }

			/// <summary>匿名对象的属性</summary>
			public List<Property> Properties { get; set; }

			/// <summary>
			/// 查找指定名字的属性
			/// </summary>
			/// <param name="name">属性名</param>
			public Property Find(string name)
			{
				if (Properties == null || string.IsNullOrEmpty(name)) return null;
				foreach (Property property in Properties)
				{
					if (string.Equals(property.Name, name, StringComparison.Ordinal)) return property;
				}
				return null;
			}
		}

		/// <summary>
		/// <para>扫描脚本中的匿名对象变量</para>
		/// <para>只扫描脚本的前 limit 个字符：变量必须先声明才能使用</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="limit">扫描的范围（脚本中的位置）</param>
		public static List<Declaration> Scan(string script, int limit)
		{
			var result = new List<Declaration>();
			if (string.IsNullOrEmpty(script)) return result;
			if (limit < 0) limit = 0;
			if (limit > script.Length) limit = script.Length;

			int i = 0;
			while (i < limit)
			{
				char c = script[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(script, i);
					continue;
				}
				if (c == '/' && i + 1 < limit && script[i + 1] == '/')
				{
					while (i < limit && script[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < limit && script[i + 1] == '*')
				{
					i = SkipComment(script, i);
					continue;
				}
				if (!IsIdentifierStart(c))
				{
					i++;
					continue;
				}

				int wordStart = i;
				while (i < limit && IsIdentifierChar(script[i])) i++;
				string word = script.Substring(wordStart, i - wordStart);
				if (!string.Equals(word, "new", StringComparison.Ordinal)) continue;

				// new 之后是 { 时才是匿名对象
				int j = SkipWhitespace(script, i, limit);
				if (j >= limit || script[j] != '{') continue;

				int close = FindClosingBrace(script, j, limit);
				if (close < 0) continue;

				Declaration declaration = CreateDeclaration(script, wordStart, j, close);
				if (declaration != null) result.Add(declaration);
				i = close + 1;
			}
			return result;
		}

		/// <summary>
		/// <para>查找某个变量的匿名类型声明</para>
		/// <para>变量不是匿名对象时返回 null</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="limit">扫描的范围（脚本中的位置）</param>
		/// <param name="variableName">变量的名字</param>
		public static Declaration Find(string script, int limit, string variableName)
		{
			if (string.IsNullOrEmpty(variableName)) return null;
			foreach (Declaration declaration in Scan(script, limit))
			{
				if (string.Equals(declaration.VariableName, variableName, StringComparison.Ordinal)) return declaration;
			}
			return null;
		}

		/// <summary>
		/// <para>建立一个匿名对象的声明</para>
		/// <para>变量名从 new 往前找（<c>var a = new { ... }</c> 中的 a）</para>
		/// </summary>
		private static Declaration CreateDeclaration(string script, int newStart, int braceStart, int braceEnd)
		{
			string variableName = FindVariableName(script, newStart);
			if (string.IsNullOrEmpty(variableName)) return null;

			return new Declaration
			{
				VariableName = variableName,
				Properties = ParseProperties(script, braceStart + 1, braceEnd),
			};
		}

		/// <summary>
		/// <para>从 new 往前找变量的名字</para>
		/// <para>写法是「名字 = new { ... }」，没有名字时（例如方法调用中的 new）返回 null</para>
		/// </summary>
		private static string FindVariableName(string script, int newStart)
		{
			int i = newStart - 1;
			while (i >= 0 && char.IsWhiteSpace(script[i])) i--;
			if (i < 0 || script[i] != '=') return null;
			// ==、!=、<=、>= 是比较运算符，不是赋值
			if (i > 0 && (script[i - 1] == '=' || script[i - 1] == '!' || script[i - 1] == '<' || script[i - 1] == '>'))
			{
				return null;
			}

			i--;
			while (i >= 0 && char.IsWhiteSpace(script[i])) i--;
			int end = i + 1;
			while (i >= 0 && IsIdentifierChar(script[i])) i--;
			int start = i + 1;
			if (end <= start) return null;
			return script.Substring(start, end - start);
		}

		/// <summary>
		/// <para>解析匿名对象中的属性（属性名 = 值）</para>
		/// </summary>
		private static List<Property> ParseProperties(string script, int from, int to)
		{
			var properties = new List<Property>();
			int i = from;
			while (i < to)
			{
				while (i < to && (char.IsWhiteSpace(script[i]) || script[i] == ',')) i++;
				int nameStart = i;
				while (i < to && IsIdentifierChar(script[i])) i++;
				string name = i > nameStart ? script.Substring(nameStart, i - nameStart) : null;

				while (i < to && char.IsWhiteSpace(script[i])) i++;
				// 没有赋值号时不是属性（例如集合的初始化器）
				if (i >= to || script[i] != '=') break;
				if (string.IsNullOrEmpty(name)) break;

				i++;
				while (i < to && char.IsWhiteSpace(script[i])) i++;

				int valueStart = i;
				int depth = 0;
				while (i < to)
				{
					char c = script[i];
					if (c == '"' || c == '\'')
					{
						i = SkipString(script, i);
						continue;
					}
					if (c == '(' || c == '[' || c == '{')
					{
						depth++;
						i++;
						continue;
					}
					if (c == ')' || c == ']' || c == '}')
					{
						if (depth == 0) break;
						depth--;
						i++;
						continue;
					}
					if (c == ',' && depth == 0) break;
					i++;
				}

				string value = script.Substring(valueStart, i - valueStart).Trim();
				properties.Add(new Property
				{
					Name = name,
					TypeName = InferTypeName(value),
					ValueText = value,
				});
			}
			return properties;
		}

		/// <summary>
		/// <para>按值的写法推断属性的类型</para>
		/// <para>推断不出时返回 null（例如值是另一个变量）</para>
		/// </summary>
		private static string InferTypeName(string value)
		{
			if (string.IsNullOrEmpty(value)) return null;
			if (value == "true" || value == "false") return "bool";
			if (value == "null") return null;
			if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"') return "string";
			if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'') return "char";

			string number = value;
			if (number.EndsWith("L", StringComparison.Ordinal) || number.EndsWith("l", StringComparison.Ordinal))
			{
				number = number.Substring(0, number.Length - 1);
			}
			else if (number.EndsWith("f", StringComparison.Ordinal) || number.EndsWith("F", StringComparison.Ordinal)
				|| number.EndsWith("d", StringComparison.Ordinal) || number.EndsWith("D", StringComparison.Ordinal)
				|| number.EndsWith("m", StringComparison.Ordinal) || number.EndsWith("M", StringComparison.Ordinal))
			{
				return "double";
			}

			if (IsNumber(number, false)) return "int";
			if (IsNumber(number, true)) return "double";
			return null;
		}

		/// <summary>
		/// 是否是数字（可以带负号）
		/// </summary>
		private static bool IsNumber(string text, bool allowDot)
		{
			if (string.IsNullOrEmpty(text)) return false;
			int i = 0;
			if (text[0] == '-' || text[0] == '+') i = 1;
			if (i >= text.Length) return false;
			bool hasDigit = false;
			bool hasDot = false;
			for (; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '.')
				{
					if (!allowDot || hasDot) return false;
					hasDot = true;
					continue;
				}
				if (!char.IsDigit(c)) return false;
				hasDigit = true;
			}
			return hasDigit;
		}

		/// <summary>
		/// 跳过字符串字面量，返回结束后的位置
		/// </summary>
		private static int SkipString(string text, int start)
		{
			char quote = text[start];
			int i = start + 1;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '\\') { i += 2; continue; }
				if (c == quote) return i + 1;
				i++;
			}
			return text.Length;
		}

		/// <summary>
		/// 跳过块注释，返回结束后的位置
		/// </summary>
		private static int SkipComment(string text, int start)
		{
			int i = start + 2;
			while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
			return Math.Min(text.Length, i + 2);
		}

		/// <summary>
		/// 查找与左大括号配对的右大括号，找不到时返回 -1
		/// </summary>
		private static int FindClosingBrace(string text, int openIndex, int limit)
		{
			int depth = 0;
			int i = openIndex;
			while (i < limit)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(text, i);
					continue;
				}
				if (c == '/' && i + 1 < limit && text[i + 1] == '/')
				{
					while (i < limit && text[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < limit && text[i + 1] == '*')
				{
					i = SkipComment(text, i);
					continue;
				}
				if (c == '{')
				{
					depth++;
					i++;
					continue;
				}
				if (c == '}')
				{
					depth--;
					if (depth == 0) return i;
					i++;
					continue;
				}
				i++;
			}
			return -1;
		}

		private static int SkipWhitespace(string text, int pos, int end)
		{
			while (pos < end && char.IsWhiteSpace(text[pos])) pos++;
			return pos;
		}

		private static bool IsIdentifierStart(char c)
		{
			return char.IsLetter(c) || c == '_';
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
