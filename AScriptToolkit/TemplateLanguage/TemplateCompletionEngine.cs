using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>输入字符之后补全列表的行为</para>
	/// </summary>
	public enum CompletionCharAction
	{
		/// <summary>不做任何处理</summary>
		None,

		/// <summary>按新的前缀重新计算补全内容</summary>
		Recompute,

		/// <summary>把补全列表中选中的项上屏，并隐藏补全列表</summary>
		Commit,

		/// <summary>隐藏补全列表（选中的项不上屏）</summary>
		Dismiss,
	}

	/// <summary>
	/// <para>模板语法与脚本的补全引擎</para>
	/// <para>该类不依赖编辑器，可以在任何环境中使用</para>
	/// </summary>
	public static class TemplateCompletionEngine
	{
		/// <summary>
		/// 补全列表中最多返回的条目数
		/// </summary>
		private const int MaxItems = 500;

		/// <summary>
		/// <para>补全项上屏之后多久之内触发的补全要忽略</para>
		/// <para>补全项上屏时会插入文字，编辑器会因此再触发一次补全，</para>
		/// <para>这一次补全中只剩下刚刚上屏的那一项，列表会再次弹出来</para>
		/// </summary>
		private const int CommitIgnoreMilliseconds = 500;

		/// <summary>最后一次补全项上屏的时间（Environment.TickCount）</summary>
		private static int _lastCommitTicks;

		/// <summary>是否已经有补全项上屏过</summary>
		private static bool _hasCommit;

		/// <summary>补全项上屏的次数</summary>
		private static int _commitCount;

		/// <summary>刚刚上屏的补全项的文字</summary>
		private static string _committedText;

		/// <summary>
		/// 常用的系统命名空间（没有扫描到项目信息时也能补全）
		/// </summary>
		private static readonly string[] _namespaces = new[]
		{
			"System",
			"System.Collections",
			"System.Collections.Generic",
			"System.IO",
			"System.Text",
			"System.Linq",
			"System.Threading",
			"System.Threading.Tasks",
		};

		/// <summary>
		/// <para>指定区域是否提供智能提示</para>
		/// <para>脚本块（@{...}、@(...)）、脚本行（@...）以及表达式（${...}）提供智能提示，</para>
		/// <para>模板的普通文本中不提供智能提示</para>
		/// </summary>
		/// <param name="region">模板区域</param>
		/// <returns></returns>
		public static bool CanComplete(TemplateRegion region)
		{
			if (region == null) return false;
			return region.Type == TemplateRegionType.ScriptBlock
				|| region.Type == TemplateRegionType.ScriptLine
				|| region.Type == TemplateRegionType.Expression;
		}

		/// <summary>
		/// <para>指定位置是否提供智能提示</para>
		/// <para>光标必须落在脚本内容之内，落在 @{、} 这些标记上时不提供智能提示</para>
		/// </summary>
		/// <param name="region">模板区域</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <returns></returns>
		public static bool CanComplete(TemplateRegion region, int caret)
		{
			if (!CanComplete(region)) return false;
			return caret >= region.ContentStart && caret <= region.ContentEnd;
		}

		/// <summary>
		/// 获取指定位置的补全结果
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <returns></returns>
		public static TemplateCompletionResult GetCompletions(TemplateDocument document, int caret)
		{
			TemplateCompletionResult result = GetCompletionsCore(document, caret, out string prefix);
			if (result == null) return TemplateCompletionResult.Empty;
			return SortResult(result, prefix);
		}

		/// <summary>
		/// <para>按匹配程度对补全列表排序</para>
		/// <para>优先级：匹配起始下标 → 匹配数 → 大小写一致 → 补全项字符串排序</para>
		/// </summary>
		/// <param name="result">补全结果</param>
		/// <param name="prefix">正在输入的内容</param>
		private static TemplateCompletionResult SortResult(TemplateCompletionResult result, string prefix)
		{
			if (result.Items.Count < 2) return result;
			var items = new List<TemplateCompletionEntry>(result.Items);
			SortItems(items, prefix);
			return new TemplateCompletionResult(result.ApplicableStart, result.ApplicableLength, items, result.HasMatches);
		}

		/// <summary>
		/// <para>获取指定位置的补全结果</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <param name="prefix">正在输入的内容</param>
		private static TemplateCompletionResult GetCompletionsCore(TemplateDocument document, int caret, out string prefix)
		{
			prefix = null;
			if (document == null) return TemplateCompletionResult.Empty;
			if (caret < 0 || caret > document.Text.Length) return TemplateCompletionResult.Empty;

			var region = document.FindRegion(caret);
			if (!CanComplete(region, caret)) return TemplateCompletionResult.Empty;

			// 注释中不提供智能提示
			if (TemplateScript.IsInComment(document, region, caret)) return TemplateCompletionResult.Empty;

			// 字符串（"..."）与字符（'...'）字面量中不提供智能提示
			if (TemplateScript.IsInString(document, region, caret)) return TemplateCompletionResult.Empty;

			string text = document.Text;
			// 编辑器给出的触发点可能正好落在刚输入的点号上，此时按点号之后的位置计算，
			// 成员名才会插入到点号后面
			int effectiveCaret = caret;
			if (caret < text.Length && text[caret] == '.') effectiveCaret = caret + 1;

			// LINQ 查询表达式：from、join、into 之后写的是范围变量的名字，
			// 名字由用户自己指定，这个位置不弹出补全列表
			LinqQueryScope queryScope = LinqQueryScopeScanner.GetScope(document, effectiveCaret);
			if (queryScope.InRangeVariablePosition)
			{
				return TemplateCompletionResult.Empty;
			}

			int wordStart = FindWordStart(text, effectiveCaret, region.ContentStart);
			prefix = text.Substring(wordStart, effectiveCaret - wordStart);
			// 正在输入数字时不弹出补全列表（数字后面没有可以补全的成员）
			if (IsNumericPrefix(prefix)) return TemplateCompletionResult.Empty;
			// 光标之后的标识符字符也会被补全项替换
			int wordEnd = FindWordEnd(text, effectiveCaret);

			// 脚本关键字（例如 @@lang）：脚本文本以 @ 开头时，用户可能正在输入关键字
			TemplateCompletionResult keywordResult = CompleteScriptKeyword(document, region, wordStart, wordEnd,
				effectiveCaret, prefix);
			if (keywordResult != null) return keywordResult;

			// 当前可见的命名空间（默认 using + 模板 @using + 当前项目命名空间及其上级）
			List<string> visibleNamespaces = TemplateUsingResolver.GetVisibleNamespaces(document);

			// 限定符（例如 System.Text. 中的 System.Text）
			string expression;
			string chain;
			int dot;
			bool qualified = TryFindQualifier(text, wordStart, effectiveCaret, region.ContentStart, out expression, out chain, out dot);

			// 点号前面是什么，决定了点号之后能补全什么
			if (dot >= 0)
			{
				switch (GetDotContext(text, dot, region.ContentStart))
				{
					case DotContext.None:
					case DotContext.Invalid:
						// 点号前面没有内容或者不是可以取成员的对象，不提供补全
						return TemplateCompletionResult.Empty;
					case DotContext.String:
						// 字符串常量之后：补全 string 的实例属性与实例方法
						return GetStringMemberItems(dot, wordStart, wordEnd, effectiveCaret, prefix, visibleNamespaces);
					case DotContext.Number:
						// 数字常量之后：补全数字类型的实例属性与实例方法
						return GetNumberMemberItems(text, dot, region.ContentStart, wordStart, wordEnd,
							effectiveCaret, prefix, visibleNamespaces);
				}
			}

			// 语句（using、parameter、context）的补全
			// 语句可以出现在脚本行、脚本块、表达式中
			if (TryGetStatementContext(document, region, effectiveCaret, out int statementStart))
			{
				return CompleteStatement(document, region, statementStart, wordStart, prefix, chain, visibleNamespaces);
			}

			// 对象初始化器中的属性名（new Order { 属性 = 值 }）
			TemplateObjectInitializer.Context initializer;
			if (TemplateObjectInitializer.TryGetContext(document, region, effectiveCaret, out initializer))
			{
				// 值的位置是普通的表达式，按常规补全处理
				if (!initializer.ValuePosition)
				{
					bool anonymous = initializer.Kind == TemplateObjectInitializer.InitializerKind.Anonymous;
					// 集合、数组、字典的初始化器中写的是元素，不是属性，按常规补全处理
					if (!anonymous && (initializer.IsArray || IsCollectionType(initializer)))
					{
						TemplateCompletionResult collectionItems = GetGeneralItems(document, region, caret,
							wordStart, wordEnd, prefix, visibleNamespaces, true);
						return AddQueryRangeVariables(collectionItems, queryScope, prefix, document, region, caret);
					}
					// 匿名对象：属性名由用户自己指定（new { order }），
					// 因此仍然补全变量与类型，但不会默认选中任何一项；
					// 带限定符时（new { o.Order }）是成员的访问，按常规补全处理
					if (anonymous && !qualified)
					{
						TemplateCompletionResult anonymousItems = GetGeneralItems(document, region, caret,
							wordStart, wordEnd, prefix, visibleNamespaces, true);
						// 匿名对象中可以使用查询表达式的范围变量（例如 new { item }）
						return AddQueryRangeVariables(anonymousItems, queryScope, prefix, document, region, caret);
					}
					// 指定类型的初始化器：补全该类型的属性
					if (!anonymous)
					{
						return GetInitializerItems(initializer, wordStart, wordEnd, prefix);
					}
				}
			}

			// 有限定符：命名空间、类型或变量的成员
			if (qualified)
			{
				List<TemplateCompletionEntry> members;
				if (TryGetQualifiedItems(document, region, caret, expression, visibleNamespaces, out members,
					out int partialLength))
				{
					// 点号正好在光标位置时，成员名插入到点号之后，不替换点号之前的名称
					int start = dot >= effectiveCaret ? effectiveCaret : wordStart;
					int length = wordEnd - start;
					string matchPrefix = prefix;
					// 末尾多余的点号（例如 list..）
					int extraDots = expression.Length - expression.TrimEnd('.').Length;
					if (partialLength > 0)
					{
						// 成员名只写了一半（例如 list.As）：补全的内容替换掉写了一半的名字
						start = dot - partialLength;
						length = partialLength;
						matchPrefix = expression.Substring(expression.Length - partialLength);
					}
					else if (extraDots > 0)
					{
						// 多余的点号之前插入补全的内容（list.. → list.AsQueryable.）
						start = dot - extraDots + 1;
						length = 0;
					}
					return new TemplateCompletionResult(start, length, members, HasMatch(members, matchPrefix));
				}
				// 限定符没有对应的成员时不再退回通用补全，
				// 否则会显示出与点号无关的内容，这里直接隐藏补全列表
				return TemplateCompletionResult.Empty;
			}

			// 类型后面一般是定义变量，不需要弹出智能补全列表
			if (IsInTypeDeclaration(document, effectiveCaret))
			{
				return TemplateCompletionResult.Empty;
			}

			TemplateCompletionResult general = GetGeneralItems(document, region, caret, wordStart, wordEnd, prefix, visibleNamespaces, true);
			return AddQueryRangeVariables(general, queryScope, prefix, document, region, caret);
		}

		/// <summary>
		/// <para>把查询表达式的范围变量加入补全列表</para>
		/// <para>from x in list 中的 x 只在查询表达式的后续子句中可见，</para>
		/// <para>因此只在这个范围内补全，不加入全局的补全列表。</para>
		/// </summary>
		/// <param name="result">补全结果</param>
		/// <param name="scope">查询表达式的作用域</param>
		/// <param name="prefix">正在输入的内容</param>
		/// <param name="document">模板文档</param>
		/// <param name="region">当前所在的区域</param>
		/// <param name="caret">光标位置</param>
		private static TemplateCompletionResult AddQueryRangeVariables(TemplateCompletionResult result,
			LinqQueryScope scope, string prefix, TemplateDocument document, TemplateRegion region, int caret)
		{
			if (result == null || scope == null) return result;
			if (!scope.InQuery || scope.RangeVariables.Count == 0) return result;

			List<ScriptVariable> variables = GetVariables(document, region, caret);
			var items = new List<TemplateCompletionEntry>(result.Items);
			foreach (LinqRangeVariable rangeVariable in scope.RangeVariables)
			{
				bool exists = false;
				foreach (var item in items)
				{
					if (!string.Equals(item.DisplayText, rangeVariable.Name, StringComparison.Ordinal)) continue;
					exists = true;
					break;
				}
				if (exists) continue;
				string typeName = LinqRangeVariableType.Infer(document, region, variables, rangeVariable.Source);
				string description = LinqRangeVariableType.GetDisplayText(rangeVariable.Name, typeName);
				// 匿名类型的范围变量：给出匿名类型的定义（与悬停提示一致）
				// 不同查询中的匿名类型都叫 'a，说明要按数据源变量取
				string anonymousDescription = LinqRangeVariableType.GetAnonymousDescription(document, region,
					variables, rangeVariable.Source);
				if (string.IsNullOrEmpty(anonymousDescription))
				{
					anonymousDescription = TemplateAnonymousType.GetAnonymousDescription(typeName, variables);
				}
				if (!string.IsNullOrEmpty(anonymousDescription))
				{
					description = description + "\n" + anonymousDescription;
				}
				items.Add(new TemplateCompletionEntry(rangeVariable.Name, rangeVariable.Name, description,
					TemplateCompletionKind.Variable));
			}
			return new TemplateCompletionResult(result.ApplicableStart, result.ApplicableLength, items,
				HasMatch(items, prefix));
		}

		/// <summary>
		/// <para>指定位置是否在字符串（"..."）或字符（'...'）字面量中</para>
		/// <para>字面量中不提供智能提示</para>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsInString(TemplateDocument document, int caret)
		{
			if (document == null) return false;
			if (caret < 0 || caret > document.Text.Length) return false;
			var region = document.FindRegion(caret);
			if (!CanComplete(region)) return false;
			return TemplateScript.IsInString(document, region, caret);
		}

		/// <summary>
		/// <para>指定位置是否是对象初始化器中的属性名位置</para>
		/// <para>new Order { | } 中输入空格时需要弹出属性列表</para>
		/// <para>集合、数组、字典的初始化器中写的是元素，不属于属性名的位置</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsInInitializerPropertyPosition(TemplateDocument document, int caret)
		{
			if (document == null) return false;
			if (caret < 0 || caret > document.Text.Length) return false;

			var region = document.FindRegion(caret);
			if (!CanComplete(region)) return false;
			if (TemplateScript.IsInComment(document, region, caret)) return false;
			if (TemplateScript.IsInString(document, region, caret)) return false;

			TemplateObjectInitializer.Context context;
			if (!TemplateObjectInitializer.TryGetContext(document, region, caret, out context)) return false;
			// 匿名对象的属性名由用户自己指定
			if (context.Kind != TemplateObjectInitializer.InitializerKind.Typed) return false;
			// 值的位置是普通的表达式
			if (context.ValuePosition) return false;
			// 集合、数组、字典的初始化器中写的是元素
			if (context.IsArray || IsCollectionType(context)) return false;

			// 属性名的位置：前面是大括号或逗号（没有正在输入的属性名）
			string text = document.Text;
			int i = caret - 1;
			while (i >= 0 && char.IsWhiteSpace(text[i])) i--;
			if (i < 0) return false;
			return text[i] == '{' || text[i] == ',';
		}

		/// <summary>
		/// <para>指定位置是不是匿名对象初始化器中属性名的位置</para>
		/// <para>new { | } 中的属性名由用户自己指定（可能是自定义的属性名），</para>
		/// <para>因此这个位置不默认选中任何补全项，也不会把补全项上屏；</para>
		/// <para>带限定符时（new { o.Order }）是成员的访问，按正常逻辑处理</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsInAnonymousInitializerPropertyPosition(TemplateDocument document, int caret)
		{
			if (document == null) return false;
			if (caret < 0 || caret > document.Text.Length) return false;

			var region = document.FindRegion(caret);
			if (!CanComplete(region)) return false;
			if (TemplateScript.IsInComment(document, region, caret)) return false;
			if (TemplateScript.IsInString(document, region, caret)) return false;

			TemplateObjectInitializer.Context context;
			if (!TemplateObjectInitializer.TryGetContext(document, region, caret, out context)) return false;
			// 匿名对象：属性名由用户自己指定
			if (context.Kind != TemplateObjectInitializer.InitializerKind.Anonymous) return false;
			// 值的位置是普通的表达式
			if (context.ValuePosition) return false;

			// 限定符之后（new { o.Order }）是成员的访问，按正常逻辑处理
			string text = document.Text;
			int wordStart = FindWordStart(text, caret, region.ContentStart);
			string expression;
			string chain;
			int dot;
			if (TryFindQualifier(text, wordStart, caret, region.ContentStart, out expression, out chain, out dot))
			{
				return false;
			}

			return true;
		}

		/// <summary>
		/// <para>类型后面一般是定义变量，不需要弹出智能补全列表</para>
		/// <para>判断光标位置是否处于变量声明中：</para>
		/// <para>语句中出现了类型名（int、List、Order 等），并且还没有出现赋值号时，</para>
		/// <para>说明用户正在定义变量，此时不弹出补全列表</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsInTypeDeclaration(TemplateDocument document, int caret)
		{
			if (document == null) return false;
			if (caret < 0 || caret > document.Text.Length) return false;

			var region = document.FindRegion(caret);
			if (!CanComplete(region)) return false;
			// 语句（parameter、context 等）中需要补全类型，不做抑制
			if (TryGetStatementContext(document, region, caret, out int statementStart)) return false;
			if (TemplateScript.IsInComment(document, region, caret)) return false;

			string text = document.Text;
			int limit = region.ContentStart;

			// 语句的起点：上一个分号或大括号之后
			int stmtStart = limit;
			for (int s = caret - 1; s >= limit; s--)
			{
				char c = text[s];
				if (c == ';' || c == '{' || c == '}') { stmtStart = s + 1; break; }
			}

			bool seenType = false;
			bool seenAssign = false;
			int depth = 0;
			int pos = stmtStart;
			while (pos < caret)
			{
				char c = text[pos];
				if (char.IsWhiteSpace(c)) { pos++; continue; }
				if (c == '(' || c == '[') { depth++; pos++; continue; }
				if (c == ')' || c == ']') { depth--; pos++; continue; }
				if (c == '=')
				{
					char prev = pos > stmtStart ? text[pos - 1] : '\0';
					char next = pos + 1 < caret ? text[pos + 1] : '\0';
					// ==、!=、<=、>= 是比较运算符，不是赋值
					bool isOperator = prev == '=' || prev == '!' || prev == '<' || prev == '>' || next == '=';
					if (!isOperator && depth <= 0) seenAssign = true;
					pos++;
					continue;
				}
				if (IsIdentifierChar(c))
				{
					int start = pos;
					while (pos < caret && IsIdentifierChar(text[pos])) pos++;
					string word = text.Substring(start, pos - start);
					// 控制流语句的头部（foreach (var a in list)）中声明的变量不是语句级的声明，
					// 头部中的 var 不会让后面的表达式被当成变量定义
					if (IsControlHeaderKeyword(word))
					{
						int open = pos;
						while (open < caret && char.IsWhiteSpace(text[open])) open++;
						if (open < caret && text[open] == '(')
						{
							int close = FindMatchingParen(text, open, caret);
							// 头部还没有写完或者光标在头部中：不是语句级的变量声明
							if (close < 0 || caret <= close) return false;
							// 跳过整个头部，头部中的声明不影响后面的语句
							pos = close + 1;
							seenType = false;
							seenAssign = false;
							continue;
						}
					}
					if (!seenType && IsDeclarationType(text, start, pos, caret, stmtStart, word))
					{
						// 脚本中定义的变量或方法与类型同名时，按变量、方法处理
						if (!IsDeclaredName(document, region, word)) seenType = true;
					}
					continue;
				}
				pos++;
			}

			// 出现了类型名并且还没有赋值，说明正在定义变量
			return seenType && !seenAssign;
		}

		/// <summary>
		/// <para>判断一个标识符是否处于类型的声明位置</para>
		/// <para>只有「类型名 + 空格」之后才算在定义变量：</para>
		/// <para>光标紧跟在类型名后面时（还没有输入空格）不算，</para>
		/// <para>因为用户可能还要继续输入其他以该名称开头的类型（例如 DateTime → DateTimeOffset）</para>
		/// </summary>
		private static bool IsDeclarationType(string text, int start, int end, int caret, int stmtStart, string word)
		{
			// 标识符还没有输入完（例如正在输入 intValue），不是完整的类型名
			if (end == caret && caret < text.Length && IsIdentifierChar(text[caret])) return false;

			// 前面是点号时是成员访问（例如 orders.Count），不是类型
			int p = start - 1;
			while (p >= stmtStart && char.IsWhiteSpace(text[p])) p--;
			if (p >= stmtStart && text[p] == '.') return false;

			// 类型表达式的结束位置（包含泛型参数与数组标记）
			int typeEnd = GetTypeExpressionEnd(text, end, caret);

			// 类型名还没有输入完（光标紧跟在类型名后面），补全列表要保留
			if (typeEnd >= caret) return false;

			// 类型名后面必须已经输入了空白，否则不是「类型 + 空格」的形式
			if (typeEnd >= text.Length || !char.IsWhiteSpace(text[typeEnd])) return false;

			// 空白之后必须是变量名（标识符开头），变量名还没有输入时也算
			int next = typeEnd;
			while (next < caret && char.IsWhiteSpace(text[next])) next++;
			if (next < caret && !IsIdentifierStart(text[next])) return false;

			if (IsTypeName(word))
			{
				// 已知类型（int、List、var 等）
				return true;
			}

			// 首字母大写的名称：后面已经跟着变量名时才当作类型
			if (!char.IsUpper(word[0])) return false;
			return next < caret;
		}

		/// <summary>
		/// <para>是否是控制流语句的关键字</para>
		/// <para>这些关键字后面跟着圆括号时是语句的头部（头部中可以有变量声明）</para>
		/// </summary>
		private static bool IsControlHeaderKeyword(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			switch (word)
			{
				case "foreach":
				case "for":
				case "while":
				case "if":
				case "switch":
				case "catch":
				case "using":
				case "lock":
				case "fixed":
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// <para>查找与左圆括号配对的右圆括号</para>
		/// <para>没有找到时返回 -1</para>
		/// </summary>
		private static int FindMatchingParen(string text, int open, int limit)
		{
			int depth = 0;
			int max = Math.Min(limit, text.Length);
			for (int i = open; i < max; i++)
			{
				char c = text[i];
				if (c == '\'' || c == '"')
				{
					i = SkipLiteral(text, i) - 1;
					continue;
				}
				if (c == '(') depth++;
				else if (c == ')')
				{
					depth--;
					if (depth == 0) return i;
				}
			}
			return -1;
		}

		/// <summary>
		/// <para>跳过字符串（"..."）或字符（'...'）字面量</para>
		/// <para>返回字面量结束之后的位置</para>
		/// </summary>
		private static int SkipLiteral(string text, int start)
		{
			char quote = text[start];
			int i = start + 1;
			while (i < text.Length)
			{
				char c = text[i];
				if (c == '\\')
				{
					i += 2;
					continue;
				}
				if (c == quote) return i + 1;
				i++;
			}
			return text.Length;
		}

		/// <summary>
		/// <para>类型表达式的结束位置</para>
		/// <para>包含泛型参数（List&lt;Order&gt;）与数组标记（int[]）</para>
		/// <para>类型还没有输入完时返回光标位置</para>
		/// </summary>
		private static int GetTypeExpressionEnd(string text, int end, int caret)
		{
			int i = end;

			// 泛型参数
			if (i < caret && i < text.Length && text[i] == '<')
			{
				int close = FindAngleEnd(text, i, caret);
				if (close < 0) return caret;
				i = close + 1;
			}

			// 数组标记
			while (i < caret && i < text.Length && text[i] == '[')
			{
				int close = text.IndexOf(']', i);
				if (close < 0 || close >= caret) return caret;
				i = close + 1;
			}

			return i;
		}

		/// <summary>
		/// <para>查找泛型参数中与左尖括号配对的右尖括号</para>
		/// <para>没有找到（或者还没有输入完）时返回 -1</para>
		/// </summary>
		private static int FindAngleEnd(string text, int start, int caret)
		{
			int depth = 0;
			for (int i = start; i < caret && i < text.Length; i++)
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
		/// 是否为类型名（内置类型、已知类型或当前项目中的类型）
		/// </summary>
		private static bool IsTypeName(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			if (AScriptSymbols.IsPredefinedType(word)) return true;
			if (AScriptSymbols.IsType(word)) return true;
			// var 也是类型声明的开始，后面同样是定义变量
			if (string.Equals(word, "var", StringComparison.Ordinal)) return true;
			return !string.IsNullOrEmpty(TemplateProjectInfo.GetTypeFullName(word));
		}

		/// <summary>
		/// <para>脚本中是否声明了同名的变量或方法</para>
		/// <para>类型名与脚本中定义的变量、方法同名时，按变量与方法处理</para>
		/// </summary>
		private static bool IsDeclaredName(TemplateDocument document, TemplateRegion region, string word)
		{
			if (document == null || region == null) return false;
			foreach (var variable in ScriptVariableScanner.ScanDocument(document, region, region.ContentLength))
			{
				if (string.Equals(variable.Name, word, StringComparison.Ordinal)) return true;
			}
			foreach (var method in ScriptMethodScanner.ScanDocument(document, region))
			{
				if (string.Equals(method.Name, word, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 点号前面的内容
		/// </summary>
		private enum DotContext
		{
			/// <summary>点号前面没有内容</summary>
			None = 0,
			/// <summary>点号前面是可以取成员的对象（变量、类型、命名空间）</summary>
			Identifier = 1,
			/// <summary>点号前面是字符串常量</summary>
			String = 2,
			/// <summary>点号前面是数字常量</summary>
			Number = 3,
			/// <summary>点号前面是不能取成员的内容</summary>
			Invalid = 4,
		}

		/// <summary>
		/// <para>判断点号前面是什么</para>
		/// <para>数字等不能取成员的内容不提供补全，字符串常量提供 string 的成员补全，</para>
		/// <para>数字常量后面跟着非数字字符时（例如 10.ToString()）提供数字类型的成员补全</para>
		/// </summary>
		private static DotContext GetDotContext(string text, int dot, int limit)
		{
			int i = dot - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit) return DotContext.None;

			// 空传播运算符 ?. ：跳过问号继续向前看
			if (text[i] == '?')
			{
				i--;
				while (i >= limit && char.IsWhiteSpace(text[i])) i--;
				if (i < limit) return DotContext.None;
			}

			char c = text[i];
			// 前面也是点号（例如 list..）：跳过点号继续向前看
			if (c == '.')
			{
				i--;
				while (i >= limit && char.IsWhiteSpace(text[i])) i--;
				if (i < limit) return DotContext.None;
				c = text[i];
			}
			if (c == '"' || c == '\'')
			{
				// 字符串常量（单引号与双引号一样表示字符串）
				return IsStringLiteralEnd(text, i, limit) ? DotContext.String : DotContext.Invalid;
			}
			// 标识符（可能带数字结尾，如 order2）：向前扫描整个标识符，
			// 只有整个都是数字（数字常量）时才算不能取成员
			if (c == '_' || char.IsLetterOrDigit(c))
			{
				int start = i;
				while (start > limit && IsIdentifierChar(text[start - 1])) start--;
				// 标识符不能以数字开头，否则是数字常量
				if (IsIdentifierStart(text[start])) return DotContext.Identifier;
				// 数字常量：点号后面跟着标识符时补全它的成员（例如 10.ToString()）
				string literal = text.Substring(start, i - start + 1);
				if (IsFollowedByMemberName(text, dot) && ScriptTypeResolver.GetLiteralClrType(literal) != null)
				{
					return DotContext.Number;
				}
				return DotContext.Invalid;
			}
			// 方法调用或下标的结果：orders.ToList(). 、orders[0].
			if (c == ')' || c == ']') return DotContext.Identifier;
			return DotContext.Invalid;
		}

		/// <summary>
		/// <para>点号后面是不是跟着成员名</para>
		/// <para>数字后面跟着数字时仍然是数字（例如 10.5），不补全成员；</para>
		/// <para>后面没有内容（10.）或者不是标识符的起始字符（10.;）也不补全成员</para>
		/// </summary>
		private static bool IsFollowedByMemberName(string text, int dot)
		{
			if (dot + 1 >= text.Length) return false;
			return IsIdentifierStart(text[dot + 1]);
		}

		/// <summary>
		/// 指定位置的引号是不是字符串常量的结束引号
		/// </summary>
		private static bool IsStringLiteralEnd(string text, int quotePosition, int limit)
		{
			char quote = text[quotePosition];
			int i = quotePosition - 1;
			while (i >= limit)
			{
				if (text[i] == '\\')
				{
					i -= 2;
					continue;
				}
				if (text[i] == quote) return true;
				i--;
			}
			return false;
		}

		/// <summary>
		/// <para>字符串常量之后的补全：string 的实例属性与实例方法</para>
		/// <para>另外还有适用于 string 的扩展方法</para>
		/// </summary>
		private static TemplateCompletionResult GetStringMemberItems(int dot, int wordStart, int wordEnd,
			int effectiveCaret, string prefix, List<string> visibleNamespaces)
		{
			var items = new List<TemplateCompletionEntry>();
			items.AddRange(ToEntries(ScriptTypeResolver.GetInstanceMembers(typeof(string))));
			items.AddRange(ToEntries(ScriptTypeResolver.GetExtensionMethods(typeof(string), visibleNamespaces)));

			int start = dot >= effectiveCaret ? effectiveCaret : wordStart;
			return new TemplateCompletionResult(start, wordEnd - start, items, HasMatch(items, prefix));
		}

		/// <summary>
		/// <para>数字常量之后的补全：数字类型的实例属性与实例方法</para>
		/// <para>例如 10.ToString() 中的 ToString</para>
		/// </summary>
		private static TemplateCompletionResult GetNumberMemberItems(string text, int dot, int limit,
			int wordStart, int wordEnd, int effectiveCaret, string prefix, List<string> visibleNamespaces)
		{
			var items = new List<TemplateCompletionEntry>();
			Type type = ScriptTypeResolver.GetLiteralQualifierType(text, dot, limit);
			if (type != null)
			{
				items.AddRange(ToEntries(ScriptTypeResolver.GetInstanceMembers(type)));
				items.AddRange(ToEntries(ScriptTypeResolver.GetExtensionMethods(type, visibleNamespaces)));
			}

			int start = dot >= effectiveCaret ? effectiveCaret : wordStart;
			return new TemplateCompletionResult(start, wordEnd - start, items, HasMatch(items, prefix));
		}

		/// <summary>
		/// <para>对象初始化器中的属性补全</para>
		/// <para>new { ... } 创建的是匿名对象，属性名由用户自己指定，不提供属性名补全；</para>
		/// <para>new 类型 { ... } 创建的是指定类型的实例，补全给出该类型的属性列表；</para>
		/// <para>数组、列表、集合、字典等使用的是元素初始化器，也不提供属性名补全。</para>
		/// </summary>
		private static TemplateCompletionResult GetInitializerItems(TemplateObjectInitializer.Context context,
			int wordStart, int wordEnd, string prefix)
		{
			// 匿名对象：属性名是用户自己定的
			if (context.Kind == TemplateObjectInitializer.InitializerKind.Anonymous)
			{
				return TemplateCompletionResult.Empty;
			}

			// 数组、集合、字典等使用的是元素初始化器
			if (context.IsArray || IsCollectionType(context)) return TemplateCompletionResult.Empty;

			var items = new List<TemplateCompletionEntry>();
			Type clrType = ScriptTypeResolver.Resolve(context.TypeName);
			if (clrType != null)
			{
				items.AddRange(ToEntries(ScriptTypeResolver.GetWritableProperties(clrType)));
			}
			else
			{
				// 项目自身的类型（VS 中无法加载程序集）：成员信息来自源代码
				foreach (var member in TemplateProjectInfo.GetSourceMembers(context.BaseTypeName))
				{
					if (member.Kind != "属性") continue;
					string description = member.Kind + " " + member.DisplayText;
					if (!string.IsNullOrEmpty(member.Summary)) description += "\n" + member.Summary.Trim();
					items.Add(new TemplateCompletionEntry(member.Name, member.Name, description,
						TemplateCompletionKind.Property));
				}
			}

			// 已经写过的属性不再补全
			items = ExcludeAssignedProperties(items, context.AssignedProperties);
			return new TemplateCompletionResult(wordStart, wordEnd - wordStart, items, HasMatch(items, prefix));
		}

		/// <summary>
		/// <para>排除初始化器中已经写过的属性</para>
		/// </summary>
		/// <param name="items">属性列表</param>
		/// <param name="assigned">已经写过的属性名</param>
		private static List<TemplateCompletionEntry> ExcludeAssignedProperties(List<TemplateCompletionEntry> items,
			List<string> assigned)
		{
			if (items == null || items.Count == 0) return items;
			if (assigned == null || assigned.Count == 0) return items;

			var result = new List<TemplateCompletionEntry>();
			foreach (var item in items)
			{
				bool exists = false;
				foreach (string name in assigned)
				{
					if (!string.Equals(name, item.DisplayText, StringComparison.OrdinalIgnoreCase)) continue;
					exists = true;
					break;
				}
				if (exists) continue;
				result.Add(item);
			}
			return result;
		}

		/// <summary>
		/// <para>是否是集合类型（数组、列表、集合、字典、ExpandoObject 等）</para>
		/// <para>这些类型使用的是元素初始化器，初始化器中写的是元素而不是属性</para>
		/// </summary>
		private static bool IsCollectionType(TemplateObjectInitializer.Context context)
		{
			if (context == null) return false;
			Type clrType = ScriptTypeResolver.Resolve(context.TypeName);
			if (clrType != null)
			{
				if (clrType.IsArray) return true;
				if (clrType == typeof(string)) return false;
				return typeof(System.Collections.IEnumerable).IsAssignableFrom(clrType);
			}
			return TemplateObjectInitializer.IsCollectionTypeName(context.BaseTypeName);
		}

		/// <summary>
		/// 通用的补全列表：关键字、类型、内置对象、局部变量与命名空间
		/// </summary>
		private static TemplateCompletionResult GetGeneralItems(TemplateDocument document, TemplateRegion region, int caret,
			int wordStart, int wordEnd, string prefix, List<string> visibleNamespaces, bool includeNamespaces)
		{
			var items = new List<TemplateCompletionEntry>();
			items.AddRange(ToEntries(AScriptSymbols.Keywords));
			items.AddRange(ToEntries(AScriptSymbols.LinqKeywords));
			items.AddRange(GetTypeItems(prefix, visibleNamespaces));
			items.AddRange(ToEntries(AScriptSymbols.Builtins));
			items.AddRange(GetVariableItems(document, region, caret));
			items.AddRange(GetMethodItems(document, region));
			if (includeNamespaces)
			{
				items.AddRange(Limit(GetNamespaceItems(), prefix, MaxItems));
			}
			return new TemplateCompletionResult(wordStart, wordEnd - wordStart, items, HasMatch(items, prefix));
		}

		/// <summary>
		/// <para>按文本变化前后的内容计算补全查询时应该使用的光标位置</para>
		/// <para>编辑器在文本变化的过程中还没有移动光标，光标的位置不可靠，</para>
		/// <para>而触发位置也落在刚输入的字符上；</para>
		/// <para>比较变化前后的文本可以直接定位刚输入（或刚删除）的字符，位置最准确，</para>
		/// <para>这样「正在输入的内容」与补全列表的顺序都不会错</para>
		/// </summary>
		/// <param name="beforeText">变化之前的文本（没有时用 null）</param>
		/// <param name="afterText">变化之后的文本</param>
		/// <param name="caret">编辑器给出的光标位置</param>
		/// <param name="triggerChar">触发补全的字符（删除字符与主动触发时为 '\0'）</param>
		/// <param name="isDeletion">是否是删除字符引起的触发</param>
		public static int GetEffectiveCaretByChange(string beforeText, string afterText, int caret, char triggerChar,
			bool isDeletion)
		{
			if (afterText == null) return caret;
			if (caret < 0) caret = 0;
			if (caret > afterText.Length) caret = afterText.Length;

			// 没有变化之前的文本时只能按光标位置推算
			if (beforeText == null)
			{
				return GetEffectiveCaret(afterText, caret, caret, triggerChar, isDeletion);
			}

			// 只处理单个字符的变化（输入或删除一个字符）
			int difference = afterText.Length - beforeText.Length;
			if (difference != 1 && difference != -1)
			{
				return GetEffectiveCaret(afterText, caret, caret, triggerChar, isDeletion);
			}

			// 变化的位置：变化前后的内容相同的部分之后
			int position = CommonPrefixLength(beforeText, afterText);

			if (isDeletion)
			{
				// 被删除的字符就在变化的位置上，删除之后光标也停在那里
				if (difference == -1 && position < beforeText.Length) return position;
			}
			else
			{
				// 刚输入的字符就在变化的位置上，查询的位置在它之后
				if (difference == 1 && position < afterText.Length)
				{
					if (triggerChar == '\0' || afterText[position] == triggerChar) return position + 1;
				}
			}

			return GetEffectiveCaret(afterText, caret, caret, triggerChar, isDeletion);
		}

		/// <summary>
		/// <para>两个文本开头相同的部分的长度</para>
		/// </summary>
		private static int CommonPrefixLength(string first, string second)
		{
			if (first == null || second == null) return 0;
			int length = first.Length < second.Length ? first.Length : second.Length;
			int i = 0;
			while (i < length && first[i] == second[i]) i++;
			return i;
		}

		/// <summary>
		/// <para>是否有补全项与正在输入的内容匹配</para>
		/// <para>没有匹配项时补全列表中什么也看不到，应当关闭补全列表</para>
		/// <para>匹配规则与补全项管理者一致：</para>
		/// <para>正在输入的内容只有一个字符时不过滤（此时列表中显示全部内容），</para>
		/// <para>多个字符时按模糊匹配判断（逐个字符按顺序匹配，忽略大小写）</para>
		/// </summary>
		private static bool HasMatch(List<TemplateCompletionEntry> items, string prefix)
		{
			if (items == null || items.Count == 0) return false;
			if (string.IsNullOrEmpty(prefix)) return true;
			// 正在输入的内容只有一个字符时不过滤：补全列表仍然会弹出（显示全部内容）
			if (prefix.Length <= 1) return true;
			foreach (var item in items)
			{
				// 过滤时用补全项用于匹配的文本（与补全项管理者一致）
				string text = string.IsNullOrEmpty(item.FilterText) ? item.DisplayText : item.FilterText;
				if (IsMatch(text, prefix)) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>计算补全查询时应该使用的光标位置</para>
		/// <para>编辑器在文本变化的过程中还没有移动光标，触发位置也正好落在刚输入的字符上，</para>
		/// <para>此时按光标位置算出来的「正在输入的内容」少一个字符，</para>
		/// <para>补全列表的顺序就会停留在上一个前缀上</para>
		/// <para>（例如输入 tem、删除、再输入 tem，列表的顺序就不对了），</para>
		/// <para>因此这里按触发位置与触发字符把光标位置修正到刚输入的字符之后</para>
		/// </summary>
		/// <param name="text">当前的文本</param>
		/// <param name="caret">编辑器给出的光标位置</param>
		/// <param name="triggerPosition">触发补全的位置</param>
		/// <param name="triggerChar">触发补全的字符（删除字符与主动触发时为 '\0'）</param>
		/// <param name="isDeletion">是否是删除字符引起的触发</param>
		public static int GetEffectiveCaret(string text, int caret, int triggerPosition, char triggerChar,
			bool isDeletion)
		{
			if (text == null) return caret;
			if (caret < 0) caret = 0;
			if (caret > text.Length) caret = text.Length;
			if (triggerPosition < 0) triggerPosition = caret;
			if (triggerPosition > text.Length) triggerPosition = text.Length;

			// 删除字符：删除之后的光标在被删除字符的位置上
			// （Backspace 删除的是光标前面的字符，Delete 删除的是光标处的字符，
			//   两种情况下删除之后的光标都在被删除字符的位置上）
			if (isDeletion) return Math.Min(triggerPosition, caret);

			// 主动触发补全（Ctrl+Space）与自行重新计算：按光标位置计算
			if (triggerChar == '\0') return caret;

			// 触发位置落在刚输入的字符上：光标在它之后
			if (triggerPosition < text.Length && text[triggerPosition] == triggerChar)
			{
				return triggerPosition + 1;
			}

			// 编辑器还没有移动光标（光标停在刚输入的字符上）：光标在它之后
			if (caret == triggerPosition && caret < text.Length && text[caret] == triggerChar)
			{
				return caret + 1;
			}

			// 光标还在触发位置之前：编辑器还没有移动光标，用触发位置
			if (triggerPosition > caret) return triggerPosition;

			return caret;
		}

		/// <summary>
		/// <para>获取光标处正在输入的内容（用于与补全项比较）</para>
		/// <para>脚本关键字（@lang）的 @ 是关键字的一部分，因此正在输入的内容也带上 @</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static string GetTypedPrefix(TemplateDocument document, int caret)
		{
			if (document == null) return string.Empty;
			string text = document.Text;
			if (caret < 0 || caret > text.Length) return string.Empty;

			// 脚本关键字：正在输入的是 @lang 这样的关键字，@ 也算在内
			var region = document.FindRegion(caret);
			if (region != null && CanComplete(region)
				&& TemplateScriptKeyword.TryGetTyped(document, region, caret, out int keywordStart, out string typed)
				&& caret > keywordStart && caret <= keywordStart + typed.Length)
			{
				return text.Substring(keywordStart, caret - keywordStart);
			}

			int start = caret;
			while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
			return text.Substring(start, caret - start);
		}

		/// <summary>
		/// <para>指定位置是否是脚本关键字之后（补全脚本语言）的位置</para>
		/// <para>例如 @@lang 之后：关键字与光标之间只有空白</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsScriptKeywordValuePosition(TemplateDocument document, int caret)
		{
			if (document == null) return false;
			if (caret < 0 || caret > document.Text.Length) return false;
			var region = document.FindRegion(caret);
			if (region == null) return false;
			if (region.Type != TemplateRegionType.ScriptLine && region.Type != TemplateRegionType.ScriptBlock) return false;
			if (!TemplateScriptKeyword.TryGetTyped(document, region, caret, out int keywordStart, out string typed)) return false;
			if (!TemplateScriptKeyword.TryFind(typed, out string name, out string description, false)) return false;
			// 只有 @lang 之后才有脚本语言
			if (!string.Equals(name, "@lang", StringComparison.Ordinal)) return false;
			int keywordEnd = keywordStart + typed.Length;
			// 关键字之后（关键字与光标之间只有空白）
			if (caret <= keywordEnd) return false;
			return document.Text.Substring(keywordEnd, caret - keywordEnd).Trim().Length == 0;
		}

		/// <summary>
		/// <para>补全列表中默认选中的项</para>
		/// <para>总是选中第一项：补全列表滚动条的位置由选中的项决定，</para>
		/// <para>没有选中项时列表会保留上一次的滚动位置</para>
		/// <para>（输入 t 再删除再输入 t 时，滚动条会停在下面而不是回到第一条记录）</para>
		/// <para>补全列表已经按匹配程度排序，第一项就是匹配得最好的项</para>
		/// <para>（委托类型的参数中不选中任何项，否则输入 =&gt; 时会把补全项上屏）</para>
		/// </summary>
		/// <param name="result">补全结果</param>
		/// <param name="suppressSelection">是否不选中任何项</param>
		/// <returns>补全项的序号，不选中时返回 -1</returns>
		public static int GetPreselectedIndex(TemplateCompletionResult result, bool suppressSelection)
		{
			if (suppressSelection) return -1;
			if (result == null || result.Items.Count == 0) return -1;
			// 总是选中第一项，列表的滚动条才会回到第一条记录处
			return 0;
		}

		/// <summary>
		/// <para>指定位置所在的参数是不是委托类型</para>
		/// <para>调用方法时如果参数是委托类型，通常会写 lambda 表达式，</para>
		/// <para>此时不能默认选中补全项，也不能把补全项上屏覆盖用户自己写的参数名</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsInDelegateArgument(TemplateDocument document, int caret)
		{
			ScriptCallContext context = GetCallContext(document, caret);
			return context != null && context.IsDelegateArgument;
		}

		/// <summary>
		/// <para>指定位置是不是委托类型参数中 lambda 参数的部分（=&gt; 之前）</para>
		/// <para>调用方法时如果参数是委托类型，通常会写 lambda 表达式（x =&gt; x.Name）：</para>
		/// <para>1、lambda 箭头的参数部分（x）不能把补全项上屏，否则会覆盖用户自己写的参数名；</para>
		/// <para>2、箭头之后（x.Name）按正常的补全逻辑处理。</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		public static bool IsInDelegateArgumentParameter(TemplateDocument document, int caret)
		{
			ScriptCallContext context = GetCallContext(document, caret, out int caretInRegion);
			if (context == null || !context.IsDelegateArgument) return false;
			// 光标之前已经有 lambda 箭头：光标在箭头之后，按正常逻辑处理
			if (context.LambdaArrowStart >= 0 && caretInRegion > context.LambdaArrowStart) return false;
			return true;
		}

		/// <summary>
		/// <para>指定位置输入字符时，是不是委托类型参数中 lambda 参数的部分（=&gt; 之前）</para>
		/// <para>刚输入的字符可能是箭头（=&gt;）的一部分，这时仍然属于参数部分，不上屏补全项</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="position">刚输入的字符的位置（文档偏移）</param>
		/// <param name="typedChar">刚输入的字符</param>
		public static bool IsInDelegateArgumentParameter(TemplateDocument document, int position, char typedChar)
		{
			if (document == null) return false;
			string text = document.Text;
			if (text == null) return false;

			// 刚输入的字符可能已经在文本中（编辑器给出的位置是字符之前），也可能还没有
			int effectiveCaret = position;
			if (position >= 0 && position < text.Length && text[position] == typedChar) effectiveCaret = position + 1;

			ScriptCallContext context = GetCallContext(document, effectiveCaret, out int caretInRegion);
			if (context == null || !context.IsDelegateArgument) return false;
			// 还没有 lambda 箭头：整个参数都不上屏
			if (context.LambdaArrowStart < 0) return true;

			// 刚输入的字符是不是箭头（=>）的一部分：是的话仍然属于参数部分
			int charIndex = position - effectiveCaret + caretInRegion;
			if (charIndex == context.LambdaArrowStart || charIndex == context.LambdaArrowEnd - 1) return true;

			// 箭头之后：按正常逻辑处理
			return false;
		}

		/// <summary>
		/// <para>光标所在的调用</para>
		/// <para>用于判断参数的类型是不是委托</para>
		/// </summary>
		private static ScriptCallContext GetCallContext(TemplateDocument document, int caret)
		{
			return GetCallContext(document, caret, out int caretInRegion);
		}

		/// <summary>
		/// <para>光标所在的调用</para>
		/// <para>用于判断参数的类型是不是委托</para>
		/// </summary>
		private static ScriptCallContext GetCallContext(TemplateDocument document, int caret, out int caretInRegion)
		{
			caretInRegion = 0;
			if (document == null) return null;
			if (caret < 0 || caret > document.Text.Length) return null;

			TemplateRegion region = document.FindRegion(caret);
			if (!CanComplete(region)) return null;
			if (TemplateScript.IsInString(document, region, caret)) return null;

			string script = document.GetScriptText(region);
			caretInRegion = caret - region.ContentStart;
			List<ScriptVariable> variables = GetVariables(document, region, caret);
			List<string> namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
			return ScriptCallAnalyzer.Analyze(script, caretInRegion, variables, namespaces);
		}

		#region 排序

		/// <summary>
		/// <para>补全项的匹配情况</para>
		/// </summary>
		private struct MatchInfo
		{
			/// <summary>匹配的起始下标，没有匹配时为 int.MaxValue</summary>
			public int StartIndex;
			/// <summary>连续匹配的字符数</summary>
			public int MatchCount;
			/// <summary>匹配时的大小写是否完全一致</summary>
			public bool CaseExact;
		}

		/// <summary>
		/// <para>按匹配程度对补全列表排序</para>
		/// <para>优先级：匹配起始下标 → 匹配数 → 大小写一致 → 补全项字符串排序</para>
		/// <para>匹配起始下标：正在输入的内容在补全项中开始匹配的位置，越小越靠前；</para>
		/// <para>匹配数：连续匹配的字符数，越多越靠前；</para>
		/// <para>大小写一致：大小写完全相同的项比忽略大小写的项靠前；</para>
		/// <para>补全项字符串排序：以上都相同时按补全项的字符串排序。</para>
		/// </summary>
		/// <param name="items">补全项列表（就地排序）</param>
		/// <param name="prefix">正在输入的内容</param>
		public static void SortItems(List<TemplateCompletionEntry> items, string prefix)
		{
			if (items == null || items.Count < 2) return;
			string text = prefix ?? string.Empty;

			// 记录原来的序号，保证排序结果稳定
			var indexed = new List<KeyValuePair<int, TemplateCompletionEntry>>(items.Count);
			for (int i = 0; i < items.Count; i++)
			{
				indexed.Add(new KeyValuePair<int, TemplateCompletionEntry>(i, items[i]));
			}
			indexed.Sort(delegate (KeyValuePair<int, TemplateCompletionEntry> a, KeyValuePair<int, TemplateCompletionEntry> b)
			{
				int result = Compare(a.Value, b.Value, text);
				if (result != 0) return result;
				return a.Key.CompareTo(b.Key);
			});
			for (int i = 0; i < indexed.Count; i++)
			{
				items[i] = indexed[i].Value;
			}
		}

		/// <summary>
		/// 比较两个补全项的匹配程度
		/// </summary>
		private static int Compare(TemplateCompletionEntry a, TemplateCompletionEntry b, string prefix)
		{
			MatchInfo ma = Match(a.DisplayText, prefix);
			MatchInfo mb = Match(b.DisplayText, prefix);

			// 匹配起始下标：越小越靠前
			int result = ma.StartIndex.CompareTo(mb.StartIndex);
			if (result != 0) return result;
			// 匹配数：越多越靠前
			result = mb.MatchCount.CompareTo(ma.MatchCount);
			if (result != 0) return result;
			// 大小写一致：完全一致的靠前
			result = mb.CaseExact.CompareTo(ma.CaseExact);
			if (result != 0) return result;
			// 补全项字符串排序
			result = string.Compare(a.DisplayText, b.DisplayText, StringComparison.OrdinalIgnoreCase);
			if (result != 0) return result;
			return string.Compare(a.DisplayText, b.DisplayText, StringComparison.Ordinal);
		}

		/// <summary>
		/// <para>计算正在输入的内容与补全项的匹配情况</para>
		/// <para>匹配方式与编辑器的模糊匹配一致：</para>
		/// <para>按顺序逐个字符地匹配（忽略大小写），匹配不上时该补全项排在最后。</para>
		/// <para><b>匹配的起始位置按忽略大小写的结果计算</b>：</para>
		/// <para>先找大小写完全一致的匹配会让「Template」这样的名字匹配到后面的大写字母上</para>
		/// <para>（Template 中第二个 t 在「Tem」之后），排序时就会排在 System 后面。</para>
		/// </summary>
		/// <param name="candidate">补全项</param>
		/// <param name="prefix">正在输入的内容</param>
		private static MatchInfo Match(string candidate, string prefix)
		{
			var info = new MatchInfo { StartIndex = int.MaxValue, MatchCount = 0, CaseExact = false };
			if (string.IsNullOrEmpty(candidate)) return info;
			// 没有正在输入的内容：所有项都一样，最终按字符串排序
			if (string.IsNullOrEmpty(prefix))
			{
				info.StartIndex = 0;
				info.CaseExact = true;
				return info;
			}

			int start;
			int count;
			if (!TryMatch(candidate, prefix, out start, out count)) return info;

			info.StartIndex = start;
			info.MatchCount = count;
			// 大小写是否完全一致单独判断：匹配位置相同时，完全一致的排在前面
			info.CaseExact = IsExactMatchAt(candidate, prefix, start);
			return info;
		}

		/// <summary>
		/// <para>在补全项中查找正在输入的内容</para>
		/// <para>按顺序逐个字符地匹配（忽略大小写），返回匹配的起始下标与连续匹配的字符数。</para>
		/// </summary>
		/// <param name="candidate">补全项</param>
		/// <param name="prefix">正在输入的内容</param>
		/// <param name="start">匹配的起始下标</param>
		/// <param name="matchCount">连续匹配的字符数</param>
		/// <returns>匹配成功时返回 true</returns>
		private static bool TryMatch(string candidate, string prefix, out int start, out int matchCount)
		{
			start = 0;
			matchCount = 0;
			int index = 0;
			int first = -1;
			int last = -2;
			int run = 0;
			for (int i = 0; i < candidate.Length && index < prefix.Length; i++)
			{
				if (char.ToUpperInvariant(candidate[i]) != char.ToUpperInvariant(prefix[index])) continue;
				if (first < 0) first = i;
				// 连续匹配时延长连续的长度，否则重新开始
				run = (i == last + 1) ? run + 1 : 1;
				last = i;
				if (run > matchCount) matchCount = run;
				index++;
			}
			if (index < prefix.Length) return false;
			start = first;
			return true;
		}

		/// <summary>
		/// <para>从指定位置开始，大小写是否完全一致地匹配</para>
		/// <para>用于判断匹配的大小写是否一致：</para>
		/// <para>第一个字符必须就在该位置上，否则不算一致</para>
		/// </summary>
		/// <param name="candidate">补全项</param>
		/// <param name="prefix">正在输入的内容</param>
		/// <param name="start">匹配的起始下标</param>
		private static bool IsExactMatchAt(string candidate, string prefix, int start)
		{
			if (start < 0 || start >= candidate.Length) return false;
			if (candidate[start] != prefix[0]) return false;
			int index = 1;
			for (int i = start + 1; i < candidate.Length && index < prefix.Length; i++)
			{
				if (candidate[i] == prefix[index]) index++;
			}
			return index >= prefix.Length;
		}

		#endregion


		/// <summary>
		/// <para>是否有比已输入内容更完整的补全项</para>
		/// <para>有的话输入空格或者点号时把选中的项上屏，没有的话只关闭补全列表</para>
		/// </summary>
		public static bool HasLongerMatch(TemplateCompletionResult result, string prefix)
		{
			if (result == null || result.Items.Count == 0) return false;
			if (string.IsNullOrEmpty(prefix)) return false;

			foreach (var item in result.Items)
			{
				if (item.DisplayText.Length > prefix.Length
					&& item.DisplayText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// <para>补全项的排序文字</para>
		/// <para>编辑器按排序文字排列补全列表，用序号前缀保留补全引擎给出的顺序</para>
		/// <para>（编辑器的过滤不会改变顺序，顺序由这里决定）</para>
		/// </summary>
		/// <param name="index">补全项在列表中的序号</param>
		/// <param name="displayText">补全项的显示文字</param>
		public static string GetSortText(int index, string displayText)
		{
			return index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture)
				+ (displayText ?? string.Empty);
		}

		/// <summary>
		/// <para>输入标识符字符之后是否要重新计算补全内容</para>
		/// <para>编辑器只会过滤已经显示的补全列表，不会重新查询补全源，</para>
		/// <para>因此删除字符之后列表的顺序会停留在删除之前的状态</para>
		/// <para>（例如输入 tem、删除、再输入 tem，列表的顺序就不对了），</para>
		/// <para>所以输入标识符字符时要按新的前缀重新查询一次</para>
		/// </summary>
		/// <param name="typedChar">刚输入的字符</param>
		/// <param name="listOpen">补全列表当前是否处于显示状态</param>
		public static bool ShouldRecomputeOnTypedChar(char typedChar, bool listOpen)
		{
			return GetCharAction(typedChar, listOpen) == CompletionCharAction.Recompute;
		}

		/// <summary>
		/// <para>输入字符之后补全列表要做什么</para>
		/// <para>该逻辑放在引擎中，编辑器只负责执行，便于编写单元测试</para>
		/// </summary>
		/// <param name="typedChar">刚输入的字符</param>
		/// <param name="listOpen">补全列表当前是否处于显示状态</param>
		public static CompletionCharAction GetCharAction(char typedChar, bool listOpen)
		{
			return GetCharAction(typedChar, listOpen, false);
		}

		/// <summary>
		/// <para>输入字符之后补全列表要做什么</para>
		/// <para>该逻辑放在引擎中，编辑器只负责执行，便于编写单元测试</para>
		/// </summary>
		/// <param name="typedChar">刚输入的字符</param>
		/// <param name="listOpen">补全列表当前是否处于显示状态</param>
		/// <param name="suppressCommit">是否不上屏选中的补全项</param>
		public static CompletionCharAction GetCharAction(char typedChar, bool listOpen, bool suppressCommit)
		{
			if (typedChar == '\0') return CompletionCharAction.None;

			// 标识符中的字符（字母、数字、下划线）不会结束补全，要按新的前缀重新计算
			if (char.IsLetterOrDigit(typedChar) || typedChar == '_')
			{
				return listOpen ? CompletionCharAction.Recompute : CompletionCharAction.None;
			}

			// 委托类型的参数中通常写的是 lambda 表达式（x => ...）：
			// lambda 参数的部分（箭头之前）不能把选中的补全项上屏，
			// 否则会覆盖用户自己写的参数名
			// （箭头之后按正常逻辑处理）
			if (suppressCommit)
			{
				return listOpen ? CompletionCharAction.Dismiss : CompletionCharAction.None;
			}

			// 分号结束一条语句：选中的补全项照常上屏（上屏的是正在输入的标识符），
			// 补全列表随之隐藏
			if (typedChar == ';') return listOpen ? CompletionCharAction.Commit : CompletionCharAction.None;

			// 其它会结束补全的字符（空格、点号、运算符等）：把选中的补全项上屏
			if (IsCommitCharacter(typedChar)) return CompletionCharAction.Commit;

			return CompletionCharAction.None;
		}

		/// <summary>
		/// <para>记录刚刚有补全项上屏</para>
		/// <para>补全项上屏时会插入补全项的文字，编辑器会因此再触发一次补全，</para>
		/// <para>这一次补全中只剩下刚刚上屏的那一项，补全列表会再次弹出来</para>
		/// </summary>
		public static void MarkCommit()
		{
			_lastCommitTicks = Environment.TickCount;
			_hasCommit = true;
			_commitCount++;
			_committedText = null;
		}

		/// <summary>
		/// <para>补全项上屏的次数</para>
		/// <para>在安排「重新计算补全内容」时记下当时的次数，执行时次数变了就说明</para>
		/// <para>中间有补全项上屏，这次重新计算的内容已经过期，不能再显示补全列表</para>
		/// </summary>
		public static int CommitCount
		{
			get { return _commitCount; }
		}

		/// <summary>
		/// <para>记录刚刚上屏的补全项的文字</para>
		/// <para>上屏之后光标处的文字就是补全项的文字，编辑器按这个文字过滤补全项，</para>
		/// <para>列表中只剩下刚刚上屏的那一项，因此这时不要再显示补全列表</para>
		/// </summary>
		/// <param name="text">上屏的补全项的文字</param>
		public static void MarkCommittedText(string text)
		{
			_committedText = text;
		}

		/// <summary>
		/// <para>刚刚上屏的补全项的文字（没有记录时返回 null）</para>
		/// </summary>
		public static string CommittedText
		{
			get { return _committedText; }
		}

		/// <summary>
		/// <para>刚刚是否有补全项上屏</para>
		/// <para>上屏之后编辑器触发的那一次补全要忽略掉，否则列表会再次弹出来</para>
		/// </summary>
		public static bool IsRecentCommit()
		{
			return _hasCommit && Environment.TickCount - _lastCommitTicks < CommitIgnoreMilliseconds;
		}

		/// <summary>
		/// <para>正在输入的内容是不是刚刚上屏的补全项</para>
		/// <para>是的话补全列表中只剩下这一项，列表会再次弹出来，因此不要显示</para>
		/// </summary>
		/// <param name="text">正在输入的内容</param>
		public static bool IsCommittedText(string text)
		{
			if (!IsRecentCommit()) return false;
			if (string.IsNullOrEmpty(_committedText)) return false;
			return string.Equals(text, _committedText, StringComparison.Ordinal);
		}

		/// <summary>
		/// <para>正在输入的内容是不是刚刚上屏的补全项的开头</para>
		/// <para>补全项上屏之后编辑器按插入的文字过滤补全项，</para>
		/// <para>列表中只剩下刚刚上屏的那一项，列表会再次弹出来，因此不要显示</para>
		/// </summary>
		/// <param name="text">正在输入的内容</param>
		public static bool IsCommittedTextPrefix(string text)
		{
			if (!IsRecentCommit()) return false;
			if (string.IsNullOrEmpty(_committedText)) return false;
			if (string.IsNullOrEmpty(text)) return false;
			return _committedText.StartsWith(text, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// <para>重新计算补全内容的内容是不是已经过期</para>
		/// <para>安排重新计算之后文本发生了变化（或者中间有补全项上屏），</para>
		/// <para>这次重新计算用的位置与正在输入的内容都已经过时，</para>
		/// <para>不能再显示补全列表（否则列表中只剩下上屏的那一项）</para>
		/// </summary>
		/// <param name="scheduledCommitCount">安排重新计算时的补全项上屏次数</param>
		/// <param name="scheduledTextVersion">安排重新计算时的文本版本号</param>
		/// <param name="currentCommitCount">当前的补全项上屏次数</param>
		/// <param name="currentTextVersion">当前的文本版本号</param>
		public static bool IsStaleRecompute(int scheduledCommitCount, int scheduledTextVersion,
			int currentCommitCount, int currentTextVersion)
		{
			if (currentCommitCount != scheduledCommitCount) return true;
			return currentTextVersion != scheduledTextVersion;
		}

		/// <summary>
		/// <para>补全项是不是与正在输入的内容匹配</para>
		/// <para>匹配方式与编辑器的模糊匹配一致：按顺序逐个字符地匹配（忽略大小写）</para>
		/// </summary>
		/// <param name="candidate">补全项的文字</param>
		/// <param name="prefix">正在输入的内容</param>
		public static bool IsMatch(string candidate, string prefix)
		{
			if (string.IsNullOrEmpty(candidate)) return false;
			if (string.IsNullOrEmpty(prefix)) return true;
			int start;
			int count;
			return TryMatch(candidate, prefix, out start, out count);
		}

		/// <summary>
		/// <para>取指定位置之前正在输入的标识符</para>
		/// <para>用于计算补全列表的过滤条件</para>
		/// </summary>
		/// <param name="text">文本内容</param>
		/// <param name="caret">位置（该位置之前的标识符）</param>
		public static string GetIdentifierBefore(string text, int caret)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (caret < 0) caret = 0;
			if (caret > text.Length) caret = text.Length;
			int start = caret;
			while (start > 0 && IsIdentifierChar(text[start - 1])) start--;
			if (start >= caret) return string.Empty;
			return text.Substring(start, caret - start);
		}

		/// <summary>
		/// <para>清除补全项上屏的记录（供单元测试使用）</para>
		/// </summary>
		internal static void ResetCommitState()
		{
			_lastCommitTicks = 0;
			_hasCommit = false;
			_commitCount = 0;
			_committedText = null;
		}

		/// <summary>
		/// <para>取刚输入的字符之前正在输入的标识符</para>
		/// <para>输入分号等结束补全的字符时，正在输入的内容在刚输入的字符之前，</para>
		/// <para>用它来判断有没有匹配的补全项（没有匹配项时只隐藏列表，不上屏）</para>
		/// </summary>
		/// <param name="text">文本内容</param>
		/// <param name="caret">刚输入的字符所在的位置（字符可能已经插入，也可能还没有插入）</param>
		/// <param name="typedChar">刚输入的字符</param>
		/// <param name="endPosition">正在输入的标识符之后的位置（查询补全项时用它）</param>
		/// <returns>正在输入的标识符，没有时返回空字符串</returns>
		public static string GetPrefixBeforeTypedChar(string text, int caret, char typedChar,
			out int endPosition)
		{
			endPosition = caret < 0 ? 0 : caret;
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (caret < 0) caret = 0;
			if (caret > text.Length) caret = text.Length;

			// 刚输入的字符可能已经插入到光标之前，也可能还没有插入，两种情况都要能处理
			int end = caret;
			if (end > 0 && text[end - 1] == typedChar) end--;

			// 正在输入的内容是紧挨着刚输入的字符的那个标识符
			int wordEnd = end - 1;
			if (wordEnd < 0 || !IsIdentifierChar(text[wordEnd])) return string.Empty;

			int wordStart = wordEnd;
			while (wordStart > 0 && IsIdentifierChar(text[wordStart - 1])) wordStart--;
			endPosition = wordEnd + 1;
			return text.Substring(wordStart, wordEnd - wordStart + 1);
		}

		/// <summary>
		/// <para>是否是结束补全的字符</para>
		/// <para>输入这些字符时，把补全列表中第一个匹配的补全项上屏并关闭列表；</para>
		/// <para>没有匹配的补全项时直接关闭列表</para>
		/// <para>变量名中可能出现的字符（字母、数字、下划线）不属于这一类</para>
		/// </summary>
		public static bool IsCommitCharacter(char c)
		{
			// 变量名中可以出现的字符不结束补全
			if (char.IsLetterOrDigit(c)) return false;
			if (c == '_') return false;
			// 引号、反斜杠是字符串的一部分，不结束补全
			if (c == '"' || c == '\'' || c == '`') return false;
			if (c == '\\') return false;
			// 控制字符不结束补全
			if (c == '\r' || c == '\n' || c == '\t') return false;
			return true;
		}

		/// <summary>
		/// <para>可能结束补全的字符</para>
		/// <para>用于编辑器的「可能提交补全项的字符」</para>
		/// </summary>
		public static IEnumerable<char> CommitCharacters
		{
			get
			{
				for (char c = ' '; c < 127; c++)
				{
					if (IsCommitCharacter(c)) yield return c;
				}
			}
		}

		private static List<TemplateCompletionEntry> ToEntries(IEnumerable<TemplateSymbol> symbols)
		{
			var items = new List<TemplateCompletionEntry>();
			foreach (var symbol in symbols)
			{
				items.Add(new TemplateCompletionEntry(symbol));
			}
			return items;
		}

		#region 脚本关键字与语句补全

		/// <summary>
		/// <para>脚本语言（@lang 之后可以填写的值）</para>
		/// <para>每一项：语言名、说明</para>
		/// </summary>
		private static readonly string[][] _languages = new[]
		{
			new[] { "csharp", "C# 脚本" },
			new[] { "js", "JavaScript 脚本" },
			new[] { "go", "Go 脚本" },
			new[] { "lua", "Lua 脚本" },
		};

		/// <summary>
		/// <para>脚本关键字的补全（例如 @@lang）</para>
		/// <para>脚本行以 @ 开头，因此模板中写作 @@lang：第一个 @ 是脚本行的标记，@lang 才是关键字</para>
		/// <para>关键字之后可以补全脚本语言（csharp、js、go、lua），多个语言之间用逗号分隔</para>
		/// <para>不是脚本关键字时返回 null，继续走其他的补全</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="wordStart">光标处标识符的起始位置</param>
		/// <param name="wordEnd">光标处标识符的结束位置</param>
		/// <param name="caret">光标位置</param>
		/// <param name="prefix">正在输入的内容</param>
		private static TemplateCompletionResult CompleteScriptKeyword(TemplateDocument document, TemplateRegion region,
			int wordStart, int wordEnd, int caret, string prefix)
		{
			if (region.Type != TemplateRegionType.ScriptLine && region.Type != TemplateRegionType.ScriptBlock) return null;
			// 关键字出现在光标所在行的行首（脚本块的中间同样可以输入关键字）
			if (!TemplateScriptKeyword.TryGetTyped(document, region, caret, out int keywordStart, out string typed)) return null;

			int typedEnd = keywordStart + typed.Length;

			// 正在输入关键字本身
			if (caret >= keywordStart && caret <= typedEnd)
			{
				var items = new List<TemplateCompletionEntry>();
				foreach (string[] keyword in TemplateScriptKeyword.Keywords)
				{
					if (!keyword[0].StartsWith(typed, StringComparison.OrdinalIgnoreCase)) continue;
					items.Add(new TemplateCompletionEntry(keyword[0], keyword[0], keyword[1], TemplateCompletionKind.Keyword));
				}
				if (items.Count == 0) return null;
				// 替换的范围包含 @，上屏之后才是 @@lang
				return new TemplateCompletionResult(keywordStart, wordEnd - keywordStart, items, HasMatch(items, typed));
			}

			// 关键字之后是脚本语言（只有 @lang 之后才有）
			if (!TemplateScriptKeyword.TryFind(typed, out string name, out string description, false)) return null;
			if (!string.Equals(name, "@lang", StringComparison.Ordinal)) return null;
			if (wordStart < typedEnd) return null;
			// 关键字与正在输入的内容之间的文本
			string between = document.Text.Substring(typedEnd, wordStart - typedEnd);
			if (!CanCompleteLanguages(between)) return null;

			var languageItems = new List<TemplateCompletionEntry>();
			foreach (string[] language in _languages)
			{
				languageItems.Add(new TemplateCompletionEntry(language[0], language[0], language[1], TemplateCompletionKind.Keyword));
			}
			return new TemplateCompletionResult(wordStart, wordEnd - wordStart, languageItems, HasMatch(languageItems, prefix));
		}

		/// <summary>
		/// <para>判断 @lang 之后是否可以继续填写脚本语言</para>
		/// <para>between 是关键字之后、正在输入的内容之前的文本：</para>
		/// <para>- 为空：正在填写第一个语言，可以补全；</para>
		/// <para>- 以逗号结尾：正在填写下一个语言，可以补全；</para>
		/// <para>- 其他：已经填写了一个语言，后面没有逗号，不能再补全</para>
		/// </summary>
		private static bool CanCompleteLanguages(string between)
		{
			if (between == null) return false;
			string text = between.Trim();
			// 正在填写第一个语言
			if (text.Length == 0) return true;
			// 逗号之后是新的语言
			bool hasComma = text.EndsWith(",");
			if (hasComma) text = text.Substring(0, text.Length - 1).Trim();
			// 逗号之前只能是语言名
			foreach (string part in text.Split(','))
			{
				string name = part.Trim();
				if (name.Length == 0) return false;
				foreach (char c in name)
				{
					if (!char.IsLetterOrDigit(c) && c != '_') return false;
				}
			}
			return hasComma;
		}

		/// <summary>
		/// <para>光标所在的脚本行是否是语句（using、parameter、context）</para>
		/// <para>语句关键字必须是该行的第一个单词，而且必须已经写完整：</para>
		/// <para>只写了一半时（例如 c、us）按普通的补全处理，</para>
		/// <para>否则输入 c 只会得到 context 一个语句关键字，Console 之类的补全项都没有了</para>
		/// <para>语句可以出现在脚本行、脚本块、表达式中，只要是脚本就可以写这些语句</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">光标所在的脚本区域</param>
		/// <param name="caret">光标位置</param>
		/// <param name="statementStart">语句关键字（或正在输入的关键字）的位置</param>
		private static bool TryGetStatementContext(TemplateDocument document, TemplateRegion region, int caret,
			out int statementStart)
		{
			statementStart = -1;
			if (document == null || region == null) return false;
			if (region.Type != TemplateRegionType.ScriptLine
				&& region.Type != TemplateRegionType.ScriptBlock
				&& region.Type != TemplateRegionType.Expression) return false;

			string content = document.GetScriptText(region);
			if (string.IsNullOrEmpty(content)) return false;

			int offset = caret - region.ContentStart;
			if (offset < 0) offset = 0;
			if (offset > content.Length) offset = content.Length;

			// 光标所在行的行首
			int lineStart = offset;
			while (lineStart > 0 && content[lineStart - 1] != '\n' && content[lineStart - 1] != '\r') lineStart--;

			// 行首到光标之间的内容
			string before = content.Substring(lineStart, offset - lineStart);
			int i = 0;
			while (i < before.Length && char.IsWhiteSpace(before[i])) i++;
			string lineText = before.Substring(i);

			// 该行的第一个单词
			int wordEnd = 0;
			while (wordEnd < lineText.Length && IsIdentifierChar(lineText[wordEnd])) wordEnd++;
			if (wordEnd == 0) return false;
			string word = lineText.Substring(0, wordEnd);

			statementStart = region.ContentStart + lineStart + i;

			// 已经完整写出语句关键字
			if (TemplateStatement.IsKeyword(word))
			{
				// 关键字之后已经出现分号，说明语句已经结束
				if (lineText.IndexOf(';', wordEnd) >= 0) return false;
				return true;
			}
			// 正在输入语句关键字的前缀（例如 us、para）：按普通的补全处理，
			// 语句关键字本身也在通用的补全列表中
			return false;
		}

		/// <summary>
		/// 统计空白分隔的单词数量（末尾的单词不计入）
		/// </summary>
		private static int CountWords(string text)
		{
			int count = 0;
			bool inWord = false;
			for (int i = 0; i < text.Length; i++)
			{
				if (char.IsWhiteSpace(text[i]))
				{
					inWord = false;
					continue;
				}
				if (!inWord)
				{
					inWord = true;
					count++;
				}
			}
			// 末尾的单词不完整（正在输入中），不算作已完成的单词
			return inWord ? count - 1 : count;
		}

		private static string GetFirstToken(string text)
		{
			string trimmed = text.TrimStart();
			int end = 0;
			while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end])) end++;
			return trimmed.Substring(0, end);
		}

		/// <summary>
		/// <para>语句的补全（using、parameter、context）</para>
		/// <para>using 之后补全命名空间；parameter、context 之后补全类型名</para>
		/// </summary>
		private static TemplateCompletionResult CompleteStatement(TemplateDocument document, TemplateRegion region,
			int statementStart, int wordStart, string prefix, string chain, List<string> visibleNamespaces)
		{
			string content = document.GetScriptText(region);
			int offset = wordStart - region.ContentStart;
			int start = statementStart - region.ContentStart;
			// 语句关键字到光标处单词之间的内容
			string before = offset > start ? content.Substring(start, offset - start) : string.Empty;
			string trimmed = before.TrimStart();

			// 当前处在第几个单词（空白分隔）
			int wordIndex = CountWords(trimmed);

			var items = new List<TemplateCompletionEntry>();

			// 语句关键字本身
			if (wordIndex == 0)
			{
				items.Add(new TemplateCompletionEntry("using", "using", "using 引入命名空间", TemplateCompletionKind.Keyword));
				items.Add(new TemplateCompletionEntry("parameter", "parameter", "parameter 声明模板参数", TemplateCompletionKind.Keyword));
				items.Add(new TemplateCompletionEntry("context", "context", "context 声明模板上下文变量", TemplateCompletionKind.Keyword));
				return new TemplateCompletionResult(wordStart, prefix.Length, items, HasMatch(items, prefix));
			}

			string statement = GetFirstToken(trimmed);
			if (string.Equals(statement, "using", StringComparison.OrdinalIgnoreCase))
			{
				// using 之后是命名空间
				if (!string.IsNullOrEmpty(chain))
				{
					// 输入了 . 号：补全下一级的命名空间
					items.AddRange(GetNamespaceChildItems(chain));
				}
				else
				{
					items.AddRange(Limit(GetNamespaceItems(), prefix, MaxItems));
				}
				return new TemplateCompletionResult(wordStart, prefix.Length, items, HasMatch(items, prefix));
			}
			if (string.Equals(statement, "parameter", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(statement, "context", StringComparison.OrdinalIgnoreCase))
			{
				// parameter / context 之后是参数名（字段名），再之后是类型名
				if (wordIndex < 2) return TemplateCompletionResult.Empty;
				if (!string.IsNullOrEmpty(chain))
				{
					// 输入了 . 号：补全命名空间中的类型与子命名空间（支持完整的命名空间类名）
					items.AddRange(GetNamespaceChildItems(chain));
					items.AddRange(GetNamespaceTypeItems(chain));
				}
				else
				{
					items.AddRange(GetTypeItems(prefix, visibleNamespaces));
					// 也可以补全命名空间本身（例如输入 Sys 得到 System）
					items.AddRange(Limit(GetNamespaceItems(), prefix, MaxItems));
				}
				return new TemplateCompletionResult(wordStart, prefix.Length, items, HasMatch(items, prefix));
			}
			return TemplateCompletionResult.Empty;
		}

		/// <summary>
		/// <para>限制补全项的数量</para>
		/// <para>与输入内容匹配的项目排在前面，避免一次返回上千项影响响应速度</para>
		/// </summary>
		private static List<TemplateCompletionEntry> Limit(List<TemplateCompletionEntry> items, string prefix, int max)
		{
			if (items.Count <= max && string.IsNullOrEmpty(prefix)) return items;
			var matched = new List<TemplateCompletionEntry>();
			var others = new List<TemplateCompletionEntry>();
			foreach (var item in items)
			{
				if (!string.IsNullOrEmpty(prefix)
					&& item.DisplayText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				{
					matched.Add(item);
				}
				else
				{
					others.Add(item);
				}
			}
			var result = new List<TemplateCompletionEntry>();
			foreach (var item in matched)
			{
				if (result.Count >= max) break;
				result.Add(item);
			}
			foreach (var item in others)
			{
				if (result.Count >= max) break;
				result.Add(item);
			}
			return result;
		}

		/// <summary>
		/// <para>命名空间的补全项</para>
		/// <para>前缀相同的命名空间合并成一项（只显示第一段），输入 . 号后再补全下一级</para>
		/// </summary>
		private static List<TemplateCompletionEntry> GetNamespaceItems()
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (string ns in TemplateProjectInfo.Namespaces)
			{
				string root = GetRootNamespace(ns);
				if (root.Length == 0) continue;
				if (!seen.Add(root)) continue;
				items.Add(new TemplateCompletionEntry(root, root, "命名空间", TemplateCompletionKind.Namespace));
			}
			foreach (string ns in _namespaces)
			{
				string root = GetRootNamespace(ns);
				if (root.Length == 0) continue;
				if (!seen.Add(root)) continue;
				items.Add(new TemplateCompletionEntry(root, root, "命名空间", TemplateCompletionKind.Namespace));
			}
			return items;
		}

		/// <summary>
		/// 命名空间的第一段（例如 System.Collections.Generic 的 System）
		/// </summary>
		private static string GetRootNamespace(string ns)
		{
			if (string.IsNullOrEmpty(ns)) return string.Empty;
			int dot = ns.IndexOf('.');
			return dot < 0 ? ns : ns.Substring(0, dot);
		}

		/// <summary>
		/// 某个命名空间的直接子命名空间
		/// </summary>
		private static List<TemplateCompletionEntry> GetNamespaceChildItems(string chain)
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			// 项目中的子命名空间与框架基础库中的子命名空间
			foreach (string child in TemplateProjectInfo.GetChildNamespaceNames(chain))
			{
				if (!seen.Add(child)) continue;
				items.Add(new TemplateCompletionEntry(child, child, "命名空间 " + chain + "." + child, TemplateCompletionKind.Namespace));
			}
			foreach (string child in TemplateProjectInfo.GetCoreChildNamespaceNames(chain))
			{
				if (!seen.Add(child)) continue;
				items.Add(new TemplateCompletionEntry(child, child, "命名空间 " + chain + "." + child, TemplateCompletionKind.Namespace));
			}
			return items;
		}

		/// <summary>
		/// 某个命名空间中的类型
		/// </summary>
		private static List<TemplateCompletionEntry> GetNamespaceTypeItems(string chain)
		{
			var items = new List<TemplateCompletionEntry>();
			foreach (string type in TemplateProjectInfo.GetTypesInNamespace(chain))
			{
				items.Add(new TemplateCompletionEntry(type, type, "类型 " + chain + "." + type, TemplateCompletionKind.Type));
			}
			return items;
		}

		/// <summary>
		/// <para>类型的补全项</para>
		/// <para>与 C# 一致：只提示已 using 的命名空间、当前命名空间及其上级命名空间中的类型，</para>
		/// <para>另外还有 int、string 等内置类型</para>
		/// <para>类型来自两处：项目中的类型与框架基础库（mscorlib 等）中的类型，</para>
		/// <para>没有项目信息时也能补全 System.Console 之类的框架类型</para>
		/// </summary>
		/// <param name="prefix">正在输入的内容</param>
		/// <param name="namespaces">可见的命名空间</param>
		private static List<TemplateCompletionEntry> GetTypeItems(string prefix, IEnumerable<string> namespaces)
		{
			var matched = new List<TemplateCompletionEntry>();
			var others = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			if (namespaces != null)
			{
				foreach (string ns in namespaces)
				{
					// 项目中的类型
					foreach (string name in TemplateProjectInfo.GetTypesInNamespace(ns))
					{
						AddTypeItem(matched, others, seen, name, prefix, ns);
					}
					// 框架基础库中的类型
					foreach (string name in TemplateProjectInfo.GetCoreTypeNames(ns))
					{
						AddTypeItem(matched, others, seen, name, prefix, ns);
					}
				}
			}
			matched.AddRange(others);
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (!seen.Add(symbol.Name)) continue;
				matched.Add(new TemplateCompletionEntry(symbol.Name, symbol.Name, symbol.Description, TemplateCompletionKind.Type));
			}
			return matched;
		}

		/// <summary>
		/// <para>加入一个类型的补全项</para>
		/// <para>与正在输入的内容相同的排在前面，其它的排在后面（数量有上限）</para>
		/// </summary>
		private static void AddTypeItem(List<TemplateCompletionEntry> matched, List<TemplateCompletionEntry> others,
			HashSet<string> seen, string name, string prefix, string ns)
		{
			if (!seen.Add(name)) return;
			bool isMatch = !string.IsNullOrEmpty(prefix)
				&& name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
			var entry = new TemplateCompletionEntry(name, name, GetTypeDescription(name, ns), TemplateCompletionKind.Type);
			if (isMatch)
			{
				if (matched.Count < MaxItems) matched.Add(entry);
			}
			else if (others.Count < MaxItems)
			{
				others.Add(entry);
			}
		}

		/// <summary>
		/// 类型的说明（带命名空间）
		/// </summary>
		private static string GetTypeDescription(string name, string ns)
		{
			string full = TemplateProjectInfo.GetTypeFullName(name);
			if (string.IsNullOrEmpty(full) && !string.IsNullOrEmpty(ns)) full = ns + "." + name;
			string description = string.IsNullOrEmpty(full) ? "类型" : "类型 " + full;
			string summary = TemplateProjectInfo.GetSourceTypeSummary(name);
			// 注释文本两边的空白要去掉
			if (!string.IsNullOrEmpty(summary)) return description + "\n" + summary.Trim();
			return description;
		}

		#endregion

		#region 成员补全

		/// <summary>
		/// <para>有限定符时的补全：命名空间、类型或变量的成员</para>
		/// <para>命名空间 → 子命名空间 + 命名空间中的类型；类型 → 静态属性、静态方法、内部类型；</para>
		/// <para>变量 → 实例属性、实例方法 + 已 using 命名空间中的扩展方法；</para>
		/// <para>方法链（orders.OrderByDescending(...).ToList()）→ 链结果的成员</para>
		/// </summary>
		/// <returns>限定符是否被识别（识别后即使没有成员也不再退回通用补全）</returns>
		private static bool TryGetQualifiedItems(TemplateDocument document, TemplateRegion region, int caret,
			string expression, List<string> visibleNamespaces, out List<TemplateCompletionEntry> items,
			out int partialLength)
		{
			items = new List<TemplateCompletionEntry>();
			partialLength = 0;
			if (string.IsNullOrEmpty(expression)) return false;

			if (string.Equals(expression, "output", StringComparison.OrdinalIgnoreCase))
			{
				items.AddRange(ToEntries(AScriptSymbols.OutputMembers));
				return true;
			}

			// 简单限定符：变量或类型
			if (expression.IndexOf('.') < 0 && expression.IndexOf('(') < 0)
			{
				// 匿名对象变量（var a = new { Age = 18 } 中的 a）：补全匿名对象的属性
				TemplateAnonymousType.Declaration anonymous = GetAnonymousTypeDeclaration(document, region, expression, caret);
				if (anonymous != null)
				{
					List<ScriptVariable> anonymousVariables = GetVariables(document, region, caret);
					foreach (var property in anonymous.Properties)
					{
						string typeName = TemplateAnonymousType.GetPropertyTypeName(document, region, anonymousVariables, property);
						string displayText = TemplateAnonymousType.GetPropertyDisplayText(property, typeName);
						items.Add(new TemplateCompletionEntry(property.Name, property.Name,
							"属性 " + displayText, TemplateCompletionKind.Property));
					}
					// 匿名类型同样继承 object，object 的方法也要补全
					AddObjectMembers(items);
					return true;
				}

				// 局部变量（含 lambda 参数、foreach 循环变量）：补全实例成员与扩展方法
				List<ScriptVariable> visibleVariables = GetVariables(document, region, caret);
				foreach (var variable in visibleVariables)
				{
					if (!string.Equals(variable.Name, expression, StringComparison.Ordinal)) continue;
					// 变量的类型是匿名类型时：补全匿名类型的属性
					// 变量自己的说明最准确（不同查询中的匿名类型都叫 'a）
					if (AddAnonymousTypeProperties(items, document, region, visibleVariables,
						variable.TypeName, caret, variable.TypeDescription))
					{
						return true;
					}
					AddInstanceMembers(items, ScriptTypeReference.FromTypeName(variable.TypeName), visibleNamespaces,
						GetAnonymousElementDescription(variable, visibleVariables));
					return true;
				}

				// LINQ 查询的范围变量（from x in list 中的 x）：补全实例成员与扩展方法
				string rangeTypeName = GetLinqRangeVariableTypeName(document, region, expression, caret);
				if (!string.IsNullOrEmpty(rangeTypeName))
				{
					// 范围变量的类型是匿名类型时：补全匿名类型的属性
					if (AddAnonymousTypeProperties(items, document, region, visibleVariables, rangeTypeName, caret))
					{
						return true;
					}
					AddInstanceMembers(items, ScriptTypeReference.FromTypeName(rangeTypeName), visibleNamespaces,
						TemplateAnonymousType.GetElementDescription(
							ScriptTypeResolver.GetElementTypeName(rangeTypeName), visibleVariables));
					return true;
				}

				// 类型：补全静态成员与内部类型
				Type qualifierType = ScriptTypeResolver.Resolve(expression);
				if (qualifierType != null)
				{
					items.AddRange(ToEntries(ScriptTypeResolver.GetStaticMembers(qualifierType)));
					items.AddRange(ToEntries(ScriptTypeResolver.GetNestedTypes(qualifierType)));
					return true;
				}

				// 命名空间：补全子命名空间与命名空间中的类型
				if (TemplateProjectInfo.IsNamespacePrefix(expression))
				{
					items.AddRange(GetNamespaceChildItems(expression));
					items.AddRange(GetNamespaceTypeItems(expression));
					return true;
				}
				return false;
			}

			// 方法链：orders.OrderByDescending(a => a.Created).ToList()
			var variables = GetVariables(document, region, caret);
			// 末尾的点号（例如 list..）不影响限定符
			string chain = expression.TrimEnd('.');
			var reference = ScriptExpressionResolver.Resolve(document, variables, chain, visibleNamespaces);
			if (reference != null && reference.HasMembers)
			{
				AddMembers(items, reference, visibleNamespaces, variables);
				return true;
			}

			// 成员名只写了一半（例如 list.As）：按限定符（list）给出成员
			int lastDot = chain.LastIndexOf('.');
			if (lastDot > 0 && lastDot < chain.Length - 1)
			{
				string qualifier = chain.Substring(0, lastDot);
				string partial = chain.Substring(lastDot + 1);
				if (IsIdentifier(partial))
				{
					ScriptTypeReference owner = ScriptExpressionResolver.Resolve(document, variables,
						qualifier, visibleNamespaces);
					if (owner != null && owner.HasMembers)
					{
						AddMembers(items, owner, visibleNamespaces, variables);
						partialLength = partial.Length;
						return true;
					}
				}
			}

			// 命名空间：补全子命名空间与命名空间中的类型
			if (TemplateProjectInfo.IsNamespacePrefix(chain))
			{
				items.AddRange(GetNamespaceChildItems(chain));
				items.AddRange(GetNamespaceTypeItems(chain));
				return true;
			}

			return false;
		}

		/// <summary>
		/// <para>取变量元素类型的补充说明</para>
		/// <para>元素是匿名类型时（例如 IEnumerable&lt;'a&gt;），给出匿名类型的定义；</para>
		/// <para>变量自己的说明最准确（不同查询中的匿名类型都叫 'a）</para>
		/// </summary>
		/// <param name="variable">变量</param>
		/// <param name="variables">可见的变量</param>
		private static string GetAnonymousElementDescription(ScriptVariable variable,
			IList<ScriptVariable> variables)
		{
			string elementTypeName = ScriptTypeResolver.GetElementTypeName(
				variable == null ? null : variable.TypeName);
			if (variable != null && !string.IsNullOrEmpty(variable.TypeDescription)
				&& ScriptAnonymousTypes.IsAnonymousName(elementTypeName))
			{
				return variable.TypeDescription;
			}
			return TemplateAnonymousType.GetElementDescription(elementTypeName, variables);
		}

		/// <summary>
		/// <para>补全某个类型的成员</para>
		/// <para>类型本身补全静态成员与内部类型，实例补全实例成员与扩展方法</para>
		/// </summary>
		/// <param name="items">补全项</param>
		/// <param name="reference">类型</param>
		/// <param name="visibleNamespaces">可见的命名空间（用于查找扩展方法）</param>
		/// <param name="variables">可见的变量</param>
		private static void AddMembers(List<TemplateCompletionEntry> items, ScriptTypeReference reference,
			List<string> visibleNamespaces, List<ScriptVariable> variables)
		{
			if (items == null || reference == null) return;
			if (reference.IsStatic)
			{
				// 类型本身：补全静态成员与内部类型
				items.AddRange(ToEntries(ScriptTypeResolver.GetStaticMembers(reference.ClrType)));
				items.AddRange(ToEntries(ScriptTypeResolver.GetNestedTypes(reference.ClrType)));
				return;
			}
			AddInstanceMembers(items, reference, visibleNamespaces,
				TemplateAnonymousType.GetElementDescription(reference.ElementTypeName, variables));
		}

		/// <summary>
		/// <para>补全类型的实例成员</para>
		/// <para>程序集中的类型给出实例成员与扩展方法；</para>
		/// <para>项目自身的类型（VS 中无法加载程序集）给出源代码中扫描到的属性、方法与字段</para>
		/// </summary>
		/// <param name="items">补全项</param>
		/// <param name="reference">类型</param>
		/// <param name="visibleNamespaces">可见的命名空间（用于查找扩展方法）</param>
		/// <param name="elementDescription">元素类型的补充说明（元素是匿名类型时的定义）</param>
		private static void AddInstanceMembers(List<TemplateCompletionEntry> items, ScriptTypeReference reference,
			List<string> visibleNamespaces, string elementDescription)
		{
			if (items == null || reference == null) return;

			if (reference.ClrType != null)
			{
				items.AddRange(ToEntries(ScriptTypeResolver.GetInstanceMembers(reference.ClrType)));
				items.AddRange(ToEntries(ScriptTypeResolver.GetExtensionMethods(reference.ClrType, visibleNamespaces,
					reference.ElementTypeName)));
				// 说明中出现匿名类型时，拼接匿名类型的定义
				AppendAnonymousTypeDescription(items, elementDescription);
				return;
			}

			if (string.IsNullOrEmpty(reference.TypeName)) return;

			// 项目自身的类型：成员信息来自源代码
			foreach (var member in TemplateProjectInfo.GetSourceMembers(reference.TypeName))
			{
				TemplateCompletionKind kind = member.Kind == "方法"
					? TemplateCompletionKind.Method
					: TemplateCompletionKind.Property;
				string description = member.Kind + " " + member.DisplayText;
				if (!string.IsNullOrEmpty(member.Summary)) description += "\n" + member.Summary.Trim();
				items.Add(new TemplateCompletionEntry(member.Name, member.Name, description, kind));
			}

			// 源代码中没有基类的成员，补上 object 的方法（与 C# 中的显示一致）
			AddObjectMembers(items);

			// 项目自身的类型也可能适用扩展方法：
			// 程序集没有加载成功时没有 CLR 类型，只能按类型名匹配
			items.AddRange(ToEntries(ScriptTypeResolver.GetExtensionMethodsByTypeName(reference.TypeName,
				reference.ElementTypeName, visibleNamespaces)));

			// 说明中出现匿名类型时，拼接匿名类型的定义
			AppendAnonymousTypeDescription(items, elementDescription);
		}

		/// <summary>
		/// <para>给包含匿名类型的补全项拼接匿名类型的定义</para>
		/// <para>说明中出现 'a 时，给出匿名类型的定义</para>
		/// </summary>
		/// <param name="items">补全项</param>
		/// <param name="description">匿名类型的定义</param>
		private static void AppendAnonymousTypeDescription(List<TemplateCompletionEntry> items, string description)
		{
			if (items == null || string.IsNullOrEmpty(description)) return;
			for (int i = 0; i < items.Count; i++)
			{
				TemplateCompletionEntry item = items[i];
				if (string.IsNullOrEmpty(item.Description)) continue;
				if (item.Description.IndexOf(TemplateAnonymousType.TypeName, StringComparison.Ordinal) < 0) continue;
				items[i] = new TemplateCompletionEntry(item.DisplayText, item.InsertText,
					item.Description + "\n" + description, item.Kind, item.FilterText);
			}
		}

		/// <summary>
		/// <para>加入 object 的实例成员（ToString、Equals、GetHashCode、GetType）</para>
		/// <para>项目自身的类型（VS 中无法加载程序集）与匿名对象的成员来自源代码，</para>
		/// <para>源代码里没有基类的成员，因此这里补上 object 的方法，与 C# 中的显示一致</para>
		/// </summary>
		/// <param name="items">补全项</param>
		private static void AddObjectMembers(List<TemplateCompletionEntry> items)
		{
			if (items == null) return;
			foreach (var entry in ToEntries(ScriptTypeResolver.GetInstanceMembers(typeof(object))))
			{
				bool exists = false;
				foreach (var item in items)
				{
					if (!string.Equals(item.DisplayText, entry.DisplayText, StringComparison.Ordinal)) continue;
					exists = true;
					break;
				}
				if (exists) continue;
				items.Add(entry);
			}
		}

		private static List<TemplateCompletionEntry> ToEntries(Type type)
		{
			return ToEntries(ScriptTypeResolver.GetMembers(type));
		}

		/// <summary>
		/// 成员转成补全项
		/// </summary>
		private static List<TemplateCompletionEntry> ToEntries(IEnumerable<MemberInfoEntry> members)
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var member in members)
			{
				if (!seen.Add(member.Name)) continue;
				TemplateCompletionKind kind;
				switch (member.Kind)
				{
					case MemberInfoEntryKind.Method:
						kind = TemplateCompletionKind.Method;
						break;
					case MemberInfoEntryKind.ExtensionMethod:
						kind = TemplateCompletionKind.ExtensionMethod;
						break;
					case MemberInfoEntryKind.Type:
						kind = TemplateCompletionKind.Type;
						break;
					default:
						kind = TemplateCompletionKind.Property;
						break;
				}
				items.Add(new TemplateCompletionEntry(member.Name, member.Name,
					BuildDescription(member), kind));
			}
			return items;
		}

		/// <summary>
		/// 成员说明 = 签名 + 注释
		/// </summary>
		private static string BuildDescription(MemberInfoEntry member)
		{
			string description = member.Description ?? member.Name;
			if (!string.IsNullOrEmpty(member.Summary))
			{
				// 注释文本两边的空白要去掉
				return description + "\n" + member.Summary.Trim();
			}
			return description;
		}

		#endregion

		#region 变量补全

		private static List<TemplateCompletionEntry> GetVariableItems(TemplateDocument document, TemplateRegion region, int caret)
		{
			var items = new List<TemplateCompletionEntry>();
			List<ScriptVariable> variables = GetVariables(document, region, caret);
			foreach (var variable in variables)
			{
				items.Add(new TemplateCompletionEntry(variable.Name, variable.Name,
					GetVariableDescription(document, region, caret, variable, variables),
					TemplateCompletionKind.Variable));
			}
			return items;
		}

		/// <summary>
		/// <para>获取变量的补全项描述</para>
		/// <para>变量的类型是匿名类型时，附带匿名类型的定义</para>
		/// <para>（例如「(局部变量) 'a item」后面加上「'a 是 new { int Age, string Name }」）</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="caret">补全的位置（文档偏移）</param>
		/// <param name="variable">变量</param>
		/// <param name="variables">可见的变量</param>
		private static string GetVariableDescription(TemplateDocument document, TemplateRegion region, int caret,
			ScriptVariable variable, IList<ScriptVariable> variables)
		{
			if (variable == null) return null;

			// 变量本身是匿名对象（var a = new { Age = 18 }）：给出它的属性
			TemplateAnonymousType.Declaration declaration =
				GetAnonymousTypeDeclaration(document, region, variable.Name, caret);
			if (declaration != null)
			{
				string label = ScriptVariable.GetCategoryLabel(variable.Category);
				string typeDescription = TemplateAnonymousType.GetTypeDescription(declaration.Properties,
					p => TemplateAnonymousType.GetPropertyTypeName(document, region, variables, p));
				return label + " " + TemplateAnonymousType.TypeName + " " + variable.Name + "\n" + typeDescription;
			}

			string description = variable.DisplayText;
			// 变量自己的补充说明最准确（不同查询中的匿名类型都叫 'a，按类型名查会拿到别的查询的）
			string anonymousDescription = variable.TypeDescription;
			if (string.IsNullOrEmpty(anonymousDescription))
			{
				anonymousDescription = TemplateAnonymousType.GetAnonymousDescription(variable.TypeName, variables);
			}
			if (string.IsNullOrEmpty(anonymousDescription))
			{
				// 变量的类型中包含匿名类型时（例如 IEnumerable<'a>），给出匿名类型的定义
				anonymousDescription = TemplateAnonymousType.GetElementDescription(
					ScriptTypeResolver.GetElementTypeName(variable.TypeName), variables);
			}
			if (string.IsNullOrEmpty(anonymousDescription)) return description;
			if (string.IsNullOrEmpty(description)) return anonymousDescription;
			return description + "\n" + anonymousDescription;
		}

		private static List<ScriptVariable> GetVariables(TemplateDocument document, TemplateRegion region, int caret)
		{
			if (region == null) return ScriptVariableScanner.ScanStatements(document);

			// 当前区域只扫描光标之前的声明，之前的脚本块中声明的变量同样可见
			int caretInRegion = caret - region.ContentStart;
			return ScriptVariableScanner.ScanDocument(document, region, caretInRegion);
		}

		/// <summary>
		/// <para>获取 LINQ 查询的范围变量（from x in list 中的 x）的类型名</para>
		/// <para>范围变量的类型是数据源的元素类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="name">范围变量的名称</param>
		/// <param name="caret">补全的位置（文档偏移）</param>
		private static string GetLinqRangeVariableTypeName(TemplateDocument document, TemplateRegion region,
			string name, int caret)
		{
			if (document == null || region == null) return null;
			if (string.IsNullOrEmpty(name)) return null;
			LinqQueryScope scope = LinqQueryScopeScanner.GetScope(document, caret);
			foreach (var rangeVariable in scope.RangeVariables)
			{
				if (!string.Equals(rangeVariable.Name, name, StringComparison.Ordinal)) continue;
				return LinqRangeVariableType.Infer(document, region, GetVariables(document, region, caret),
					rangeVariable.Source);
			}
			return null;
		}

		/// <summary>
		/// <para>补全匿名类型的属性</para>
		/// <para>类型是匿名类型时（例如 LINQ 查询中范围变量的类型是 'a），给出匿名类型的属性</para>
		/// </summary>
		/// <param name="items">补全项</param>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="typeName">匿名类型的名字（例如 'a）</param>
		/// <param name="caret">补全的位置（文档偏移）</param>
		/// <param name="description">匿名类型的说明（已知时给出，否则按类型名查找）</param>
		/// <returns>类型不是匿名类型或找不到属性时返回 false</returns>
		private static bool AddAnonymousTypeProperties(List<TemplateCompletionEntry> items, TemplateDocument document,
			TemplateRegion region, IList<ScriptVariable> variables, string typeName, int caret,
			string description = null)
		{
			if (items == null) return false;
			if (!ScriptAnonymousTypes.IsAnonymousName(typeName)) return false;

			List<KeyValuePair<string, string>> properties =
				FindAnonymousTypeProperties(document, region, variables, typeName, caret, description);
			if (properties == null || properties.Count == 0) return false;

			foreach (var property in properties)
			{
				string display = string.IsNullOrEmpty(property.Value)
					? property.Key
					: property.Value + " " + property.Key;
				items.Add(new TemplateCompletionEntry(property.Key, property.Key,
					"属性 " + display, TemplateCompletionKind.Property));
			}
			// 匿名类型同样继承 object，object 的方法也要补全
			AddObjectMembers(items);
			return true;
		}

		/// <summary>
		/// <para>查找匿名类型的属性</para>
		/// <para>优先用变量说明中的定义（例如 'a 是 new { int Age, string Name }），</para>
		/// <para>说明中没有时从脚本中的匿名对象声明中取</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="typeName">匿名类型的名字（例如 'a）</param>
		/// <param name="caret">补全的位置（文档偏移）</param>
		/// <param name="description">匿名类型的说明（已知时给出，否则按类型名查找）</param>
		private static List<KeyValuePair<string, string>> FindAnonymousTypeProperties(TemplateDocument document,
			TemplateRegion region, IList<ScriptVariable> variables, string typeName, int caret,
			string description = null)
		{
			// 已知的说明最准确（不同查询中的匿名类型都叫 'a，按类型名查会拿到别的查询的）
			if (!string.IsNullOrEmpty(description))
			{
				List<KeyValuePair<string, string>> described =
					ParseAnonymousDescriptionProperties(description, typeName);
				if (described != null) return described;
			}
			if (variables != null)
			{
				foreach (ScriptVariable variable in variables)
				{
					if (string.IsNullOrEmpty(variable.TypeDescription)) continue;
					List<KeyValuePair<string, string>> described =
						ParseAnonymousDescriptionProperties(variable.TypeDescription, typeName);
					if (described != null) return described;
				}
			}

			// 说明中没有：从脚本中的匿名对象声明中取
			if (document == null || region == null) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;
			int limit = caret - region.ContentStart;
			if (limit < 0) return null;

			ScriptAnonymousTypeInfo info = ScriptAnonymousTypes.FindByName(
				ScriptAnonymousTypes.Scan(script, limit), typeName);
			if (info == null || info.Properties == null || info.Properties.Count == 0) return null;

			var result = new List<KeyValuePair<string, string>>();
			foreach (TemplateAnonymousType.Property property in info.Properties)
			{
				string propertyType = TemplateAnonymousType.GetPropertyTypeName(document, region, variables, property);
				result.Add(new KeyValuePair<string, string>(property.Name, propertyType));
			}
			return result;
		}

		/// <summary>
		/// <para>从匿名类型的说明中解析各个属性的类型</para>
		/// <para>说明的格式是「'a 是 new { int Age, string Name }」</para>
		/// </summary>
		/// <param name="description">变量的说明</param>
		/// <param name="typeName">匿名类型的名字</param>
		private static List<KeyValuePair<string, string>> ParseAnonymousDescriptionProperties(string description,
			string typeName)
		{
			return TemplateAnonymousType.ParseDescriptionProperties(description, typeName);
		}


		/// <para>变量是匿名对象时（var a = new { Age = 18 }）返回它的声明，</para>
		/// <para>不是匿名对象时返回 null</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="name">变量的名称</param>
		/// <param name="caret">补全的位置（文档偏移）</param>
		private static TemplateAnonymousType.Declaration GetAnonymousTypeDeclaration(TemplateDocument document,
			TemplateRegion region, string name, int caret)
		{
			if (document == null || region == null) return null;
			if (string.IsNullOrEmpty(name)) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;
			int limit = caret - region.ContentStart;
			if (limit < 0) return null;
			return TemplateAnonymousType.Find(script, limit, name);
		}

		/// <summary>
		/// <para>脚本中定义的方法的补全项</para>
		/// <para>当前脚本块中定义的方法，以及之前的脚本块中定义的方法都可以调用</para>
		/// </summary>
		private static List<TemplateCompletionEntry> GetMethodItems(TemplateDocument document, TemplateRegion region)
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var method in ScriptMethodScanner.ScanDocument(document, region))
			{
				if (!seen.Add(method.Name)) continue;
				items.Add(new TemplateCompletionEntry(method.Name, method.Name, method.Description, TemplateCompletionKind.Method));
			}
			return items;
		}

		#endregion

		#region 文本扫描

		/// <summary>
		/// 查找光标处标识符的起始位置
		/// </summary>
		private static int FindWordStart(string text, int caret, int limit)
		{
			int i = caret;
			while (i > limit && IsIdentifierChar(text[i - 1]))
			{
				i--;
			}
			return i;
		}

		/// <summary>
		/// <para>正在输入的内容是不是数字</para>
		/// <para>数字（例如 1、10m）后面没有可以补全的成员，因此不弹出补全列表</para>
		/// </summary>
		/// <param name="prefix">正在输入的内容</param>
		private static bool IsNumericPrefix(string prefix)
		{
			if (string.IsNullOrEmpty(prefix)) return false;
			return char.IsDigit(prefix[0]);
		}

		/// <summary>
		/// 查找光标处标识符的结束位置
		/// </summary>
		private static int FindWordEnd(string text, int caret)
		{
			int i = caret;
			while (i < text.Length && IsIdentifierChar(text[i]))
			{
				i++;
			}
			return i;
		}

		/// <summary>
		/// <para>查找补全的限定符（点号之前的表达式）</para>
		/// <para>expression 是完整的表达式（可能包含方法调用，例如 orders.OrderByDescending(a =&gt; a.Created).ToList），</para>
		/// <para>chain 是其中由标识符与点号组成的名称链（用于判断限定符是不是命名空间）</para>
		/// <para>点号可能位于光标之前，也可能正好在光标位置（编辑器给出的触发点可能在插入字符之前），两种情况都要处理</para>
		/// </summary>
		private static bool TryFindQualifier(string text, int wordStart, int caret, int limit,
			out string expression, out string chain, out int dot)
		{
			expression = null;
			chain = null;
			dot = -1;

			// 找到点号的位置
			int i = wordStart - 1;
			// 点号与标识符之间可能有空白
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i >= limit && text[i] == '.')
			{
				// 点号在正在输入的标识符之前
				dot = i;
			}
			else if (wordStart < text.Length && text[wordStart] == '.')
			{
				// 点号正好在标识符的起点（前面没有输入内容）
				dot = wordStart;
			}
			else if (caret < text.Length && text[caret] == '.' && caret > wordStart)
			{
				// 点号正好在光标位置：编辑器的触发点可能位于插入的字符之前
				dot = caret;
			}
			if (dot < 0) return false;

			expression = ScriptExpressionResolver.GetQualifierExpression(text, dot, limit);
			if (string.IsNullOrEmpty(expression)) return false;
			chain = ScriptExpressionResolver.GetNameChain(expression);
			return true;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		/// <summary>
		/// 是否是一个标识符（例如 As、OrderNo）
		/// </summary>
		/// <param name="text">文本</param>
		private static bool IsIdentifier(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			if (!IsIdentifierStart(text[0])) return false;
			foreach (char c in text)
			{
				if (!IsIdentifierChar(c)) return false;
			}
			return true;
		}

		private static bool IsIdentifierStart(char c)
		{
			return char.IsLetter(c) || c == '_';
		}

		#endregion
	}
}
