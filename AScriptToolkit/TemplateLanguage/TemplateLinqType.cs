using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>LINQ 查询表达式的结果类型</para>
	/// </summary>
	public sealed class LinqQueryTypeInfo
	{
		/// <summary>结果类型（例如 IEnumerable&lt;int&gt;）</summary>
		public string TypeName { get; set; }

		/// <summary>
		/// <para>元素类型的说明</para>
		/// <para>元素是匿名类型时给出（例如 'a 是 new { int Age }），其它情况为 null</para>
		/// </summary>
		public string ElementDescription { get; set; }
	}

	/// <summary>
	/// <para>LINQ 查询表达式类型的推断</para>
	/// <para>查询表达式的结果类型是 IEnumerable&lt;元素类型&gt;，元素类型是 select 之后的表达式的类型：</para>
	/// <para>select a（范围变量）→ 数据源的元素类型；</para>
	/// <para>select new { ... }（匿名对象）→ 匿名类型 'a。</para>
	/// </summary>
	public static class LinqQueryType
	{
		/// <summary>
		/// <para>查询中的范围变量</para>
		/// <para>例如 from a1 in list 中的 a1</para>
		/// </summary>
		private sealed class RangeVariableInfo
		{
			/// <summary>变量名</summary>
			public string Name { get; set; }

			/// <summary>数据源表达式</summary>
			public string Source { get; set; }

			/// <summary>数据源表达式的结束位置</summary>
			public int SourceEnd { get; set; }

			/// <summary>变量名的类型（数据源的元素类型）</summary>
			public string ElementType { get; set; }
		}

		/// <summary>
		/// <para>是否是查询表达式</para>
		/// <para>查询表达式以 from 开头（from x in list select x）</para>
		/// </summary>
		/// <param name="text">表达式的文本</param>
		public static bool IsQuery(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			string value = text.TrimStart();
			if (!value.StartsWith("from", StringComparison.Ordinal)) return false;
			return value.Length == 4 || char.IsWhiteSpace(value[4]);
		}

		/// <summary>
		/// <para>推断查询表达式的结果类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="query">查询表达式的文本</param>
		/// <param name="queryOffset">查询表达式在脚本内容中的起始位置</param>
		public static LinqQueryTypeInfo Analyze(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string query, int queryOffset)
		{
			var info = new LinqQueryTypeInfo();
			if (document == null || region == null) return info;
			if (string.IsNullOrEmpty(query)) return info;

			string text = query.Trim();
			// 查询文本去掉两头的空白后，起始位置跟着移动
			queryOffset += query.Length - query.TrimStart().Length;

			// 查询中的范围变量（可以有多个 from、join 子句）
			List<RangeVariableInfo> rangeVariables = ReadRangeVariables(text);
			if (rangeVariables.Count == 0) return info;

			// select 之后的表达式
			string selectExpression = ReadSelectExpression(text, rangeVariables[0].SourceEnd, out int selectOffset);
			if (string.IsNullOrEmpty(selectExpression)) return info;

			foreach (RangeVariableInfo rangeVariable in rangeVariables)
			{
				rangeVariable.ElementType = LinqRangeVariableType.Infer(document, region, variables,
					rangeVariable.Source);
			}

			string elementType = ResolveElementType(document, region, variables, rangeVariables,
				selectExpression, info, queryOffset + selectOffset);
			if (string.IsNullOrEmpty(elementType)) return info;
			info.TypeName = ResolveContainerType(document, region, variables, rangeVariables[0].Source)
				+ "<" + elementType + ">";
			return info;
		}

		/// <summary>
		/// <para>取查询结果的容器类型</para>
		/// <para>数据源是 IQueryable 时结果是 IQueryable，否则是 IEnumerable</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="source">数据源表达式</param>
		private static string ResolveContainerType(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string source)
		{
			if (string.IsNullOrEmpty(source)) return "IEnumerable";
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, variables, source, null);
			if (reference == null) return "IEnumerable";
			if (reference.ClrType != null && ScriptTypeResolver.IsQueryable(reference.ClrType)) return "IQueryable";
			if (!string.IsNullOrEmpty(reference.TypeName)
				&& reference.TypeName.StartsWith("IQueryable", StringComparison.Ordinal)) return "IQueryable";
			return "IEnumerable";
		}

		/// <summary>
		/// <para>推断查询结果中的元素类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="rangeVariables">查询中的范围变量</param>
		/// <param name="selectExpression">select 之后的表达式</param>
		/// <param name="info">结果（元素是匿名类型时在其中给出元素的说明）</param>
		/// <param name="selectOffset">select 表达式在脚本内容中的起始位置</param>
		private static string ResolveElementType(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, List<RangeVariableInfo> rangeVariables,
			string selectExpression, LinqQueryTypeInfo info, int selectOffset)
		{
			IList<ScriptVariable> scope = GetScopeVariables(variables, rangeVariables);

			// select new { ... }：元素是匿名类型
			TemplateAnonymousType.Declaration anonymous =
				TemplateAnonymousType.ParseExpression(selectExpression, 0);
			if (anonymous != null)
			{
				info.ElementDescription = TemplateAnonymousType.GetTypeDescription(anonymous.Properties,
					p => TemplateAnonymousType.GetPropertyTypeName(document, region, scope, p, selectOffset));
				return TemplateAnonymousType.TypeName;
			}

			// select 范围变量：元素是数据源的元素类型
			foreach (RangeVariableInfo rangeVariable in rangeVariables)
			{
				if (!string.Equals(selectExpression.Trim(), rangeVariable.Name, StringComparison.Ordinal)) continue;
				return rangeVariable.ElementType;
			}

			// select 其它表达式：按表达式的类型
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, scope,
				selectExpression, null);
			if (reference == null) return null;
			if (reference.ClrType != null) return ScriptTypeResolver.GetWrittenTypeName(reference.ClrType);
			return reference.TypeName;
		}

		/// <summary>
		/// <para>查询中可见的变量：普通变量与范围变量</para>
		/// <para>范围变量的类型是数据源的元素类型</para>
		/// </summary>
		/// <param name="variables">可见的变量</param>
		/// <param name="rangeVariables">查询中的范围变量</param>
		private static IList<ScriptVariable> GetScopeVariables(IList<ScriptVariable> variables,
			List<RangeVariableInfo> rangeVariables)
		{
			var result = new List<ScriptVariable>();
			if (rangeVariables != null)
			{
				foreach (RangeVariableInfo rangeVariable in rangeVariables)
				{
					if (string.IsNullOrEmpty(rangeVariable.Name)) continue;
					if (string.IsNullOrEmpty(rangeVariable.ElementType)) continue;
					result.Add(new ScriptVariable(rangeVariable.Name, rangeVariable.ElementType,
						"范围变量", false));
				}
			}
			if (variables != null) result.AddRange(variables);
			return result;
		}

		/// <summary>
		/// <para>读出查询中所有的范围变量</para>
		/// <para>from x in list、join y in other 中的 x、y</para>
		/// </summary>
		/// <param name="text">查询表达式的文本</param>
		private static List<RangeVariableInfo> ReadRangeVariables(string text)
		{
			var result = new List<RangeVariableInfo>();
			if (string.IsNullOrEmpty(text)) return result;

			int i = 0;
			while (i < text.Length)
			{
				if (!IsIdentifierStart(text[i]))
				{
					i++;
					continue;
				}
				int wordStart = i;
				while (i < text.Length && IsIdentifierChar(text[i])) i++;
				string word = text.Substring(wordStart, i - wordStart);
				// 只有 from、join 之后的名字是范围变量
				if (!string.Equals(word, "from", StringComparison.Ordinal)
					&& !string.Equals(word, "join", StringComparison.Ordinal))
				{
					continue;
				}

				// 范围变量的名字
				SkipWhitespace(text, ref i);
				int nameStart = i;
				while (i < text.Length && IsIdentifierChar(text[i])) i++;
				string name = text.Substring(nameStart, i - nameStart);
				if (name.Length == 0) continue;

				// 数据源：in 之后的部分
				SkipWhitespace(text, ref i);
				int inStart = i;
				while (i < text.Length && IsIdentifierChar(text[i])) i++;
				string inWord = text.Substring(inStart, i - inStart);
				if (!string.Equals(inWord, "in", StringComparison.Ordinal)) continue;

				SkipWhitespace(text, ref i);
				string source = ReadSource(text, ref i);
				if (string.IsNullOrEmpty(source)) continue;

				result.Add(new RangeVariableInfo
				{
					Name = name,
					Source = source,
					SourceEnd = i,
				});
			}
			return result;
		}

		/// <summary>
		/// <para>读数据源表达式</para>
		/// <para>例如 list、orders.Items、GetOrders()</para>
		/// </summary>
		/// <param name="text">查询表达式的文本</param>
		/// <param name="i">当前位置（读完之后指向数据源之后）</param>
		private static string ReadSource(string text, ref int i)
		{
			int start = i;
			while (i < text.Length)
			{
				SkipWhitespace(text, ref i);
				if (i >= text.Length || !IsIdentifierStart(text[i])) break;

				int wordStart = i;
				while (i < text.Length && IsIdentifierChar(text[i])) i++;
				string word = text.Substring(wordStart, i - wordStart);
				// 子句的关键字表示数据源结束
				if (TemplateLinqQuery.IsLinqKeyword(word))
				{
					i = wordStart;
					break;
				}

				// 调用的参数：GetOrders()
				int j = i;
				SkipWhitespace(text, ref j);
				if (j < text.Length && text[j] == '(')
				{
					i = SkipParenthesis(text, j);
				}

				// 名称链：orders.Items
				int k = i;
				SkipWhitespace(text, ref k);
				if (k < text.Length && text[k] == '.')
				{
					i = k + 1;
					continue;
				}
				break;
			}
			return text.Substring(start, i - start).Trim();
		}

		/// <summary>
		/// <para>读 select 之后的表达式</para>
		/// </summary>
		/// <param name="text">查询表达式的文本</param>
		/// <param name="start">开始查找的位置</param>
		/// <param name="offset">select 表达式在查询文本中的起始位置</param>
		private static string ReadSelectExpression(string text, int start, out int offset)
		{
			offset = -1;
			int i = start;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(text, i);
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
				if (string.Equals(word, "select", StringComparison.Ordinal))
				{
					// 去掉表达式两头的空白，起始位置跟着移动
					int begin = i;
					while (begin < text.Length && char.IsWhiteSpace(text[begin])) begin++;
					int end = text.Length;
					while (end > begin && char.IsWhiteSpace(text[end - 1])) end--;
					offset = begin;
					return text.Substring(begin, end - begin);
				}
			}
			return null;
		}

		private static void SkipWhitespace(string text, ref int i)
		{
			while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
		}

		private static bool ReadWord(string text, ref int i, out string word)
		{
			word = null;
			SkipWhitespace(text, ref i);
			if (i >= text.Length || !IsIdentifierStart(text[i])) return false;
			int start = i;
			while (i < text.Length && IsIdentifierChar(text[i])) i++;
			word = text.Substring(start, i - start);
			return true;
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
		/// 跳过小括号中的内容，返回结束后的位置
		/// </summary>
		private static int SkipParenthesis(string text, int start)
		{
			int depth = 0;
			int i = start;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(text, i);
					continue;
				}
				if (c == '(') depth++;
				else if (c == ')')
				{
					depth--;
					if (depth == 0) return i + 1;
				}
				i++;
			}
			return text.Length;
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
