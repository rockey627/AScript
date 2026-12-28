using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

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
		/// <summary>局部变量（与 C# 的 local variable 一致，浅蓝色）</summary>
		LocalVariable = 9,
		/// <summary>字段、属性（与 C# 的 field、property 一致）</summary>
		Field = 10,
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
			// 前面脚本块中声明的局部变量，在后面的脚本块、表达式中依然可见
			var visibleLocals = new HashSet<string>(StringComparer.Ordinal);
			// 模板的字段（赋值语句中出现的名称）
			var visibleFields = new HashSet<string>(StringComparer.Ordinal);
			// LINQ 查询表达式的扫描器（状态在区域之间延续）
			var linqScanner = new LinqQueryScanner();

			// 脚本文件：整个文档都是脚本内容，没有模板标记需要着色
			if (document.IsScript)
			{
				foreach (var region in document.Regions)
				{
					AddRegionScriptSpans(result, document, region, visibleLocals, visibleFields, linqScanner);
				}
				return result;
			}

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
						AddScriptSpans(result, document, region, visibleLocals, visibleFields, linqScanner);
						break;

					case TemplateRegionType.ScriptBlock:
						Add(result, region.Start, 2, TemplateClassificationKind.Keyword);
						if (region.BlockEnd != '\0' && IsClosed(text, region, region.BlockEnd))
						{
							Add(result, region.End - 1, 1, TemplateClassificationKind.Keyword);
						}
						AddRegionScriptSpans(result, document, region, visibleLocals, visibleFields, linqScanner);
						break;

					case TemplateRegionType.ScriptLine:
						Add(result, region.Start, 1, TemplateClassificationKind.Keyword);
						// using、parameter、context 是脚本关键字，由词法分析按关键字着色
						AddRegionScriptSpans(result, document, region, visibleLocals, visibleFields, linqScanner);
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
		/// <para>脚本区域中脚本内容的着色</para>
		/// <para>脚本关键字（例如 @@lang 中的 @lang）与语句关键字一样着色（蓝色）</para>
		/// <para>脚本块中间的关键字同样着色</para>
		/// </summary>
		/// <param name="result">着色结果</param>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="visibleLocals">当前可见的局部变量</param>
		/// <param name="visibleFields">当前可见的字段</param>
		/// <param name="linqScanner">LINQ 查询表达式的扫描器</param>
		private static void AddRegionScriptSpans(List<TemplateClassificationSpan> result, TemplateDocument document,
			TemplateRegion region, HashSet<string> visibleLocals, HashSet<string> visibleFields,
			LinqQueryScanner linqScanner)
		{
			IList<ScriptKeywordOccurrence> keywords = TemplateScriptKeyword.FindAll(document, region);
			if (keywords.Count == 0)
			{
				AddScriptSpans(result, document, region, visibleLocals, visibleFields, linqScanner);
				return;
			}
			foreach (var keyword in keywords)
			{
				// 关键字与语句关键字一样，按关键字着色
				Add(result, keyword.Start, keyword.Length, TemplateClassificationKind.Keyword);
			}
			// 关键字已经着色，脚本内容中与关键字重叠的记号不再着色
			AddScriptSpans(result, document, region, visibleLocals, visibleFields, linqScanner, int.MinValue, keywords);
		}

		/// <summary>
		/// 脚本内容的着色
		/// </summary>
		/// <param name="result">着色结果</param>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="visibleLocals">当前可见的局部变量（包含前面脚本块中声明的变量）</param>
		/// <param name="visibleFields">当前可见的字段</param>
		/// <param name="linqScanner">LINQ 查询表达式的扫描器</param>
		/// <param name="skipUntil">该位置之前的记号不再着色（用于跳过已着色的关键字）</param>
		/// <param name="keywords">脚本中已经着色过的关键字（与关键字重叠的记号不再着色）</param>
		private static void AddScriptSpans(List<TemplateClassificationSpan> result, TemplateDocument document,
			TemplateRegion region, HashSet<string> visibleLocals, HashSet<string> visibleFields,
			LinqQueryScanner linqScanner, int skipUntil = int.MinValue,
			IList<ScriptKeywordOccurrence> keywords = null)
		{
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return;
			List<ScriptToken> tokens = ScriptLexer.Tokenize(script, region.ContentStart);
			// 命名空间的各段不是类型，不着色
			HashSet<int> namespacePositions = new HashSet<int>();
			// 作为类型使用的名称
			Dictionary<int, TemplateClassificationKind> namePositions = CollectTypePositions(script, region.ContentStart, namespacePositions);
			// 语句关键字的位置（只有 using 命名空间、parameter 变量名、context 变量名 这种形式才算）
			HashSet<int> statementKeywords = TemplateStatement.GetStatementKeywordPositions(script);
			// using 语句引入的命名空间：命名空间的各段不是类型，不着色
			List<NameRange> usingNamespaces = CollectUsingNamespaces(script);
			// LINQ 查询语法的关键字（只有查询表达式中的子句关键字才算关键字）
			// 扫描器返回的是脚本内的相对位置，这里要转换成文档中的位置
			HashSet<int> linqKeywords = new HashSet<int>();
			foreach (int position in linqScanner.FindKeywordPositions(script))
			{
				linqKeywords.Add(position + region.ContentStart);
			}
			// 当前区域中声明的局部变量同样加入可见集合
			CollectVariables(script, visibleLocals, visibleFields);
			// 命名空间限定的名称（System.Text.Encoding.UTF8）：
			// 命名空间的各段不着色，类型段按类型着色，类型之后的成员按字段着色
			Dictionary<int, TemplateClassificationKind> memberPositions =
				new Dictionary<int, TemplateClassificationKind>();
			CollectQualifiedNames(tokens, script, region.ContentStart, visibleLocals, namespacePositions,
				namePositions, memberPositions);
			// 带作用域的参数（方法参数、lambda 参数）：参数按局部变量着色
			List<ScriptScopedParameter> scopedParameters = ScriptVariableScanner.ScanScopedParameters(script);
			for (int i = 0; i < tokens.Count; i++)
			{
				ScriptToken token = tokens[i];
				if (token.End <= skipUntil) continue;
				// 与关键字重叠的记号不再着色（关键字已经按关键字着色）
				if (keywords != null && IsCovered(keywords, token.Start, token.End)) continue;
				TemplateClassificationKind kind = GetKind(token.Kind);
				int offset = token.Start - region.ContentStart;
				if (offset < 0 || offset + token.Length > script.Length) continue;
				string word = script.Substring(offset, token.Length);

				if (token.Kind == ScriptTokenKind.Identifier && IsInRange(usingNamespaces, offset))
				{
					// using System.Text; 中的命名空间不是类型：各段都不着色
					continue;
				}

				if (token.Kind == ScriptTokenKind.Identifier && namespacePositions.Contains(token.Start))
				{
					// 命名空间限定的名称中，命名空间的各段不是类型：不着色
					continue;
				}

				if (linqKeywords.Contains(token.Start))
				{
					// LINQ 查询语法的关键字
					kind = TemplateClassificationKind.Keyword;
				}
				else if (token.Kind == ScriptTokenKind.Keyword)
				{
					// 控制流关键字与 C# 一致，使用 keyword - control 着色
					if (AScriptSymbols.IsControlKeyword(word))
					{
						kind = TemplateClassificationKind.ControlKeyword;
					}
					else if (IsStatementKeywordWord(word) && !statementKeywords.Contains(offset))
					{
						// using、parameter、context 也可能是变量名：
						// 只有 using 命名空间、parameter 变量名、context 变量名 这种形式才按关键字着色，
						// 其他情况按局部变量、字段着色
						kind = GetIdentifierKind(word, visibleLocals, visibleFields);
					}
				}
				else if (token.Kind == ScriptTokenKind.Identifier)
				{
					if (AScriptSymbols.IsPredefinedType(word))
					{
						// 基本类型与 C# 一致，是关键字（蓝色）
						kind = TemplateClassificationKind.Keyword;
					}
					else if (namePositions.TryGetValue(token.Start, out TemplateClassificationKind nameKind))
					{
						// 类型：new 之后的对象类型、方法的返回类型、参数类型、catch 的异常类型；
						// 命名空间限定的名称中，只有最后一段是类型，其余各段是命名空间
						kind = nameKind;
					}
					else if (IsScopedParameter(scopedParameters, offset, word))
					{
						// 方法参数、lambda 参数：按局部变量着色（与 C# 一致）
						kind = TemplateClassificationKind.LocalVariable;
					}
					else if (IsMethodCall(script, tokens, i, region.ContentStart))
					{
						kind = TemplateClassificationKind.Method;
					}
					else if (memberPositions.TryGetValue(token.Start, out TemplateClassificationKind memberKind))
					{
						// 类型之后的成员：字段（后面是括号的是方法）
						kind = memberKind;
					}
					else if (visibleLocals.Contains(word))
					{
						// 局部变量与 C# 一致，使用浅蓝色
						kind = TemplateClassificationKind.LocalVariable;
					}
					else if (IsKnownTypeName(word))
					{
						// 框架中的类型（DateTime 等）与项目中的类型（Order 等）按类型着色
						kind = TemplateClassificationKind.Type;
					}
				}
				Add(result, token.Start, token.Length, kind);
			}
		}

		/// <summary>
		/// <para>一段文字的范围（脚本内容中的位置）</para>
		/// </summary>
		private struct NameRange
		{
			/// <summary>起始位置</summary>
			public int Start;
			/// <summary>结束位置（不包含）</summary>
			public int End;
		}

		/// <summary>
		/// <para>收集脚本中 using 语句引入的命名空间</para>
		/// <para>命名空间不是类型，因此不按类型着色</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <returns>命名空间名称的范围</returns>
		private static List<NameRange> CollectUsingNamespaces(string script)
		{
			var result = new List<NameRange>();
			if (string.IsNullOrEmpty(script)) return result;

			foreach (TemplateStatementOccurrence statement in TemplateStatement.FindAll(script))
			{
				if (statement.Kind != TemplateStatementKind.Using) continue;
				if (string.IsNullOrEmpty(statement.Namespace)) continue;
				// 命名空间紧跟在关键字之后
				int start = statement.Start + statement.Length;
				while (start < script.Length && char.IsWhiteSpace(script[start])) start++;
				result.Add(new NameRange { Start = start, End = start + statement.Namespace.Length });
			}
			return result;
		}

		/// <summary>
		/// 位置是否在某个范围之内
		/// </summary>
		/// <param name="ranges">范围</param>
		/// <param name="offset">位置</param>
		private static bool IsInRange(List<NameRange> ranges, int offset)
		{
			if (ranges == null || ranges.Count == 0) return false;
			foreach (NameRange range in ranges)
			{
				if (offset >= range.Start && offset < range.End) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>指定位置是否是带作用域的参数（方法参数、lambda 参数）</para>
		/// <para>参数只在方法体（或表达式体）内部可见，因此按位置判断</para>
		/// </summary>
		/// <param name="parameters">带作用域的参数</param>
		/// <param name="offset">位置（脚本内容内的偏移）</param>
		/// <param name="word">单词</param>
		private static bool IsScopedParameter(List<ScriptScopedParameter> parameters, int offset, string word)
		{
			if (parameters == null || parameters.Count == 0) return false;
			foreach (ScriptScopedParameter parameter in parameters)
			{
				if (!string.Equals(parameter.Name, word, StringComparison.Ordinal)) continue;
				if (!parameter.Contains(offset)) continue;
				return true;
			}
			return false;
		}

		/// <summary>
		/// <para>标识符是否是类型名</para>
		/// <para>框架中的类型（DateTime、StringBuilder 等）与项目中的类型（Order 等）都算类型，</para>
		/// <para>局部变量优先按局部变量着色，因此这里只在没有局部变量同名时才使用</para>
		/// </summary>
		/// <param name="word">标识符</param>
		private static bool IsKnownTypeName(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			if (AScriptSymbols.IsType(word)) return true;
			return TemplateProjectInfo.IsKnownTypeName(word);
		}

		/// <summary>
		/// <para>标识符的着色种类</para>
		/// <para>是局部变量时按局部变量着色，是字段时按字段着色</para>
		/// </summary>
		/// <param name="word">标识符</param>
		/// <param name="visibleLocals">可见的局部变量</param>
		/// <param name="visibleFields">可见的字段</param>
		private static TemplateClassificationKind GetIdentifierKind(string word, HashSet<string> visibleLocals,
			HashSet<string> visibleFields)
		{
			if (visibleLocals.Contains(word)) return TemplateClassificationKind.LocalVariable;
			if (visibleFields.Contains(word)) return TemplateClassificationKind.Field;
			return TemplateClassificationKind.Identifier;
		}

		/// <summary>
		/// 单词是否是语句关键字（using、parameter、context）
		/// </summary>
		/// <param name="word">单词</param>
		private static bool IsStatementKeywordWord(string word)
		{
			return string.Equals(word, "using", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, "parameter", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, "context", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// <para>收集脚本中声明的局部变量名与字段名，加入可见的集合</para>
		/// <para>包括 var、类型声明、foreach、for 中声明的变量，以及自定义方法的参数；</para>
		/// <para>注释中的声明不算声明，只有赋值语句的字段赋值也不算局部变量</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="locals">可见的局部变量集合（累加）</param>
		/// <param name="fields">可见的字段集合（累加）</param>
		private static void CollectVariables(string script, HashSet<string> locals, HashSet<string> fields)
		{
			if (string.IsNullOrEmpty(script)) return;

			foreach (ScriptVariable variable in ScriptVariableScanner.ScanLocals(script, script.Length))
			{
				// using、parameter、context 也可能是变量名，因此不排除关键字
				if (variable.Category == ScriptVariableCategory.Field)
				{
					if (fields != null) fields.Add(variable.Name);
					continue;
				}
				if (variable.Category != ScriptVariableCategory.Local) continue;
				if (locals != null) locals.Add(variable.Name);
			}
		}

		/// <summary>
		/// <para>收集脚本中作为类型使用的名称</para>
		/// <para>包括自定义方法的返回类型、方法参数的类型、catch 的异常类型，</para>
		/// <para>以及 new 之后的对象类型、泛型类型及其类型参数、语句中声明的类型</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <param name="namespacePositions">命名空间各段的位置（累加，命名空间不按类型着色）</param>
		/// <returns>名称的起始位置与着色种类</returns>
		private static Dictionary<int, TemplateClassificationKind> CollectTypePositions(string script, int contentStart,
			HashSet<int> namespacePositions)
		{
			var result = new Dictionary<int, TemplateClassificationKind>();
			foreach (Match match in _methodRegex.Matches(script))
			{
				// 返回类型与方法名都不能是关键字，否则说明这是 else if(...) 之类的语句而不是方法声明
				string typeName = match.Groups["type"].Value;
				string methodName = match.Groups["name"].Value;
				if (AScriptSymbols.IsKeyword(typeName) || AScriptSymbols.IsKeyword(methodName)) continue;

				// 返回类型
				Group typeGroup = match.Groups["type"];
				if (typeGroup.Success) AddNameSegments(result, script, contentStart, typeGroup.Index, namespacePositions);
				// 参数类型
				Group argsGroup = match.Groups["args"];
				if (!argsGroup.Success) continue;
				string args = argsGroup.Value;
				int offset = 0;
				foreach (string part in args.Split(','))
				{
					Match typeMatch = _parameterTypeRegex.Match(part);
					if (typeMatch.Success)
					{
						AddNameSegments(result, script, contentStart,
							argsGroup.Index + offset + typeMatch.Groups["type"].Index, namespacePositions);
					}
					offset += part.Length + 1;
				}
			}

			// catch (Exception ex)
			foreach (Match match in _catchRegex.Matches(script))
			{
				AddNameSegments(result, script, contentStart, match.Groups["type"].Index, namespacePositions);
			}

			// new 之后的对象类型、泛型类型及其类型参数、语句中声明的类型
			foreach (int position in ScriptTypePositionScanner.Collect(script, contentStart))
			{
				AddNameSegments(result, script, contentStart, position - contentStart, namespacePositions);
			}
			return result;
		}

		/// <summary>
		/// <para>把一个名称（例如 System.Text.StringBuilder）拆成若干段并记录着色种类</para>
		/// <para>最后一段是类型，前面各段是命名空间，命名空间不按类型着色</para>
		/// </summary>
		/// <param name="result">着色结果</param>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <param name="offset">名称在脚本内容中的起始位置</param>
		/// <param name="namespacePositions">命名空间各段的位置（累加）</param>
		private static void AddNameSegments(Dictionary<int, TemplateClassificationKind> result, string script,
			int contentStart, int offset, HashSet<int> namespacePositions)
		{
			if (offset < 0 || offset >= script.Length) return;

			// 读取以点号连接的名称
			var starts = new List<int>();
			int i = offset;
			while (i < script.Length && IsIdentifierStart(script[i]))
			{
				int start = i;
				while (i < script.Length && IsIdentifierChar(script[i])) i++;
				starts.Add(start);
				// 点号后面还有标识符时，继续读下去
				if (i < script.Length && script[i] == '.' && i + 1 < script.Length && IsIdentifierStart(script[i + 1]))
				{
					i++;
					continue;
				}
				break;
			}
			if (starts.Count == 0) return;

			for (int k = 0; k < starts.Count; k++)
			{
				// 最后一段是类型，前面各段是命名空间（不按类型着色，也不着色）
				if (k < starts.Count - 1)
				{
					if (namespacePositions != null) namespacePositions.Add(contentStart + starts[k]);
					continue;
				}
				result[contentStart + starts[k]] = TemplateClassificationKind.Type;
			}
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
		/// <para>收集命名空间限定的名称</para>
		/// <para>形如 System.Text.Encoding.UTF8：</para>
		/// <para>- 命名空间的各段（System、Text）不是类型，不着色；</para>
		/// <para>- 类型段（Encoding）按类型着色；</para>
		/// <para>- 类型之后的成员（UTF8）按字段着色（后面是括号的是方法）。</para>
		/// </summary>
		/// <param name="tokens">记号</param>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <param name="visibleLocals">可见的局部变量</param>
		/// <param name="namespacePositions">命名空间各段的位置（累加）</param>
		/// <param name="namePositions">作为类型使用的名称（累加）</param>
		/// <param name="memberPositions">类型之后的成员（累加）</param>
		private static void CollectQualifiedNames(List<ScriptToken> tokens, string script, int contentStart,
			HashSet<string> visibleLocals, HashSet<int> namespacePositions,
			Dictionary<int, TemplateClassificationKind> namePositions,
			Dictionary<int, TemplateClassificationKind> memberPositions)
		{
			if (tokens == null || tokens.Count == 0) return;

			for (int i = 0; i < tokens.Count; i++)
			{
				if (tokens[i].Kind != ScriptTokenKind.Identifier) continue;

				// 以点号连接的名称
				var chain = new List<ScriptToken>();
				chain.Add(tokens[i]);
				int j = i + 1;
				while (j < tokens.Count && tokens[j].Kind == ScriptTokenKind.Identifier
					&& IsDotSeparator(script, contentStart, chain[chain.Count - 1], tokens[j]))
				{
					chain.Add(tokens[j]);
					j++;
				}
				if (chain.Count < 2) continue;

				// 名称中的类型：最后一段是类型，前面的各段是命名空间
				int typeIndex = -1;
				for (int k = chain.Count - 1; k >= 0; k--)
				{
					string word = GetWord(script, contentStart, chain[k]);
					if (!IsKnownTypeName(word)) continue;
					// 同名的局部变量优先
					if (visibleLocals != null && visibleLocals.Contains(word)) break;
					// 前面的各段必须是命名空间：不是类型，也不是局部变量
					bool namespaceLike = true;
					for (int m = 0; m < k; m++)
					{
						string segment = GetWord(script, contentStart, chain[m]);
						if (IsKnownTypeName(segment)
							|| (visibleLocals != null && visibleLocals.Contains(segment)))
						{
							namespaceLike = false;
							break;
						}
					}
					if (!namespaceLike) break;
					typeIndex = k;
					break;
				}
				if (typeIndex < 0) continue;

				// 命名空间的各段不是类型，不着色
				for (int m = 0; m < typeIndex; m++)
				{
					if (namespacePositions != null) namespacePositions.Add(chain[m].Start);
				}
				// 类型段按类型着色
				namePositions[chain[typeIndex].Start] = TemplateClassificationKind.Type;
				// 类型之后的成员：字段（后面是括号的是方法）
				for (int m = typeIndex + 1; m < chain.Count; m++)
				{
					bool isMethod = IsFollowedByParen(script, contentStart, chain[m]);
					memberPositions[chain[m].Start] = isMethod
						? TemplateClassificationKind.Method
						: TemplateClassificationKind.Field;
				}
			}
		}

		/// <summary>
		/// 取记号对应的文字
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <param name="token">记号</param>
		private static string GetWord(string script, int contentStart, ScriptToken token)
		{
			int offset = token.Start - contentStart;
			if (offset < 0 || offset + token.Length > script.Length) return string.Empty;
			return script.Substring(offset, token.Length);
		}

		/// <summary>
		/// 两个记号之间是不是只有点号
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <param name="previous">前一个记号</param>
		/// <param name="next">后一个记号</param>
		private static bool IsDotSeparator(string script, int contentStart, ScriptToken previous, ScriptToken next)
		{
			int start = previous.End - contentStart;
			int end = next.Start - contentStart;
			if (start < 0 || end > script.Length || start >= end) return false;
			string between = script.Substring(start, end - start).Trim();
			return string.Equals(between, ".", StringComparison.Ordinal);
		}

		/// <summary>
		/// 记号后面是不是紧跟着左括号
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="contentStart">脚本内容在文档中的起始位置</param>
		/// <param name="token">记号</param>
		private static bool IsFollowedByParen(string script, int contentStart, ScriptToken token)
		{
			int i = token.End - contentStart;
			while (i < script.Length && char.IsWhiteSpace(script[i])) i++;
			return i < script.Length && script[i] == '(';
		}

		/// <summary>
		/// <para>自定义方法的声明</para>
		/// <para>形如：返回类型 方法名(参数列表) { ... }</para>
		/// </summary>
		private static readonly Regex _methodRegex = new Regex(
			@"(?<type>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s+(?<name>[A-Za-z_]\w*)\s*(?:<[^<>]*>)?\s*\((?<args>[^()]*)\)\s*\{",
			RegexOptions.Compiled);

		/// <summary>
		/// <para>方法参数中的类型</para>
		/// <para>形如：类型 参数名、类型、ref 类型 参数名，要求整个参数都符合参数声明的形式，</para>
		/// <para>避免把 else if (xxx == 2) 这样的表达式误判为参数列表</para>
		/// </summary>
		private static readonly Regex _parameterTypeRegex = new Regex(
			@"^\s*(?:(?:params|ref|out|in|this)\s+)*(?<type>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*(?:\s*<[^<>]*>)?)\s*(?:\[\s*\])*\s*(?:(?<name>[A-Za-z_]\w*)\s*(?:=[^,]*)?)?$",
			RegexOptions.Compiled);

		/// <summary>
		/// catch 子句中的异常类型
		/// </summary>
		private static readonly Regex _catchRegex = new Regex(
			@"\bcatch\s*\(\s*(?<type>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)",
			RegexOptions.Compiled);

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

		/// <summary>
		/// <para>记号是否与脚本关键字重叠</para>
		/// <para>关键字（@lang、@end）已经按关键字着色，其中的记号不再着色</para>
		/// </summary>
		private static bool IsCovered(IList<ScriptKeywordOccurrence> keywords, int start, int end)
		{
			foreach (var keyword in keywords)
			{
				if (start < keyword.Start + keyword.Length && keyword.Start < end) return true;
			}
			return false;
		}
	}
}
