using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>LINQ 查询语法的关键字</para>
	/// <para>与 AScript 的 FromTokenHandler 保持一致：</para>
	/// <para>查询子句的关键字：from、where、join、left、right、select、orderby、group；</para>
	/// <para>子句中的关键字：in、on、equals、by、into、ascending、descending。</para>
	/// <para>这些关键字只有出现在查询表达式中时才算关键字（与 C# 的上下文关键字一致），</para>
	/// <para>因此 a.select、a.Group 这样的成员名不会被当成关键字。</para>
	/// </summary>
	public static class TemplateLinqQuery
	{
		/// <summary>
		/// <para>查询子句中的关键字（大小写敏感，与 C# 一致）</para>
		/// <para>select 是关键字，Select 是方法；Group 是属性，group 是关键字。</para>
		/// </summary>
		private static readonly HashSet<string> _clauseKeywords = new HashSet<string>(StringComparer.Ordinal)
		{
			"from", "where", "join", "left", "right", "select", "orderby", "group",
			"on", "equals", "by", "into", "ascending", "descending",
		};

		/// <summary>
		/// 是否是 LINQ 查询语法的关键字
		/// </summary>
		/// <param name="word">单词</param>
		public static bool IsLinqKeyword(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			return _clauseKeywords.Contains(word);
		}
	}

	/// <summary>
	/// <para>LINQ 查询表达式的扫描器</para>
	/// <para>逐个区域扫描脚本内容，找出处于查询子句位置的关键字；</para>
	/// <para>「是否还在查询表达式中」的状态在区域之间延续，</para>
	/// <para>因此用多个脚本行书写的查询也能正确识别。</para>
	/// </summary>
	public sealed class LinqQueryScanner
	{
		/// <summary>上一个区域结束时是否还在查询表达式中</summary>
		private bool _inQuery;
		/// <summary>是否在等待范围变量的名字（from、join 之后）</summary>
		private bool _expectRangeVariable;
		/// <summary>是否在等待范围变量之后的 in</summary>
		private bool _expectIn;

		/// <summary>
		/// <para>找出脚本中处于查询子句位置的关键字位置</para>
		/// <para>返回的是关键字在脚本内容中的起始位置</para>
		/// <para>范围变量之后的 in（from x in list）也是查询语法的关键字，一并返回，</para>
		/// <para>这样它与 foreach 中的 in 可以区分开</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		public List<int> FindKeywordPositions(string script)
		{
			var result = new List<int>();
			if (string.IsNullOrEmpty(script)) return result;

			List<ScriptToken> tokens = ScriptLexer.Tokenize(script, 0);
			// 语句结束（分号）的位置，词法分析不把分号当作记号，这里单独扫描
			List<int> statementEnds = FindStatementEnds(script);
			int endIndex = 0;
			bool inQuery = _inQuery;
			bool expectRangeVariable = _expectRangeVariable;
			bool expectIn = _expectIn;

			for (int i = 0; i < tokens.Count; i++)
			{
				ScriptToken token = tokens[i];

				// 分号结束查询表达式
				while (endIndex < statementEnds.Count && statementEnds[endIndex] < token.Start)
				{
					endIndex++;
					inQuery = false;
					expectRangeVariable = false;
					expectIn = false;
				}

				if (token.Kind != ScriptTokenKind.Identifier && token.Kind != ScriptTokenKind.Keyword) continue;

				string word = script.Substring(token.Start, token.Length);
				// 成员访问（a.select）不是关键字
				bool isMemberAccess = IsMemberAccess(script, token.Start);

				// from、join 之后的名字是范围变量
				if (expectRangeVariable && !isMemberAccess && token.Kind == ScriptTokenKind.Identifier)
				{
					expectRangeVariable = false;
					expectIn = true;
					continue;
				}

				// 范围变量之后的 in：查询语法的 in，与 foreach 中的 in 区分开
				if (expectIn)
				{
					expectIn = false;
					if (!isMemberAccess && string.Equals(word, "in", StringComparison.Ordinal))
					{
						result.Add(token.Start);
						continue;
					}
				}

				bool isFrom = string.Equals(word, "from", StringComparison.Ordinal);
				bool isJoin = string.Equals(word, "join", StringComparison.Ordinal);
				if (!isFrom && !TemplateLinqQuery.IsLinqKeyword(word)) continue;
				// 成员访问（a.select）不是关键字
				if (isMemberAccess) continue;

				if (!inQuery)
				{
					// 查询表达式之外：只有查询起点（from）才开启查询
					if (!isFrom || !IsQueryStart(script, tokens, i)) continue;
					inQuery = true;
				}
				result.Add(token.Start);

				// from、join 之后是范围变量
				if (isFrom || isJoin)
				{
					expectRangeVariable = true;
					expectIn = false;
				}
			}

			// 区域末尾的分号同样结束查询表达式
			while (endIndex < statementEnds.Count)
			{
				endIndex++;
				inQuery = false;
				expectRangeVariable = false;
				expectIn = false;
			}

			_inQuery = inQuery;
			_expectRangeVariable = expectRangeVariable;
			_expectIn = expectIn;
			return result;
		}

		/// <summary>
		/// <para>找出脚本中语句结束（分号）的位置</para>
		/// <para>词法分析不把分号当作记号，这里单独扫描；</para>
		/// <para>字符串与注释中的分号不算，小括号与中括号中的分号也不算。</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		internal static List<int> FindStatementEnds(string script)
		{
			var result = new List<int>();
			if (string.IsNullOrEmpty(script)) return result;
			// 注释与字符串中的内容替换成空格，位置仍然对得上
			string masked = ScriptLexer.MaskStringsAndComments(script);
			int depth = 0;
			for (int i = 0; i < masked.Length; i++)
			{
				char c = masked[i];
				if (c == '(' || c == '[') { depth++; continue; }
				if (c == ')' || c == ']') { if (depth > 0) depth--; continue; }
				if (c == ';' && depth <= 0) result.Add(i);
			}
			return result;
		}

		/// <summary>
		/// <para>指定位置的单词是不是查询表达式的起点</para>
		/// <para>from 必须出现在语句的开始（前面是分号、大括号、赋值号等），</para>
		/// <para>或者是 return 之后，才算查询的起点</para>
		/// </summary>
		internal static bool IsQueryStart(string script, List<ScriptToken> tokens, int index)
		{
			int prev = index - 1;
			// 跳过注释
			while (prev >= 0 && tokens[prev].Kind == ScriptTokenKind.Comment) prev--;
			// 脚本内容的开头
			if (prev < 0) return true;

			ScriptToken token = tokens[prev];
			if (token.Kind == ScriptTokenKind.Operator)
			{
				string op = script.Substring(token.Start, token.Length);
				// 语句的开始
				return op == ";" || op == "{" || op == "}" || op == "(" || op == "," || op == "=" || op == ":";
			}
			if (token.Kind == ScriptTokenKind.Keyword)
			{
				// return from ... select ...;
				string word = script.Substring(token.Start, token.Length);
				return string.Equals(word, "return", StringComparison.Ordinal)
					|| string.Equals(word, "await", StringComparison.Ordinal);
			}
			// 前面是标识符（变量名）时不是查询起点
			return false;
		}

		/// <summary>
		/// 指定位置前面是不是成员访问符（点号）
		/// </summary>
		internal static bool IsMemberAccess(string script, int position)
		{
			int i = position - 1;
			while (i >= 0 && char.IsWhiteSpace(script[i])) i--;
			return i >= 0 && script[i] == '.';
		}
	}

	/// <summary>
	/// <para>LINQ 查询的范围变量</para>
	/// <para>例如 from x in list 中的 x。</para>
	/// </summary>
	public sealed class LinqRangeVariable
	{
		/// <summary>变量名</summary>
		public string Name { get; internal set; }

		/// <summary>数据源表达式（例如 list、orders.Items）</summary>
		public string Source { get; internal set; }

		/// <summary>变量名在文档中的起始位置</summary>
		public int NameStart { get; internal set; }

		/// <summary>变量名在文档中的结束位置</summary>
		public int NameEnd { get; internal set; }
	}

	/// <summary>
	/// <para>LINQ 查询表达式的作用域信息</para>
	/// <para>记录光标位置所处的查询表达式，以及查询中可见的范围变量</para>
	/// <para>（from x in list 中的 x、join y in other 中的 y、into z 中的 z）。</para>
	/// </summary>
	public sealed class LinqQueryScope
	{
		/// <summary>光标是否处于查询表达式中</summary>
		public bool InQuery { get; internal set; }

		/// <summary>
		/// <para>光标是否处于范围变量的名字位置</para>
		/// <para>即 from、join、into 之后写变量名的位置，</para>
		/// <para>这个位置的变量名由用户自己指定，不需要补全提示。</para>
		/// </summary>
		public bool InRangeVariablePosition { get; internal set; }

		/// <summary>当前查询中可见的范围变量</summary>
		public List<LinqRangeVariable> RangeVariables { get; } = new List<LinqRangeVariable>();
	}

	/// <summary>
	/// <para>LINQ 查询表达式作用域的扫描器</para>
	/// <para>按文档顺序扫描各个脚本区域，记录查询表达式的范围：</para>
	/// <para>- 查询表达式从 from 开始，到分号（深度 0）结束，状态在区域之间延续；</para>
	/// <para>- from、join、into 之后的名字是范围变量，查询的后续子句中可见。</para>
	/// </summary>
	public static class LinqQueryScopeScanner
	{
		/// <summary>
		/// <para>查询表达式</para>
		/// </summary>
		private sealed class Query
		{
			/// <summary>查询的起点（from 的位置）</summary>
			public int Start;
			/// <summary>查询的终点（分号的位置）</summary>
			public int End;
			/// <summary>查询中声明的范围变量</summary>
			public List<Declaration> Declarations = new List<Declaration>();
		}

		/// <summary>
		/// <para>范围变量的声明</para>
		/// </summary>
		private sealed class Declaration
		{
			/// <summary>关键字之后的位置（变量名的起点）</summary>
			public int AfterKeyword;
			/// <summary>变量名的起始位置（还没有输入时为 -1）</summary>
			public int NameStart = -1;
			/// <summary>变量名的结束位置</summary>
			public int NameEnd = -1;
			/// <summary>变量名</summary>
			public string Name;
			/// <summary>数据源表达式的起始位置</summary>
			public int SourceStart = -1;
			/// <summary>数据源表达式的结束位置</summary>
			public int SourceEnd = -1;
		}

		/// <summary>
		/// <para>获取指定位置的作用域信息</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static LinqQueryScope GetScope(TemplateDocument document, int caret)
		{
			var scope = new LinqQueryScope();
			if (document == null) return scope;

			foreach (Query query in ScanQueries(document))
			{
				// 光标不在这个查询表达式中
				if (caret < query.Start || caret > query.End) continue;
				scope.InQuery = true;

				foreach (Declaration declaration in query.Declarations)
				{
					// 光标在范围变量的名字位置
					if (caret >= declaration.AfterKeyword
						&& (declaration.NameStart < 0 || caret <= declaration.NameEnd))
					{
						scope.InRangeVariablePosition = true;
					}
					if (string.IsNullOrEmpty(declaration.Name)) continue;
					// 声明之后的名字在查询的后续子句中可见
					if (declaration.NameEnd > caret) continue;
					scope.RangeVariables.Add(new LinqRangeVariable
					{
						Name = declaration.Name,
						Source = GetSource(document, declaration),
						NameStart = declaration.NameStart,
						NameEnd = declaration.NameEnd,
					});
				}
			}
			return scope;
		}

		/// <summary>
		/// <para>扫描文档中所有的查询表达式</para>
		/// </summary>
		private static List<Query> ScanQueries(TemplateDocument document)
		{
			var queries = new List<Query>();
			// 当前正在书写的查询表达式
			Query current = null;
			// 等待变量名的声明
			Declaration pending = null;
			// 变量名之后等待 in（数据源的分隔符）
			bool expectIn = false;
			// 正在收集数据源表达式的声明
			Declaration collecting = null;

			foreach (var region in document.Regions)
			{
				if (!IsScriptRegion(region)) continue;
				string script = document.GetScriptText(region);
				if (string.IsNullOrEmpty(script)) continue;

				List<ScriptToken> tokens = ScriptLexer.Tokenize(script, 0);
				// 语句结束（分号）的位置，词法分析不把分号当作记号，这里单独扫描
				List<int> statementEnds = LinqQueryScanner.FindStatementEnds(script);
				int endIndex = 0;

				for (int i = 0; i < tokens.Count; i++)
				{
					ScriptToken token = tokens[i];

					// 分号结束查询表达式
					while (endIndex < statementEnds.Count && statementEnds[endIndex] < token.Start)
					{
						EndQuery(ref current, ref pending, ref expectIn, ref collecting,
							statementEnds[endIndex] + region.ContentStart);
						endIndex++;
					}

					bool isWord = token.Kind == ScriptTokenKind.Identifier || token.Kind == ScriptTokenKind.Keyword;
					string word = isWord ? script.Substring(token.Start, token.Length) : null;

					// 正在收集数据源表达式
					if (collecting != null)
					{
						if (isWord && TemplateLinqQuery.IsLinqKeyword(word))
						{
							// 子句关键字结束数据源表达式
							collecting.SourceEnd = token.Start + region.ContentStart;
							collecting = null;
							// 继续按普通记号处理（例如 from 会开启新的范围变量）
						}
						else
						{
							collecting.SourceEnd = token.End + region.ContentStart;
							continue;
						}
					}

					if (!isWord) continue;

					// 成员访问（a.select）不是关键字
					if (LinqQueryScanner.IsMemberAccess(script, token.Start)) continue;

					if (string.Equals(word, "from", StringComparison.Ordinal))
					{
						if (current == null)
						{
							// 查询表达式之外：只有查询起点（from）才开启查询
							if (!LinqQueryScanner.IsQueryStart(script, tokens, i)) continue;
							current = new Query { Start = token.Start + region.ContentStart };
							queries.Add(current);
						}
						// from 之后的名字是范围变量
						pending = new Declaration { AfterKeyword = token.End + region.ContentStart };
						current.Declarations.Add(pending);
						expectIn = true;
						continue;
					}

					if (current != null && (string.Equals(word, "join", StringComparison.Ordinal)
						|| string.Equals(word, "into", StringComparison.Ordinal)))
					{
						// join、into 之后的名字是范围变量
						pending = new Declaration { AfterKeyword = token.End + region.ContentStart };
						current.Declarations.Add(pending);
						expectIn = string.Equals(word, "join", StringComparison.Ordinal);
						continue;
					}

					// from、join、into 之后的标识符是范围变量的名字
					if (pending != null && pending.NameStart < 0 && token.Kind == ScriptTokenKind.Identifier)
					{
						pending.Name = word;
						pending.NameStart = token.Start + region.ContentStart;
						pending.NameEnd = token.End + region.ContentStart;
						continue;
					}

					// 变量名之后的 in：后面是数据源表达式
					if (expectIn && pending != null && string.Equals(word, "in", StringComparison.Ordinal))
					{
						expectIn = false;
						collecting = pending;
						pending = null;
						collecting.SourceStart = token.End + region.ContentStart;
						collecting.SourceEnd = collecting.SourceStart;
					}
				}

				// 区域末尾的分号同样结束查询表达式
				while (endIndex < statementEnds.Count)
				{
					EndQuery(ref current, ref pending, ref expectIn, ref collecting,
						statementEnds[endIndex] + region.ContentStart);
					endIndex++;
				}
			}

			// 文档结束时还没有结束的查询表达式
			if (current != null)
			{
				current.End = document.Text.Length;
			}
			return queries;
		}

		/// <summary>
		/// <para>查询表达式结束：清空查询的状态与范围变量</para>
		/// </summary>
		private static void EndQuery(ref Query current, ref Declaration pending, ref bool expectIn,
			ref Declaration collecting, int position)
		{
			if (collecting != null)
			{
				// 数据源表达式到分号为止
				collecting.SourceEnd = position;
				collecting = null;
			}
			if (current != null) current.End = position;
			current = null;
			pending = null;
			expectIn = false;
		}

		/// <summary>
		/// <para>取数据源表达式的文本</para>
		/// </summary>
		private static string GetSource(TemplateDocument document, Declaration declaration)
		{
			if (document == null) return null;
			if (declaration.SourceStart < 0 || declaration.SourceEnd < declaration.SourceStart) return null;
			if (declaration.SourceEnd > document.Text.Length) return null;
			return document.Text.Substring(declaration.SourceStart, declaration.SourceEnd - declaration.SourceStart).Trim();
		}

		/// <summary>
		/// 区域中是否是脚本内容
		/// </summary>
		private static bool IsScriptRegion(TemplateRegion region)
		{
			if (region == null) return false;
			return region.Type == TemplateRegionType.ScriptBlock
				|| region.Type == TemplateRegionType.ScriptLine
				|| region.Type == TemplateRegionType.Expression;
		}
	}


	/// <summary>
	/// <para>范围变量类型的推断</para>
	/// <para>例如 from x in list 中 x 的类型是 list 的元素类型。</para>
	/// </summary>
	public static class LinqRangeVariableType
	{
		/// <summary>
		/// <para>推断范围变量的类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">当前所在的区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="source">数据源表达式</param>
		/// <returns>推断不出来时返回 null</returns>
		public static string Infer(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string source)
		{
			if (document == null || string.IsNullOrEmpty(source)) return null;
			string text = source.Trim();
			if (text.Length == 0) return null;

			// 脚本中定义的方法：from x in GetOrders()
			if (text.EndsWith("()", StringComparison.Ordinal))
			{
				string methodName = text.Substring(0, text.Length - 2).Trim();
				foreach (var method in ScriptMethodScanner.ScanDocument(document, region))
				{
					if (!string.Equals(method.Name, methodName, StringComparison.Ordinal)) continue;
					string element = ScriptTypeResolver.GetElementTypeName(method.ReturnType);
					return element ?? method.ReturnType;
				}
			}

			// 变量、成员、方法链
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, variables, text, null);
			if (reference == null) return null;
			return reference.ElementTypeName;
		}

		/// <summary>
		/// <para>范围变量的显示文本，格式为：(范围变量) 类型 变量名</para>
		/// </summary>
		public static string GetDisplayText(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string name, string source)
		{
			return GetDisplayText(name, Infer(document, region, variables, source));
		}

		/// <summary>
		/// <para>推断范围变量的匿名类型说明</para>
		/// <para>数据源是变量时（例如 from a in q2），匿名类型的说明取自这个变量，</para>
		/// <para>不能按类型名查找：不同查询中的匿名类型都叫 'a，按名字查找会拿到别的查询的匿名类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">当前所在的区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="source">数据源表达式</param>
		/// <returns>推断不出来时返回 null</returns>
		public static string GetAnonymousDescription(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string source)
		{
			if (string.IsNullOrEmpty(source)) return null;
			string text = source.Trim();

			// 名称链取最后一段（orders.Items 的 Items）
			int dot = text.LastIndexOf('.');
			string name = dot >= 0 ? text.Substring(dot + 1).Trim() : text;
			// 去掉调用的参数（GetOrders() 的 GetOrders）
			int paren = name.IndexOf('(');
			if (paren >= 0) name = name.Substring(0, paren).Trim();
			if (name.Length == 0) return null;

			foreach (ScriptVariable variable in variables)
			{
				if (!string.Equals(variable.Name, name, StringComparison.Ordinal)) continue;
				// 变量的补充说明就是这个匿名类型的定义
				if (IsAnonymousDescription(variable.TypeDescription)) return variable.TypeDescription;
				// 变量的元素是匿名类型时，按类型名查找
				string element = ScriptTypeResolver.GetElementTypeName(variable.TypeName);
				if (string.IsNullOrEmpty(element)) return null;
				if (!ScriptAnonymousTypes.IsAnonymousName(element)) return null;
				return TemplateAnonymousType.GetAnonymousDescription(element, variables);
			}
			return null;
		}

		/// <summary>
		/// <para>是否是匿名类型的说明</para>
		/// <para>格式是「'a 是 new { int Age }」</para>
		/// </summary>
		private static bool IsAnonymousDescription(string description)
		{
			if (string.IsNullOrEmpty(description)) return false;
			return description.Contains(" 是 new {");
		}

		/// <summary>
		/// <para>范围变量的显示文本（类型名可以替换）</para>
		/// <para>类型名中的匿名类型要按提示的上下文重新编号，因此显示时可以替换类型名</para>
		/// </summary>
		/// <param name="name">范围变量的名字</param>
		/// <param name="typeName">类型名（为空时只给出变量名）</param>
		public static string GetDisplayText(string name, string typeName)
		{
			return string.IsNullOrEmpty(typeName) ? "(范围变量) " + name : "(范围变量) " + typeName + " " + name;
		}
	}
}
