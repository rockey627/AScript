using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>识别对象初始化器（new Type { ... }）中的位置</para>
	/// <para>脚本中可以用两种方式创建对象：</para>
	/// <para>1、new { 属性1 = 值 } 创建匿名对象，属性名是用户自己定的，不提供属性名补全；</para>
	/// <para>2、new 类型 { 属性1 = 值 } 创建指定类型的实例，属性名补全给出该类型的属性列表。</para>
	/// <para>数组、列表、集合、字典等使用的是元素初始化器（{ 元素1, 元素2 }），不提供属性名补全。</para>
	/// <para>该类不依赖编辑器，可以在任何环境中使用。</para>
	/// </summary>
	public static class TemplateObjectInitializer
	{
		/// <summary>
		/// 初始化器的种类
		/// </summary>
		public enum InitializerKind
		{
			/// <summary>不是初始化器</summary>
			None = 0,
			/// <summary>匿名对象初始化器（new { ... }）</summary>
			Anonymous = 1,
			/// <summary>指定类型的初始化器（new Order { ... }）</summary>
			Typed = 2,
		}

		/// <summary>
		/// 初始化器中的位置
		/// </summary>
		public sealed class Context
		{
			/// <summary>初始化器的种类</summary>
			public InitializerKind Kind { get; set; }

			/// <summary>脚本中书写的类型表达式，例如 Order、List&lt;Order&gt;、Order[]</summary>
			public string TypeName { get; set; }

			/// <summary>去掉泛型参数与数组标记之后的类型名，例如 Order</summary>
			public string BaseTypeName { get; set; }

			/// <summary>是否是数组</summary>
			public bool IsArray { get; set; }

			/// <summary>
			/// <para>光标是否在值的位置（属性名之后、= 之后）</para>
			/// <para>值的位置是普通的表达式，按常规补全处理</para>
			/// </summary>
			public bool ValuePosition { get; set; }

			/// <summary>
			/// 初始化器中已经写过的属性名
			/// </summary>
			public List<string> AssignedProperties { get; set; }
		}

		/// <summary>
		/// <para>集合类型的名称（项目自身的类型在 VS 中无法加载，只能按名称判断）</para>
		/// <para>这些类型使用的是元素初始化器，不是属性初始化器</para>
		/// </summary>
		private static readonly HashSet<string> _collectionTypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"List", "IList", "ICollection", "IEnumerable", "IReadOnlyList", "IReadOnlyCollection",
			"IDictionary", "Dictionary", "Hashtable", "SortedDictionary", "SortedList",
			"HashSet", "ISet", "Queue", "Stack", "Array", "ExpandoObject",
		};

		/// <summary>
		/// <para>判断类型名是否是集合类型（数组、列表、集合、字典等）</para>
		/// </summary>
		/// <param name="typeName">类型名</param>
		public static bool IsCollectionTypeName(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return false;
			string name = typeName.Trim();
			int dot = name.LastIndexOf('.');
			if (dot > 0 && dot < name.Length - 1) name = name.Substring(dot + 1);
			return _collectionTypeNames.Contains(name);
		}

		/// <summary>
		/// <para>获取光标所在的初始化器信息</para>
		/// <para>不在初始化器中时返回 false</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">光标所在的区域</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <param name="context">初始化器信息</param>
		public static bool TryGetContext(TemplateDocument document, TemplateRegion region, int caret, out Context context)
		{
			context = null;
			if (document == null || region == null) return false;
			if (!region.IsScript) return false;

			string text = document.Text;
			int start = region.ContentStart;
			int end = Math.Min(caret, region.ContentEnd);
			if (end <= start) return false;

			var frames = new Stack<Frame>();
			int parenDepth = 0;
			int i = start;

			while (i < end)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(text, i, end);
					continue;
				}
				if (c == '/' && i + 1 < end && text[i + 1] == '/')
				{
					while (i < end && text[i] != '\r' && text[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < end && text[i + 1] == '*')
				{
					i += 2;
					while (i + 1 < end && !(text[i] == '*' && text[i + 1] == '/')) i++;
					i = Math.Min(end, i + 2);
					continue;
				}
				if (c == '(') { parenDepth++; i++; continue; }
				if (c == ')') { parenDepth--; i++; continue; }
				if (c == '[')
				{
					i = SkipBracket(text, i, end);
					continue;
				}
				if (c == '{')
				{
					frames.Push(new Frame(InitializerKind.None, null, parenDepth));
					i++;
					continue;
				}
				if (c == '}')
				{
					if (frames.Count > 0) frames.Pop();
					i++;
					continue;
				}
				if (c == '=')
				{
					// 赋值号（==、!=、>= 等比较运算符以及 lambda 的 => 都不算赋值）
					if (!IsOperator(text, i, end))
					{
						MarkAssigned(frames, parenDepth);
						AddAssignedProperty(frames, parenDepth, text, i);
					}
					i++;
					continue;
				}
				if (c == ',')
				{
					// 逗号之后又是下一个属性名
					ResetAssigned(frames, parenDepth);
					i++;
					continue;
				}
				if (IsIdentifierStart(c))
				{
					int wordStart = i;
					while (i < end && IsIdentifierChar(text[i])) i++;
					string word = text.Substring(wordStart, i - wordStart);
					if (string.Equals(word, "new", StringComparison.Ordinal))
					{
						i = ParseNew(text, i, end, frames, parenDepth);
					}
					continue;
				}
				i++;
			}

			if (frames.Count == 0) return false;
			Frame top = frames.Peek();
			if (top.Kind == InitializerKind.None) return false;

			context = new Context();
			context.Kind = top.Kind;
			context.TypeName = top.TypeName;
			context.BaseTypeName = GetBaseTypeName(top.TypeName);
			context.IsArray = IsArrayType(top.TypeName);
			// 已经写过「属性名 =」或者处于方法调用的参数中，说明是值的位置
			context.ValuePosition = top.Assigned || parenDepth > top.ParenDepth;
			// 已经写过的属性名（属性补全时要排除）
			context.AssignedProperties = new List<string>(top.AssignedProperties);
			return true;
		}

		/// <summary>
		/// <para>把对象初始化器中的内容屏蔽掉（替换成空格，长度不变）</para>
		/// <para>初始化器中的「属性名 = 值」是这个对象的属性，不是模板的字段，</para>
		/// <para>因此不应该出现在全局的补全列表中</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释最好已经屏蔽过）</param>
		/// <returns>屏蔽后的文本</returns>
		public static string MaskInitializers(string text)
		{
			if (string.IsNullOrEmpty(text)) return text;

			char[] chars = text.ToCharArray();
			int i = 0;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(text, i, text.Length);
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
				{
					while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
				{
					i += 2;
					while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
					i = Math.Min(text.Length, i + 2);
					continue;
				}
				if (!IsIdentifierStart(c))
				{
					i++;
					continue;
				}

				int wordStart = i;
				while (i < text.Length && IsIdentifierChar(text[i])) i++;
				string word = text.Substring(wordStart, i - wordStart);
				if (!string.Equals(word, "new", StringComparison.Ordinal)) continue;

				// new 之后是 {（匿名对象）还是类型（指定类型）
				int j = SkipWhitespace(text, i, text.Length);
				if (j < text.Length && text[j] == '{')
				{
					i = MaskBraces(chars, text, j);
					continue;
				}
				string typeName = ParseTypeExpression(text, j, text.Length, out int typeEnd);
				if (string.IsNullOrEmpty(typeName)) continue;

				int k = SkipWhitespace(text, typeEnd, text.Length);
				if (k < text.Length && text[k] == '(') k = SkipParenthesis(text, k, text.Length);
				k = SkipWhitespace(text, k, text.Length);
				if (k < text.Length && text[k] == '{') i = MaskBraces(chars, text, k);
			}
			return new string(chars);
		}

		/// <summary>
		/// <para>屏蔽一对大括号中的内容</para>
		/// <para>返回右大括号之后的位置</para>
		/// </summary>
		private static int MaskBraces(char[] chars, string text, int openIndex)
		{
			int depth = 0;
			int i = openIndex;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(text, i, text.Length);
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
					if (depth == 0) return i + 1;
					i++;
					continue;
				}
				chars[i] = ' ';
				i++;
			}
			return text.Length;
		}

		/// <summary>
		/// <para>解析 new 之后的内容，判断是不是对象初始化器</para>
		/// <para>返回扫描继续的位置</para>
		/// </summary>
		private static int ParseNew(string text, int pos, int end, Stack<Frame> frames, int parenDepth)
		{
			int j = SkipWhitespace(text, pos, end);
			if (j >= end) return j;

			// 匿名对象：new { ... }
			if (text[j] == '{')
			{
				frames.Push(new Frame(InitializerKind.Anonymous, null, parenDepth));
				return j + 1;
			}

			// 指定类型：new 类型、new 类型(...) 、new 类型[...]
			string typeName = ParseTypeExpression(text, j, end, out int typeEnd);
			if (string.IsNullOrEmpty(typeName)) return pos;

			int k = SkipWhitespace(text, typeEnd, end);
			// 构造函数的参数
			if (k < end && text[k] == '(') k = SkipParenthesis(text, k, end);
			k = SkipWhitespace(text, k, end);
			// 后面跟着大括号才是对象初始化器
			if (k < end && text[k] == '{')
			{
				frames.Push(new Frame(InitializerKind.Typed, typeName, parenDepth));
				return k + 1;
			}
			return typeEnd;
		}

		/// <summary>
		/// <para>解析类型表达式</para>
		/// <para>支持限定名（System.Text.StringBuilder）、泛型参数（List&lt;Order&gt;）与数组标记（int[]）</para>
		/// </summary>
		private static string ParseTypeExpression(string text, int pos, int end, out int typeEnd)
		{
			typeEnd = pos;
			if (pos >= end || !IsIdentifierStart(text[pos])) return null;

			int start = pos;
			while (pos < end && (IsIdentifierChar(text[pos]) || text[pos] == '.')) pos++;

			// 泛型参数
			if (pos < end && text[pos] == '<')
			{
				int close = FindAngleEnd(text, pos, end);
				if (close < 0)
				{
					typeEnd = end;
					return text.Substring(start, pos - start);
				}
				pos = close + 1;
			}

			// 可空标记
			if (pos < end && text[pos] == '?') pos++;

			// 数组标记
			while (pos < end && text[pos] == '[')
			{
				int close = text.IndexOf(']', pos);
				if (close < 0 || close >= end) break;
				pos = close + 1;
			}

			typeEnd = pos;
			return text.Substring(start, pos - start);
		}

		/// <summary>
		/// 查找泛型参数中与左尖括号配对的右尖括号
		/// </summary>
		private static int FindAngleEnd(string text, int start, int end)
		{
			int depth = 0;
			for (int i = start; i < end; i++)
			{
				char c = text[i];
				if (c == '<') depth++;
				else if (c == '>')
				{
					depth--;
					if (depth == 0) return i;
				}
			}
			return -1;
		}

		/// <summary>
		/// <para>取出类型名中不带泛型参数与数组标记的部分</para>
		/// <para>例如 List&lt;Order&gt; 得到 List，Order[] 得到 Order</para>
		/// </summary>
		private static string GetBaseTypeName(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string name = typeName.Trim();
			int lt = name.IndexOf('<');
			if (lt > 0) name = name.Substring(0, lt).Trim();
			while (name.EndsWith("]", StringComparison.Ordinal))
			{
				int open = name.LastIndexOf('[');
				if (open < 0) break;
				name = name.Substring(0, open).Trim();
			}
			if (name.EndsWith("?", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 1).Trim();
			return name;
		}

		/// <summary>
		/// 类型表达式是否是数组
		/// </summary>
		private static bool IsArrayType(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return false;
			string name = typeName.Trim();
			return name.EndsWith("]", StringComparison.Ordinal);
		}

		/// <summary>
		/// 标记当前大括号中已经写过「属性名 =」
		/// </summary>
		private static void MarkAssigned(Stack<Frame> frames, int parenDepth)
		{
			if (frames.Count == 0) return;
			Frame frame = frames.Peek();
			// 只影响同一层的赋值
			if (frame.ParenDepth != parenDepth) return;
			frame.Assigned = true;
		}

		/// <summary>
		/// <para>记录当前大括号中已经赋值的属性名</para>
		/// <para>属性名补全时要排除已经写过的属性</para>
		/// </summary>
		private static void AddAssignedProperty(Stack<Frame> frames, int parenDepth, string text, int equalPos)
		{
			if (frames.Count == 0) return;
			Frame frame = frames.Peek();
			// 只影响同一层的赋值
			if (frame.ParenDepth != parenDepth) return;

			// 赋值号之前的标识符就是属性名
			int i = equalPos - 1;
			while (i >= 0 && char.IsWhiteSpace(text[i])) i--;
			int end = i + 1;
			while (i >= 0 && IsIdentifierChar(text[i])) i--;
			int start = i + 1;
			if (start >= end) return;
			// 成员访问（a.b = 1）不是属性名
			if (i >= 0 && text[i] == '.') return;
			string name = text.Substring(start, end - start);
			if (string.Equals(name, "new", StringComparison.Ordinal)) return;
			frame.AssignedProperties.Add(name);
		}

		/// <summary>
		/// 逗号之后重新变成属性名的位置
		/// </summary>
		private static void ResetAssigned(Stack<Frame> frames, int parenDepth)
		{
			if (frames.Count == 0) return;
			Frame frame = frames.Peek();
			if (frame.ParenDepth != parenDepth) return;
			frame.Assigned = false;
		}

		/// <summary>
		/// 是否是比较运算符或者 lambda 的箭头
		/// </summary>
		private static bool IsOperator(string text, int pos, int end)
		{
			char prev = pos > 0 ? text[pos - 1] : '\0';
			if (prev == '=' || prev == '!' || prev == '<' || prev == '>') return true;
			if (pos + 1 < end)
			{
				char next = text[pos + 1];
				if (next == '=') return true;
				// lambda 的箭头 =>
				if (next == '>') return true;
			}
			return false;
		}

		private static int SkipWhitespace(string text, int pos, int end)
		{
			while (pos < end && char.IsWhiteSpace(text[pos])) pos++;
			return pos;
		}

		/// <summary>
		/// 跳过字符串字面量，返回结束后的位置
		/// </summary>
		private static int SkipString(string text, int start, int end)
		{
			char quote = text[start];
			int i = start + 1;
			while (i < end)
			{
				char c = text[i];
				if (c == '\\') { i += 2; continue; }
				if (c == quote) return i + 1;
				i++;
			}
			return end;
		}

		/// <summary>
		/// 跳过中括号，返回结束后的位置
		/// </summary>
		private static int SkipBracket(string text, int start, int end)
		{
			int depth = 0;
			for (int i = start; i < end; i++)
			{
				char c = text[i];
				if (c == '[') depth++;
				else if (c == ']')
				{
					depth--;
					if (depth == 0) return i + 1;
				}
			}
			return end;
		}

		/// <summary>
		/// 跳过小括号，返回结束后的位置
		/// </summary>
		private static int SkipParenthesis(string text, int start, int end)
		{
			int depth = 0;
			for (int i = start; i < end; i++)
			{
				char c = text[i];
				if (c == '(') depth++;
				else if (c == ')')
				{
					depth--;
					if (depth == 0) return i + 1;
				}
			}
			return end;
		}

		private static bool IsIdentifierStart(char c)
		{
			return char.IsLetter(c) || c == '_';
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		/// <summary>
		/// 扫描中的一个层级（对应一对大括号）
		/// </summary>
		private sealed class Frame
		{
			/// <summary>初始化的种类</summary>
			public readonly InitializerKind Kind;

			/// <summary>书写的类型表达式</summary>
			public readonly string TypeName;

			/// <summary>进入该大括号时的括号深度</summary>
			public readonly int ParenDepth;

			/// <summary>是否已经写过「属性名 =」</summary>
			public bool Assigned;

			/// <summary>已经赋值的属性名</summary>
			public readonly List<string> AssignedProperties = new List<string>();

			public Frame(InitializerKind kind, string typeName, int parenDepth)
			{
				this.Kind = kind;
				this.TypeName = typeName;
				this.ParenDepth = parenDepth;
			}
		}
	}
}
