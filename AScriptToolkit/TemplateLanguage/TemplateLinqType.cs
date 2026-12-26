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
		public static LinqQueryTypeInfo Analyze(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string query)
		{
			var info = new LinqQueryTypeInfo();
			if (document == null || region == null) return info;
			if (string.IsNullOrEmpty(query)) return info;

			string text = query.Trim();
			int i = 0;
			SkipWhitespace(text, ref i);
			string keyword;
			if (!ReadWord(text, ref i, out keyword) || !string.Equals(keyword, "from", StringComparison.Ordinal))
			{
				return info;
			}

			// 范围变量：from x in list 中的 x
			SkipWhitespace(text, ref i);
			string rangeVariable;
			if (!ReadWord(text, ref i, out rangeVariable)) return info;

			// 数据源：in 之后的部分
			SkipWhitespace(text, ref i);
			string inKeyword;
			if (!ReadWord(text, ref i, out inKeyword) || !string.Equals(inKeyword, "in", StringComparison.Ordinal))
			{
				return info;
			}
			SkipWhitespace(text, ref i);
			string source = ReadSource(text, ref i);
			if (string.IsNullOrEmpty(source)) return info;

			// select 之后的表达式
			string selectExpression = ReadSelectExpression(text, i);
			if (string.IsNullOrEmpty(selectExpression)) return info;

			string elementType = ResolveElementType(document, region, variables, rangeVariable, source,
				selectExpression, info);
			if (string.IsNullOrEmpty(elementType)) return info;
			info.TypeName = "IEnumerable<" + elementType + ">";
			return info;
		}

		/// <summary>
		/// <para>推断查询结果中的元素类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="rangeVariable">范围变量的名字</param>
		/// <param name="source">数据源表达式</param>
		/// <param name="selectExpression">select 之后的表达式</param>
		/// <param name="info">结果（元素是匿名类型时在其中给出元素的说明）</param>
		private static string ResolveElementType(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string rangeVariable, string source, string selectExpression,
			LinqQueryTypeInfo info)
		{
			string sourceElementType = LinqRangeVariableType.Infer(document, region, variables, source);

			// select new { ... }：元素是匿名类型
			TemplateAnonymousType.Declaration anonymous =
				TemplateAnonymousType.ParseExpression(selectExpression, 0);
			if (anonymous != null)
			{
				IList<ScriptVariable> scope = GetScopeVariables(variables, rangeVariable, sourceElementType);
				info.ElementDescription = TemplateAnonymousType.GetTypeDescription(anonymous.Properties,
					p => TemplateAnonymousType.GetPropertyTypeName(document, region, scope, p));
				return TemplateAnonymousType.TypeName;
			}

			// select 范围变量：元素是数据源的元素类型
			if (string.Equals(selectExpression.Trim(), rangeVariable, StringComparison.Ordinal))
			{
				return sourceElementType;
			}

			// select 其它表达式：按表达式的类型
			IList<ScriptVariable> scopeVariables = GetScopeVariables(variables, rangeVariable, sourceElementType);
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, scopeVariables,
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
		/// <param name="rangeVariable">范围变量的名字</param>
		/// <param name="elementType">范围变量的类型</param>
		private static IList<ScriptVariable> GetScopeVariables(IList<ScriptVariable> variables,
			string rangeVariable, string elementType)
		{
			var result = new List<ScriptVariable>();
			if (!string.IsNullOrEmpty(rangeVariable) && !string.IsNullOrEmpty(elementType))
			{
				result.Add(new ScriptVariable(rangeVariable, elementType, "范围变量", false));
			}
			if (variables != null) result.AddRange(variables);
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
		private static string ReadSelectExpression(string text, int start)
		{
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
					return text.Substring(i).Trim();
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
