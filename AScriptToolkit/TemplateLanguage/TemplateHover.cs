using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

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
						return new TemplateHoverInfo("模板注释块：@* ... *@，注释块中的内容在生成代码时会忽略", commentStart, commentLength);
					}
					return null;

				case TemplateRegionType.Expression:
					if (IsOnMarker(document, region, position, out int expressionStart, out int expressionLength))
					{
						return new TemplateHoverInfo("模板脚本块：${ ... }，执行结果会写入输出流", expressionStart, expressionLength);
					}
					break;

				case TemplateRegionType.ScriptBlock:
					// 脚本文件（.as）没有模板标记，不提示脚本块的说明
					if (!document.IsScript
						&& IsOnMarker(document, region, position, out int blockStart, out int blockLength))
					{
						string description = region.BlockEnd == ')'
							? "模板脚本块：@( ... )，只执行不输出"
							: "模板脚本块：@{ ... }，只执行不输出";
						return new TemplateHoverInfo(description, blockStart, blockLength);
					}
					break;
			}

			// 脚本内容：变量、内置对象、类型、关键字（模板的普通文本中不提供）
			if (region.Type == TemplateRegionType.Text)
			{
				return null;
			}
			// 脚本关键字（例如 @@lang 中的 @lang）
			string keywordDescription = GetScriptKeywordDescription(document, region, position,
				out int keywordStart, out int keywordLength);
			if (keywordDescription != null)
			{
				return new TemplateHoverInfo(keywordDescription, keywordStart, keywordLength);
			}
			// 注释中不提供悬停提示
			if (TemplateScript.IsInComment(document, region, position))
			{
				return null;
			}
			// 字符串字面量内部不提供悬停提示：字符串中的内容只是文本，不是代码
			// （例如 'abc'.Length 中的 Length 并不是代码中的成员）
			if (TemplateScript.IsInString(document, region, position))
			{
				return null;
			}
			string word;
			int wordStart;
			int wordLength;
			if (!TryGetWordAt(document.Text, position, out wordStart, out wordLength)) return null;
			word = document.Text.Substring(wordStart, wordLength);
			string symbolDescription = GetSymbolDescription(document, region, position, wordStart, word);
			if (string.IsNullOrEmpty(symbolDescription)) return null;
			return new TemplateHoverInfo(symbolDescription, wordStart, wordLength);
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
		/// <para>取变量的补充说明</para>
		/// <para>foreach 循环变量：同一个名字可以被多个 foreach 声明（例如两个 foreach 都用 a），</para>
		/// <para>位置处的变量属于最后一次声明的那个，说明按它的集合来取</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="variable">变量</param>
		/// <param name="position">位置（脚本内容内的偏移）</param>
		private static string GetVariableTypeDescription(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, ScriptVariable variable, int position)
		{
			string typeDescription = variable.TypeDescription;
			if (variable.ForeachCollection == null) return typeDescription;

			string collection;
			if (!ScriptVariableScanner.TryGetForeachCollection(document.GetScriptText(region), variable.Name,
				position, out collection))
			{
				collection = variable.ForeachCollection;
			}
			foreach (ScriptVariable item in variables)
			{
				if (!string.Equals(item.Name, collection, StringComparison.Ordinal)) continue;
				if (string.IsNullOrEmpty(item.TypeDescription)) break;
				return item.TypeDescription;
			}
			return typeDescription;
		}

		/// <summary>
		/// <para>获取脚本关键字（例如 @lang）的说明</para>
		/// <para>脚本行以 @ 开头，因此模板中写作 @@lang：第一个 @ 是脚本行的标记，@lang 才是关键字</para>
		/// </summary>
		private static string GetScriptKeywordDescription(TemplateDocument document, TemplateRegion region, int position,
			out int start, out int length)
		{
			start = 0;
			length = 0;
			if (region.Type != TemplateRegionType.ScriptLine && region.Type != TemplateRegionType.ScriptBlock) return null;
			foreach (var keyword in TemplateScriptKeyword.FindAll(document, region))
			{
				if (position < keyword.Start || position >= keyword.Start + keyword.Length) continue;
				start = keyword.Start;
				length = keyword.Length;
				return keyword.Name + " " + keyword.Description + "，例如：" + keyword.Example;
			}
			return null;
		}

		/// <summary>
		/// <para>获取符号（内置对象、类型、关键字、变量）的说明</para>
		/// <para>变量按「类别 类型 变量名」的格式给出，例如：局部变量 int total</para>
		/// </summary>
		private static string GetSymbolDescription(TemplateDocument document, TemplateRegion region, int position,
			int wordStart, string word)
		{
			// 匿名对象中的属性定义（new { Age = 18 } 中的 Age）
			string anonymousProperty = GetAnonymousPropertyDefinitionDescription(document, region, wordStart, word);
			if (anonymousProperty != null) return anonymousProperty;

			// 对象初始化器中的属性名按属性给出（new Order { OrderNo = "A" } 中的 OrderNo）
			string propertyDescription = GetInitializerPropertyDescription(document, region, wordStart, word);
			if (propertyDescription != null) return propertyDescription;

			// 变量优先于类型：变量名可能与类型名相似（例如变量 list 与类型 List），
			// 此时提示的应该是变量而不是类型
			// 悬停时扫描整个脚本区域，变量在光标之后声明也能提示；
			// 之前的脚本块中声明的变量同样可以提示
			// 按位置解析变量：同一个名字可以被多次声明（例如两个 foreach 都用 a），
			// 悬停处的变量属于该位置之前最后一次声明的那个
			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength,
				wordStart - region.ContentStart);

			// 带作用域的参数（方法参数、lambda 参数）：参数只在方法体、表达式体内部可见
			string scopedDescription = GetScopedParameterDescription(document, region, wordStart, word, variables);
			if (scopedDescription != null) return scopedDescription;

			// LINQ 查询的范围变量（from x in list 中的 x）
			// 按单词结束的位置计算，声明处（from x）同样能取到范围变量
			LinqQueryScope scope = LinqQueryScopeScanner.GetScope(document, wordStart + word.Length);
			foreach (var rangeVariable in scope.RangeVariables)
			{
				if (!string.Equals(rangeVariable.Name, word, StringComparison.Ordinal)) continue;
				string typeName = LinqRangeVariableType.Infer(document, region, variables, rangeVariable.Source);
				// 匿名类型的名字在提示中按出现的顺序重新编号（'a、'b…）
				var renamer = new ScriptAnonymousRenamer();
				if (!string.IsNullOrEmpty(typeName)) renamer.RegisterAll(typeName);
				string display = LinqRangeVariableType.GetDisplayText(rangeVariable.Name, renamer.Rename(typeName));
				// 匿名类型的范围变量：给出匿名类型的定义
				// 不同查询中的匿名类型都叫 'a，说明要按数据源变量取，否则会拿到别的查询的匿名类型
				string description = LinqRangeVariableType.GetAnonymousDescription(document, region, variables,
					rangeVariable.Source);
				if (string.IsNullOrEmpty(description))
				{
					description = GetAnonymousTypeDescription(typeName, variables);
				}
				if (!string.IsNullOrEmpty(description))
				{
					return display + "\n" + renamer.Rename(description);
				}
				return display;
			}

			foreach (var variable in variables)
			{
				if (!string.Equals(variable.Name, word, StringComparison.Ordinal)) continue;
				// 匿名对象：显示它的属性（var a = new { Age = 18 }）
				TemplateAnonymousType.Declaration anonymous = GetAnonymousTypeDeclaration(document, region, word,
					region.ContentEnd);
				if (anonymous != null) return GetAnonymousTypeDescription(document, region, variables, variable, anonymous);
				// 类型的补充说明（例如 LINQ 查询的元素是匿名类型时的说明）
				string typeDescription = GetVariableTypeDescription(document, region, variables, variable,
					wordStart - region.ContentStart);
				if (string.IsNullOrEmpty(typeDescription))
				{
					// 类型中包含匿名类型时（例如 List<'a>），给出匿名类型的定义
					typeDescription = GetAnonymousElementDescription(
						ScriptTypeResolver.GetElementTypeName(variable.TypeName), variables);
				}
				// 匿名类型的名字在提示中按出现的顺序重新编号（'a、'b…）
				var renamer = new ScriptAnonymousRenamer();
				string typeName = variable.TypeName;
				if (!string.IsNullOrEmpty(typeName))
				{
					renamer.RegisterAll(typeName);
					typeName = renamer.Rename(typeName);
				}
				string display = variable.GetDisplayText(typeName);
				if (!string.IsNullOrEmpty(typeDescription))
				{
					return display + "\n" + renamer.Rename(typeDescription);
				}
				return display;
			}

			// 脚本中定义的方法
			foreach (var method in ScriptMethodScanner.ScanDocument(document, region))
			{
				if (!string.Equals(method.Name, word, StringComparison.Ordinal)) continue;
				return "(方法) " + method.Description;
			}

			// 带限定符的成员（变量或类型的成员方法、属性）
			string memberDescription = GetMemberDescription(document, region, wordStart, word);
			if (!string.IsNullOrEmpty(memberDescription)) return memberDescription;

			foreach (var symbol in AScriptSymbols.OutputMembers)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					return "(方法) output." + symbol.Name + "(...)";
				}
			}
			foreach (var symbol in AScriptSymbols.Builtins)
			{
				if (!string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase)) continue;
				switch (symbol.Kind)
				{
					case TemplateCompletionKind.Variable:
						// 模板内置对象（output、model）相当于模板的字段
						return "(字段) " + symbol.Name;
					case TemplateCompletionKind.Method:
						return "(方法) " + symbol.Name + "(...)";
					default:
						// 说明为空时不提供智能提示
						return symbol.Description;
				}
			}
			foreach (var symbol in AScriptSymbols.Keywords)
			{
				if (string.Equals(symbol.Name, word, StringComparison.OrdinalIgnoreCase))
				{
					// using、parameter、context 只有在语句中才是关键字，其他情况是变量名
					if (IsStatementKeywordWord(symbol.Name) && !IsStatementKeywordAt(document, region, position, word))
					{
						continue;
					}
					// 说明为空时不提供智能提示
					if (string.IsNullOrEmpty(symbol.Description)) return null;
					return "(关键字) " + symbol.Description;
				}
			}
			// 类型与命名空间：拼上前面书写的命名空间
			return GetTypeOrNamespaceDescription(document, region, wordStart, word);
		}

		/// <summary>
		/// <para>获取带作用域的参数（方法参数、lambda 参数）的说明</para>
		/// <para>参数只在方法体（或表达式体）内部可见，因此按悬停的位置判断</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="wordStart">单词的起始位置（文档偏移）</param>
		/// <param name="word">单词</param>
		/// <param name="variables">脚本区域中的变量（用于推导 lambda 参数的类型）</param>
		private static string GetScopedParameterDescription(TemplateDocument document, TemplateRegion region,
			int wordStart, string word, List<ScriptVariable> variables)
		{
			if (document == null || region == null) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;

			int offset = wordStart - region.ContentStart;
			if (offset < 0 || offset > script.Length) return null;

			foreach (ScriptScopedParameter parameter in ScriptVariableScanner.ScanScopedParameters(script))
			{
				if (!string.Equals(parameter.Name, word, StringComparison.Ordinal)) continue;
				if (!parameter.Contains(offset)) continue;

				string typeName = parameter.TypeName;
				// lambda 参数的类型要按委托的类型推导（例如 list.ForEach(x => x) 中的 int）
				if (string.IsNullOrEmpty(typeName) && parameter.IsLambda)
				{
					var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
					typeName = ScriptVariableScanner.InferLambdaParameterTypeName(script, parameter,
						variables, namespaces);
				}
				// 匿名类型的名字在提示中按出现的顺序重新编号（'a、'b…）
				var renamer = new ScriptAnonymousRenamer();
				if (!string.IsNullOrEmpty(typeName)) renamer.RegisterAll(typeName);
				string display = parameter.GetDisplayText(renamer.Rename(typeName));
				// 匿名类型的参数：给出匿名类型的定义
				string description = GetAnonymousTypeDescription(typeName, variables);
				if (!string.IsNullOrEmpty(description))
				{
					return display + "\n" + renamer.Rename(description);
				}
				return display;
			}
			return null;
		}

		/// <summary>
		/// <para>获取类型或命名空间的说明</para>
		/// <para>前面写有命名空间时（例如 System.Text.StringBuilder 中的 StringBuilder），</para>
		/// <para>只在该命名空间中查找类型，不是类型就是它的子命名空间；</para>
		/// <para>前面没有命名空间时，只在已 using 的命名空间、当前命名空间及其上级命名空间中查找类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="wordStart">单词的起始位置（文档偏移）</param>
		/// <param name="word">单词</param>
		private static string GetTypeOrNamespaceDescription(TemplateDocument document, TemplateRegion region,
			int wordStart, string word)
		{
			// 前面书写的命名空间
			string qualifier = GetQualifierChain(document.Text, wordStart, region.ContentStart);
			// 脚本中书写的类型表达式（限定符 + 类型名 + 泛型参数）
			string expression = GetTypeExpression(document.Text, wordStart, region.ContentStart);

			// 前面写有命名空间：只在该命名空间中查找
			if (!string.IsNullOrEmpty(qualifier) && TemplateProjectInfo.IsNamespacePrefix(qualifier))
			{
				string description = GetTypeInNamespaceDescription(qualifier, word, expression);
				if (description != null) return "(类型) " + description;
				// 该命名空间中没有这个类型 → 是它的子命名空间
				string fullName = qualifier + "." + word;
				if (TemplateProjectInfo.IsNamespacePrefix(fullName)) return "(命名空间) " + fullName;
				return null;
			}

			// 内置符号表中的说明（DateTime、Task 等）
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (!string.Equals(symbol.Name, word, StringComparison.Ordinal)) continue;
				if (!string.IsNullOrEmpty(symbol.Description)) return "(类型) " + symbol.Description;
			}

			// 基本类型（int、string 等）是关键字，任何时候都能用
			if (AScriptSymbols.IsPredefinedType(word))
			{
				Type predefined = ScriptTypeResolver.Resolve(word);
				if (predefined != null) return "(类型) " + GetClrTypeDescription(predefined, word);
			}

			// 没有命名空间限定：只在可见的命名空间中查找类型
			// （已 using 的命名空间 + 当前命名空间及其上级命名空间）
			foreach (string ns in TemplateUsingResolver.GetVisibleNamespaces(document))
			{
				string description = GetTypeInNamespaceDescription(ns, word, expression);
				if (description != null) return "(类型) " + description;
			}

			// 命名空间
			if (TemplateProjectInfo.IsNamespacePrefix(word)) return "(命名空间) " + word;
			return null;
		}

		/// <summary>
		/// <para>在指定的命名空间中查找类型并给出说明</para>
		/// <para>先找程序集中的类型，再找项目源文件中的类型</para>
		/// </summary>
		/// <param name="ns">命名空间</param>
		/// <param name="name">类型名</param>
		/// <param name="written">脚本中书写的类型表达式（用于显示泛型参数）</param>
		private static string GetTypeInNamespaceDescription(string ns, string name, string written)
		{
			if (string.IsNullOrEmpty(ns) || string.IsNullOrEmpty(name)) return null;

			// 程序集中的类型
			Type type = TemplateProjectInfo.ResolveType(ns + "." + name);
			if (type != null)
			{
				return GetClrTypeDescription(type, written);
			}

			// 项目源文件中的类型
			foreach (string typeName in TemplateProjectInfo.GetSourceTypeNames(ns))
			{
				if (!string.Equals(typeName, name, StringComparison.Ordinal)) continue;
				string fullName = ns + "." + typeName;
				string summary = TemplateProjectInfo.GetSourceTypeSummary(typeName);
				if (!string.IsNullOrEmpty(summary)) return fullName + "\n" + summary.Trim();
				return fullName;
			}
			return null;
		}

		/// <summary>
		/// <para>获取 CLR 类型的说明（类型名 + 文档注释）</para>
		/// </summary>
		/// <param name="type">类型</param>
		/// <param name="written">脚本中书写的类型表达式</param>
		private static string GetClrTypeDescription(Type type, string written)
		{
			string display = ScriptTypeResolver.GetTypeDisplayName(type, written);
			string summary = TemplateProjectInfo.GetTypeSummary(type);
			// 注释文本两边的空白要去掉
			if (!string.IsNullOrEmpty(summary)) return display + "\n" + summary.Trim();
			return display;
		}

		/// <summary>
		/// <para>获取对象初始化器中属性名的说明</para>
		/// <para>new Order { OrderNo = "A" } 中的 OrderNo 是 Order 的属性，</para>
		/// <para>因此按属性给出，并显示属性的文档注释</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="wordStart">属性名的起始位置（文档偏移）</param>
		/// <param name="word">属性名</param>
		private static string GetInitializerPropertyDescription(TemplateDocument document, TemplateRegion region,
			int wordStart, string word)
		{
			// 取到单词结束处：此时还没有读到赋值号，光标仍然在属性名的位置
			TemplateObjectInitializer.Context context;
			if (!TemplateObjectInitializer.TryGetContext(document, region, wordStart + word.Length, out context)) return null;
			// 匿名对象的属性名由用户自己指定
			if (context.Kind != TemplateObjectInitializer.InitializerKind.Typed) return null;
			// 值的位置是普通的表达式
			if (context.ValuePosition) return null;
			// 集合、数组、字典的初始化器中写的是元素，不是属性
			if (context.IsArray || TemplateObjectInitializer.IsCollectionTypeName(context.BaseTypeName)) return null;

			// 程序集中的类型
			Type type = ScriptTypeResolver.Resolve(context.TypeName);
			if (type != null)
			{
				foreach (var member in ScriptTypeResolver.GetWritableProperties(type))
				{
					if (!string.Equals(member.Name, word, StringComparison.Ordinal)) continue;
					return "(属性) " + member.Description + GetSummaryText(member.Summary);
				}
			}

			// 项目自身的类型：程序集在 VS 中无法加载时，成员信息来自源代码
			foreach (var member in TemplateProjectInfo.GetSourceMembers(context.BaseTypeName))
			{
				if (!string.Equals(member.Name, word, StringComparison.Ordinal)) continue;
				if (member.Kind != "属性") continue;
				return "(属性) " + member.DisplayText + GetSummaryText(member.Summary);
			}

			// 找不到属性的定义时，仍然按属性给出
			if (type != null || !string.IsNullOrEmpty(TemplateProjectInfo.GetTypeFullName(context.BaseTypeName)))
			{
				return "(属性) " + context.BaseTypeName + "." + word;
			}
			return null;
		}

		/// <summary>
		/// <para>取注释文本，注释为空时返回空字符串</para>
		/// <para>注释文本两边的空白要去掉</para>
		/// </summary>
		/// <param name="summary">注释文本</param>
		private static string GetSummaryText(string summary)
		{
			if (string.IsNullOrEmpty(summary)) return string.Empty;
			return "\n" + summary.Trim();
		}

		/// <summary>
		/// <para>单词是否是语句关键字（using、parameter、context）</para>
		/// </summary>
		/// <param name="word">单词</param>
		private static bool IsStatementKeywordWord(string word)
		{
			return string.Equals(word, "using", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, "parameter", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, "context", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// <para>指定位置是否是语句关键字</para>
		/// <para>只有 using 命名空间、parameter 变量名、context 变量名 这种形式才算语句关键字</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="position">位置</param>
		/// <param name="word">单词</param>
		private static bool IsStatementKeywordAt(TemplateDocument document, TemplateRegion region, int position,
			string word)
		{
			if (document == null || region == null) return false;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return false;
			foreach (int start in TemplateStatement.GetStatementKeywordPositions(script))
			{
				int begin = region.ContentStart + start;
				if (position >= begin && position < begin + word.Length) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>取位置处的类型表达式</para>
		/// <para>包含类型名、限定符以及泛型参数，例如 System.Text.StringBuilder、List&lt;Order&gt;</para>
		/// </summary>
		private static string GetTypeExpression(string text, int wordStart, int limit)
		{
			if (text == null || wordStart < 0 || wordStart >= text.Length) return null;

			int end = wordStart;
			while (end < text.Length && IsIdentifierChar(text[end])) end++;
			string name = text.Substring(wordStart, end - wordStart);
			if (name.Length == 0) return null;

			// 泛型参数
			int i = end;
			while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
			if (i < text.Length && text[i] == '<')
			{
				int depth = 0;
				int genericEnd = i;
				while (genericEnd < text.Length)
				{
					char c = text[genericEnd];
					if (c == '<') depth++;
					else if (c == '>')
					{
						depth--;
						if (depth == 0)
						{
							genericEnd++;
							break;
						}
					}
					genericEnd++;
				}
				if (depth == 0) name = text.Substring(wordStart, genericEnd - wordStart);
			}

			// 限定符（例如 System.Text.）
			string qualifier = GetQualifierChain(text, wordStart, limit);
			if (string.IsNullOrEmpty(qualifier)) return name;
			return qualifier + "." + name;
		}

		/// <summary>
		/// <para>获取字面量的成员（字符串常量、数字常量）的说明</para>
		/// <para>例如 "abc".Length 中的 Length：类型是 string，成员的说明是「int string.Length」</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="wordStart">成员名的起始位置（文档偏移）</param>
		/// <param name="word">成员名</param>
		private static string GetLiteralMemberDescription(TemplateDocument document, TemplateRegion region,
			int wordStart, string word)
		{
			string text = document.Text;
			int limit = region.ContentStart;
			int i = wordStart - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit || text[i] != '.') return null;

			Type literalType = ScriptTypeResolver.GetLiteralQualifierType(text, i, limit);
			if (literalType == null) return null;

			foreach (var member in ScriptTypeResolver.GetInstanceMembers(literalType))
			{
				if (!string.Equals(member.Name, word, StringComparison.Ordinal)) continue;
				string kind = member.Kind == MemberInfoEntryKind.Method ? "(方法) " : "(属性) ";
				string typeName = ScriptTypeResolver.GetWrittenTypeName(member.Type);
				string ownerName = ScriptTypeResolver.GetWrittenTypeName(literalType);
				return kind + typeName + " " + ownerName + "." + member.Name;
			}
			return null;
		}

		/// <summary>
		/// <para>获取匿名对象中属性定义（new { Age = 18 } 中的 Age）的说明</para>
		/// <para>成员访问的写法（new { o.OrderNo }）同样给出该匿名类型的属性信息</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="wordStart">单词在文档中的位置</param>
		/// <param name="word">单词</param>
		private static string GetAnonymousPropertyDefinitionDescription(TemplateDocument document, TemplateRegion region,
			int wordStart, string word)
		{
			if (document == null || region == null || !region.IsScript) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;
			int offset = wordStart - region.ContentStart;
			if (offset < 0 || offset >= script.Length) return null;

			TemplateAnonymousType.Declaration declaration = TemplateAnonymousType.FindDeclarationAt(script, offset);
			if (declaration == null) return null;
			TemplateAnonymousType.Property property = null;
			foreach (var item in declaration.Properties)
			{
				if (item.NameStart != offset) continue;
				property = item;
				break;
			}
			if (property == null) return null;

			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength);
			string typeName = TemplateAnonymousType.GetPropertyTypeName(document, region, variables, property);
			string display = string.IsNullOrEmpty(typeName)
				? TemplateAnonymousType.TypeName + "." + property.Name
				: typeName + " " + TemplateAnonymousType.TypeName + "." + property.Name;
			string typeDescription = TemplateAnonymousType.GetTypeDescription(declaration.Properties,
				p => TemplateAnonymousType.GetPropertyTypeName(document, region, variables, p));
			return "(属性) " + display + "\n" + typeDescription;
		}

		/// <summary>
		/// <para>获取带限定符的成员（变量或类型的成员）的说明</para>
		/// <para>例如 sb.Append 中的 Append、DateTime.Now 中的 Now</para>
		/// </summary>
		private static string GetMemberDescription(TemplateDocument document, TemplateRegion region, int wordStart, string word)
		{
			// 字面量的成员（"abc".Length、10.ToString()）
			string literalDescription = GetLiteralMemberDescription(document, region, wordStart, word);
			if (literalDescription != null) return literalDescription;

			string expression = GetQualifierExpression(document.Text, wordStart, region.ContentStart);
			if (string.IsNullOrEmpty(expression)) return null;

			// 按位置解析变量：同一个名字可以被多次声明（例如两个 foreach 都用 a），
			// 悬停处的限定符属于该位置之前最后一次声明的那个
			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength,
				wordStart - region.ContentStart);

			// 简单的限定符：变量或类型
			if (expression.IndexOf('(') < 0 && expression.IndexOf('.') < 0)
			{
				// 匿名对象变量（var a = new { Age = 18 } 中的 a）：成员是匿名对象的属性
				TemplateAnonymousType.Declaration anonymous = GetAnonymousTypeDeclaration(document, region, expression, wordStart);
				if (anonymous != null)
				{
					TemplateAnonymousType.Property property = anonymous.Find(word);
					if (property != null)
					{
						string typeName = TemplateAnonymousType.GetPropertyTypeName(document, region, variables, property);
						string display = string.IsNullOrEmpty(typeName)
							? TemplateAnonymousType.TypeName + "." + word
							: typeName + " " + TemplateAnonymousType.TypeName + "." + word;
							string typeDescription = TemplateAnonymousType.GetTypeDescription(anonymous.Properties,
								p => TemplateAnonymousType.GetPropertyTypeName(document, region, variables, p));
							return "(属性) " + display + "\n" + typeDescription;
					}
				}

				// 变量：实例成员
				foreach (var variable in variables)
				{
					if (!string.Equals(variable.Name, expression, StringComparison.Ordinal)) continue;

					// 变量的类型是匿名类型时（@context user = new { Name = "John" }）：
					// 成员是匿名类型的属性
					if (ScriptAnonymousTypes.IsAnonymousName(variable.TypeName))
					{
						string anonymousMember = GetAnonymousMemberDescription(document, region, variables,
							variable.TypeName, word, variable.TypeDescription);
						if (anonymousMember != null) return anonymousMember;
					}

					Type type = ScriptTypeResolver.Resolve(variable.TypeName);
					if (type != null)
					{
						string description = FindMemberDescription(ScriptTypeResolver.GetInstanceMembers(type), word);
						if (!string.IsNullOrEmpty(description)) return description;

						// 扩展方法（例如 ToList、OrderByDescending）
						// 泛型方法的类型参数按实参推断（例如 Select 的 TResult 是 lambda 的返回值）
						string inferred = GetInferredExtensionMethodDescription(document, region, variables,
							variable, word, wordStart);
						if (!string.IsNullOrEmpty(inferred)) return inferred;

						string elementTypeName = ScriptTypeResolver.GetElementTypeName(variable.TypeName);
						description = FindExtensionMethodDescription(document, type, word, elementTypeName);
						if (!string.IsNullOrEmpty(description))
						{
							// 元素是匿名类型时，拼接匿名类型的定义
							string elementDescription = GetAnonymousElementDescription(elementTypeName, variables,
								variable);
							if (!string.IsNullOrEmpty(elementDescription)) return description + "\n" + elementDescription;
							return description;
						}
					}

					// 项目自身的类型：程序集在 VS 中无法加载时，成员信息来自源代码
					string sourceDescription = FindSourceMemberDescription(variable.TypeName, word);
					if (!string.IsNullOrEmpty(sourceDescription)) return sourceDescription;
					// 找不到时继续：也可能是 LINQ 查询的范围变量
					// （例如 foreach(var a in q4) 中的 a 与查询中的范围变量同名）
					continue;
				}

				// 带作用域的参数（方法参数、lambda 参数）的成员
				// 例如 list.Select(x => x.OrderNo) 中的 OrderNo
				string scopedTypeName = GetScopedParameterTypeName(document, region, expression, wordStart, variables);
				if (!string.IsNullOrEmpty(scopedTypeName))
				{
					// 参数的类型是匿名类型时：成员是匿名类型的属性
					string anonymousMember = GetAnonymousMemberDescription(document, region, variables,
						scopedTypeName, word);
					if (anonymousMember != null) return anonymousMember;

					string scopedDescription = FindMemberDescriptionByTypeName(document, scopedTypeName, word);
					if (!string.IsNullOrEmpty(scopedDescription)) return scopedDescription;
				}

				// LINQ 查询的范围变量的成员
				// 例如 from o in list where o.OrderNo 中的 OrderNo
				string rangeTypeName = GetLinqRangeVariableTypeName(document, region, expression, wordStart, variables);
				if (!string.IsNullOrEmpty(rangeTypeName))
				{
					// 范围变量的类型是匿名类型时：说明按数据源变量取
					string rangeSource = GetLinqRangeVariableSource(document, region, expression, wordStart);
					string rangeAnonymousDescription = string.IsNullOrEmpty(rangeSource) ? null
						: LinqRangeVariableType.GetAnonymousDescription(document, region, variables, rangeSource);
					string anonymousMember = GetAnonymousMemberDescription(document, region, variables,
						rangeTypeName, word, rangeAnonymousDescription);
					if (anonymousMember != null) return anonymousMember;

					string rangeDescription = FindMemberDescriptionByTypeName(document, rangeTypeName, word);
					if (!string.IsNullOrEmpty(rangeDescription)) return rangeDescription;
				}

				// 类型：静态成员
				Type qualifierType = ScriptTypeResolver.Resolve(expression);
				if (qualifierType != null)
				{
					return FindMemberDescription(ScriptTypeResolver.GetStaticMembers(qualifierType), word);
				}

				// 项目自身的类型：静态成员
				return FindSourceMemberDescription(expression, word);
			}

			// 带调用的表达式：orders.OrderByDescending(...).ToList()
			var reference = ScriptExpressionResolver.Resolve(document, variables, expression, null);
			if (reference == null) return null;

			if (reference.IsStatic && reference.ClrType != null)
			{
				return FindMemberDescription(ScriptTypeResolver.GetStaticMembers(reference.ClrType), word);
			}

			if (reference.ClrType != null)
			{
				string chainDescription = FindMemberDescription(ScriptTypeResolver.GetInstanceMembers(reference.ClrType), word);
				if (!string.IsNullOrEmpty(chainDescription)) return chainDescription;
				chainDescription = FindExtensionMethodDescription(document, reference.ClrType, word, reference.ElementTypeName);
				if (!string.IsNullOrEmpty(chainDescription))
				{
					// 元素是匿名类型时，拼接匿名类型的定义
					string elementDescription = GetAnonymousElementDescription(reference.ElementTypeName, variables);
					if (!string.IsNullOrEmpty(elementDescription)) return chainDescription + "\n" + elementDescription;
					return chainDescription;
				}
			}
			if (!string.IsNullOrEmpty(reference.TypeName))
			{
				return FindSourceMemberDescription(reference.TypeName, word);
			}
			return null;
		}

		/// <summary>
		/// <para>匿名对象的说明（按普通变量显示，类型是匿名类型）</para>
		/// <para>例如：(局部变量) 'a p</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">脚本区域中的变量（用于推导属性的类型）</param>
		/// <param name="variable">变量</param>
		/// <param name="declaration">匿名类型的声明</param>
		private static string GetAnonymousTypeDescription(TemplateDocument document, TemplateRegion region,
			List<ScriptVariable> variables, ScriptVariable variable, TemplateAnonymousType.Declaration declaration)
		{
			string label = ScriptVariable.GetCategoryLabel(variable.Category);
			string typeDescription = TemplateAnonymousType.GetTypeDescription(declaration.Properties,
				p => TemplateAnonymousType.GetPropertyTypeName(document, region, variables, p));
			return label + " " + TemplateAnonymousType.TypeName + " " + variable.Name + "\n" + typeDescription;
		}

		/// <summary>
		/// <para>取元素类型的补充说明</para>
		/// <para>元素是匿名类型时（例如 'a），给出匿名类型的定义</para>
		/// </summary>
		/// <param name="elementTypeName">元素类型名（例如 'a）</param>
		/// <param name="variables">可见的变量</param>
		private static string GetAnonymousElementDescription(string elementTypeName, List<ScriptVariable> variables)
		{
			return TemplateAnonymousType.GetElementDescription(elementTypeName, variables);
		}

		/// <summary>
		/// <para>取元素类型的补充说明（已知接收者的变量）</para>
		/// <para>不同查询中的匿名类型都叫 'a，接收者自己的说明最准确</para>
		/// </summary>
		/// <param name="elementTypeName">元素类型名（例如 'a）</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="receiver">接收者的变量</param>
		private static string GetAnonymousElementDescription(string elementTypeName, List<ScriptVariable> variables,
			ScriptVariable receiver)
		{
			if (receiver != null && !string.IsNullOrEmpty(receiver.TypeDescription)
				&& ScriptAnonymousTypes.IsAnonymousName(elementTypeName)
				&& string.Equals(ScriptTypeResolver.GetElementTypeName(receiver.TypeName), elementTypeName,
					StringComparison.Ordinal))
			{
				return receiver.TypeDescription;
			}
			return GetAnonymousElementDescription(elementTypeName, variables);
		}

		/// <summary>
		/// <para>获取匿名类型的说明</para>
		/// <para>例如 'a 是 new { int Age, string Name }</para>
		/// <para>说明来自可见的变量：变量的说明中写的就是这个匿名类型的定义，</para>
		/// <para>或者变量的元素是这个匿名类型（例如 IEnumerable&lt;'a&gt;）</para>
		/// </summary>
		/// <param name="typeName">匿名类型的名字（例如 'a）</param>
		/// <param name="variables">可见的变量</param>
		private static string GetAnonymousTypeDescription(string typeName, IList<ScriptVariable> variables)
		{
			return TemplateAnonymousType.GetAnonymousDescription(typeName, variables);
		}

		/// <summary>
		/// <para>获取匿名类型成员的说明</para>
		/// <para>限定符的类型是匿名类型时（例如 lambda 参数 item 的类型是 'a），</para>
		/// <para>成员就是匿名类型的属性</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="typeName">限定符的类型名（匿名类型时形如 'a）</param>
		/// <param name="word">成员名</param>
		private static string GetAnonymousMemberDescription(TemplateDocument document, TemplateRegion region,
			List<ScriptVariable> variables, string typeName, string word)
		{
			return GetAnonymousMemberDescription(document, region, variables, typeName, word, null);
		}

		/// <summary>
		/// <para>获取匿名类型成员的说明</para>
		/// <para>限定符的类型是匿名类型时（例如 lambda 参数 item 的类型是 'a），</para>
		/// <para>成员就是匿名类型的属性</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">脚本区域中的变量（用于推导属性的类型）</param>
		/// <param name="typeName">限定符的类型名（匿名类型时形如 'a）</param>
		/// <param name="word">成员名</param>
		/// <param name="anonymousDescription">匿名类型的说明（已知时给出，否则按类型名查找）</param>
		private static string GetAnonymousMemberDescription(TemplateDocument document, TemplateRegion region,
			List<ScriptVariable> variables, string typeName, string word, string anonymousDescription)
		{
			if (!ScriptAnonymousTypes.IsAnonymousName(typeName)) return null;

			string description = anonymousDescription;
			if (string.IsNullOrEmpty(description))
			{
				description = TemplateAnonymousType.GetAnonymousDescription(typeName, variables);
			}
			List<KeyValuePair<string, string>> properties = null;
			if (!string.IsNullOrEmpty(description))
			{
				properties = TemplateAnonymousType.ParseDescriptionProperties(description, typeName);
			}

			// 说明中没有属性时：从脚本中的匿名对象声明中取
			if (properties == null || properties.Count == 0)
			{
				if (document == null || region == null) return null;
				string script = document.GetScriptText(region);
				if (string.IsNullOrEmpty(script)) return null;
				ScriptAnonymousTypeInfo info = ScriptAnonymousTypes.FindByName(
					ScriptAnonymousTypes.Scan(script, script.Length), typeName);
				if (info == null || info.Properties == null || info.Properties.Count == 0) return null;

				properties = new List<KeyValuePair<string, string>>();
				foreach (TemplateAnonymousType.Property property in info.Properties)
				{
					string propertyType = TemplateAnonymousType.GetPropertyTypeName(document, region, variables,
						property);
					properties.Add(new KeyValuePair<string, string>(property.Name, propertyType));
				}
				if (string.IsNullOrEmpty(description))
				{
					description = TemplateAnonymousType.GetTypeDescription(typeName, info.Properties,
						p => TemplateAnonymousType.GetPropertyTypeName(document, region, variables, p));
				}
			}

			foreach (KeyValuePair<string, string> property in properties)
			{
				if (!string.Equals(property.Key, word, StringComparison.Ordinal)) continue;
				string display = string.IsNullOrEmpty(property.Value)
					? typeName + "." + word
					: property.Value + " " + typeName + "." + word;
				return "(属性) " + display + "\n" + description;
			}
			return null;
		}

		/// <summary>
		/// <para>获取变量的匿名类型声明</para>
		/// <para>变量是匿名对象时（var a = new { Age = 18 }）返回它的声明，</para>
		/// <para>不是匿名对象时返回 null</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="name">变量的名称</param>
		/// <param name="position">成员名的位置（文档偏移）</param>
		private static TemplateAnonymousType.Declaration GetAnonymousTypeDeclaration(TemplateDocument document,
			TemplateRegion region, string name, int position)
		{
			if (document == null || region == null) return null;
			if (string.IsNullOrEmpty(name)) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;
			int limit = position - region.ContentStart;
			if (limit < 0) return null;
			return TemplateAnonymousType.Find(script, limit, name);
		}

		/// <summary>
		/// <para>获取带作用域的参数（方法参数、lambda 参数）的类型名</para>
		/// <para>限定符是参数时（例如 list.Select(x =&gt; x.OrderNo) 中的 x），</para>
		/// <para>按参数的类型查找它的成员</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="name">限定符的名称</param>
		/// <param name="wordStart">成员名的起始位置（文档偏移）</param>
		/// <param name="variables">脚本区域中的变量（用于推导 lambda 参数的类型）</param>
		private static string GetScopedParameterTypeName(TemplateDocument document, TemplateRegion region,
			string name, int wordStart, List<ScriptVariable> variables)
		{
			if (document == null || region == null) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;

			int qualifierStart = GetSimpleQualifierStart(document.Text, wordStart, region.ContentStart);
			if (qualifierStart < 0) return null;
			int offset = qualifierStart - region.ContentStart;
			if (offset < 0 || offset > script.Length) return null;

			foreach (ScriptScopedParameter parameter in ScriptVariableScanner.ScanScopedParameters(script))
			{
				if (!string.Equals(parameter.Name, name, StringComparison.Ordinal)) continue;
				if (!parameter.Contains(offset)) continue;

				string typeName = parameter.TypeName;
				// lambda 参数的类型要按委托的类型推导（例如 list.Select(x => x) 中的 Order）
				if (string.IsNullOrEmpty(typeName) && parameter.IsLambda)
				{
					var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
					typeName = ScriptVariableScanner.InferLambdaParameterTypeName(script, parameter,
						variables, namespaces);
				}
				return typeName;
			}
			return null;
		}

		/// <summary>
		/// <para>按类型名查找成员的说明</para>
		/// <para>先在程序集中的类型中查找，找不到时再到项目源代码中查找</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="typeName">类型名</param>
		/// <param name="word">成员名</param>
		private static string FindMemberDescriptionByTypeName(TemplateDocument document, string typeName, string word)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			Type type = ScriptTypeResolver.Resolve(typeName);
			if (type != null)
			{
				string description = FindMemberDescription(ScriptTypeResolver.GetInstanceMembers(type), word);
				if (!string.IsNullOrEmpty(description)) return description;

				description = FindExtensionMethodDescription(document, type, word,
					ScriptTypeResolver.GetElementTypeName(typeName));
				if (!string.IsNullOrEmpty(description)) return description;
			}

			// 项目自身的类型：程序集在 VS 中无法加载时，成员信息来自源代码
			return FindSourceMemberDescription(typeName, word);
		}

		/// <summary>
		/// <para>获取 LINQ 查询的范围变量（from o in list 中的 o）的类型名</para>
		/// <para>范围变量的类型是数据源的元素类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="name">范围变量的名称</param>
		/// <param name="wordStart">成员名的起始位置（文档偏移）</param>
		/// <param name="variables">脚本区域中的变量（用于推导数据源的类型）</param>
		private static string GetLinqRangeVariableTypeName(TemplateDocument document, TemplateRegion region,
			string name, int wordStart, List<ScriptVariable> variables)
		{
			if (document == null || region == null) return null;
			if (string.IsNullOrEmpty(name)) return null;
			LinqQueryScope scope = LinqQueryScopeScanner.GetScope(document, wordStart);
			foreach (var rangeVariable in scope.RangeVariables)
			{
				if (!string.Equals(rangeVariable.Name, name, StringComparison.Ordinal)) continue;
				return LinqRangeVariableType.Infer(document, region, variables, rangeVariable.Source);
			}
			return null;
		}

		/// <summary>
		/// <para>获取 LINQ 查询的范围变量的数据源表达式</para>
		/// <para>例如 from o in list 中的 o 的数据源是 list</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="name">范围变量的名称</param>
		/// <param name="wordStart">成员名的起始位置（文档偏移）</param>
		private static string GetLinqRangeVariableSource(TemplateDocument document, TemplateRegion region,
			string name, int wordStart)
		{
			if (document == null || region == null) return null;
			if (string.IsNullOrEmpty(name)) return null;
			LinqQueryScope scope = LinqQueryScopeScanner.GetScope(document, wordStart);
			foreach (var rangeVariable in scope.RangeVariables)
			{
				if (!string.Equals(rangeVariable.Name, name, StringComparison.Ordinal)) continue;
				return rangeVariable.Source;
			}
			return null;
		}

		/// <summary>
		/// <para>取简单限定符的起始位置</para>
		/// <para>例如 sb. 中的 sb；不是简单限定符时返回 -1</para>
		/// </summary>
		private static int GetSimpleQualifierStart(string text, int wordStart, int limit)
		{
			if (text == null) return -1;
			int i = wordStart - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit || text[i] != '.') return -1;

			int j = i - 1;
			while (j >= limit && char.IsWhiteSpace(text[j])) j--;
			int end = j + 1;
			while (j >= limit && IsIdentifierChar(text[j])) j--;
			int start = j + 1;
			return end <= start ? -1 : start;
		}

		/// <summary>
		/// <para>取限定符的完整表达式</para>
		/// <para>例如 order、System.Text.StringBuilder、orders.OrderByDescending(a =&gt; a.Created)</para>
		/// </summary>
		private static string GetQualifierExpression(string text, int wordStart, int limit)
		{
			if (text == null) return null;
			int i = wordStart - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit || text[i] != '.') return null;

			return ScriptExpressionResolver.GetQualifierExpression(text, i, limit);
		}

		/// <summary>
		/// <para>在扩展方法中查找指定名称的成员</para>
		/// <para>扩展方法定义在模板可见的命名空间中（例如 System.Linq）</para>
		/// </summary>
		private static string FindExtensionMethodDescription(TemplateDocument document, Type targetType, string word, string elementTypeName)
		{
			var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
			if (namespaces.Count == 0) return null;
			// 与目标类型最匹配的方法优先（当前类型 → 当前实现的接口 → 父类型 → 父接口）
			MemberInfoEntry member = ScriptTypeResolver.FindExtensionMethod(
				ScriptTypeResolver.GetExtensionMethods(targetType, namespaces, elementTypeName), word, targetType);
			if (member == null) return null;
			return "(扩展方法) " + member.Description;
		}

		/// <summary>
		/// <para>获取扩展方法的说明（泛型方法的类型参数按实参推断）</para>
		/// <para>例如 list.Select(a =&gt; new { Age = a }) 的返回类型是 IEnumerable&lt;'a&gt;，</para>
		/// <para>而不是保留泛型参数的名称</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">脚本区域中的变量</param>
		/// <param name="variable">接收者的变量</param>
		/// <param name="word">扩展方法的名字</param>
		/// <param name="wordStart">方法名在文档中的位置</param>
		private static string GetInferredExtensionMethodDescription(TemplateDocument document, TemplateRegion region,
			List<ScriptVariable> variables, ScriptVariable variable, string word, int wordStart)
		{
			if (document == null || region == null || variable == null) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;

			// 调用的参数：方法名之后括号中的内容
			string arguments;
			int argumentsStart;
			if (!TryGetCallArguments(document.Text, wordStart + word.Length, out arguments, out argumentsStart))
			{
				return null;
			}

			string sourceTypeName = variable.TypeName;
			if (string.IsNullOrEmpty(sourceTypeName)) return null;
			Type sourceType = ScriptTypeResolver.Resolve(sourceTypeName);
			if (sourceType == null) return null;

			var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
			// 与目标类型最匹配的方法优先（当前类型 → 当前实现的接口 → 父类型 → 父接口）
			MethodInfo method = ScriptTypeResolver.FindExtensionMethod(
				ScriptTypeResolver.GetApplicableExtensionMethodDefinitions(sourceType, namespaces), word, sourceType);
			if (method == null) return null;

			ScriptCallType call = ScriptCallInference.Infer(document, region, variables, script, sourceTypeName,
				method, arguments, argumentsStart - region.ContentStart, variable.TypeDescription);
			if (call == null) return null;

			// 匿名类型的名字在提示中按出现的顺序重新编号（'a、'b…）
			var renamer = new ScriptAnonymousRenamer();
			renamer.Register(call.SourceElementTypeName);
			renamer.Register(call.ElementTypeName);

			string description = "(扩展方法) "
				+ ScriptTypeResolver.DescribeExtensionMethod(method, call.GenericMap);
			description = renamer.Rename(description);

			var lines = new List<string>();
			if (!string.IsNullOrEmpty(call.SourceDescription)) lines.Add(renamer.Rename(call.SourceDescription));
			// 结果的元素与接收者的元素相同时，说明是一样的，不重复给出
			if (!string.IsNullOrEmpty(call.ElementDescription)
				&& call.ElementDescription != call.SourceDescription)
			{
				lines.Add(renamer.Rename(call.ElementDescription));
			}
			if (lines.Count > 0) description += "\n" + string.Join("\n", lines);
			return description;
		}

		/// <summary>
		/// <para>取方法调用的参数</para>
		/// <para>参数是方法名之后括号中的内容，位置是文档中的偏移</para>
		/// </summary>
		/// <param name="text">文档的文本</param>
		/// <param name="wordEnd">方法名结束的位置</param>
		/// <param name="arguments">调用的参数</param>
		/// <param name="argumentsStart">参数在文档中的起始位置</param>
		private static bool TryGetCallArguments(string text, int wordEnd, out string arguments, out int argumentsStart)
		{
			arguments = null;
			argumentsStart = -1;
			if (text == null) return false;

			int i = wordEnd;
			while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
			if (i >= text.Length || text[i] != '(') return false;
			int close = FindClosingParenthesis(text, i);
			if (close < 0) return false;

			arguments = text.Substring(i + 1, close - i - 1);
			argumentsStart = i + 1;
			return true;
		}

		/// <summary>
		/// 查找与左小括号配对的右小括号，找不到时返回 -1
		/// </summary>
		private static int FindClosingParenthesis(string text, int start)
		{
			int depth = 0;
			for (int i = start; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '"' || c == '\'')
				{
					i = SkipStringLiteral(text, i) - 1;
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
		/// 跳过字符串字面量，返回结束后的位置
		/// </summary>
		private static int SkipStringLiteral(string text, int start)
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
		/// <para>在项目源代码中查找类型的成员</para>
		/// <para>例如 order.ProductCount 中的 ProductCount</para>
		/// </summary>
		private static string FindSourceMemberDescription(string typeName, string word)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string bare = typeName.Trim();
			int lt = bare.IndexOf('<');
			if (lt > 0) bare = bare.Substring(0, lt).Trim();
			int dot = bare.LastIndexOf('.');
			if (dot > 0 && dot < bare.Length - 1) bare = bare.Substring(dot + 1);

			var members = TemplateProjectInfo.GetSourceMembers(bare);
			foreach (var member in members)
			{
				if (!string.Equals(member.Name, word, StringComparison.Ordinal)) continue;
				string description = "(" + member.Kind + ") " + member.DisplayText;
				// 注释文本两边的空白要去掉
				if (!string.IsNullOrEmpty(member.Summary)) return description + "\n" + member.Summary.Trim();
				return description;
			}
			return null;
		}

		/// <summary>
		/// 在成员列表中查找指定名称的成员并给出说明
		/// </summary>
		private static string FindMemberDescription(IEnumerable<MemberInfoEntry> members, string word)
		{
			foreach (var member in members)
			{
				if (!string.Equals(member.Name, word, StringComparison.Ordinal)) continue;
				if (string.IsNullOrEmpty(member.Description)) return null;
				string kind = member.Kind == MemberInfoEntryKind.Method ? "(方法) " : "(属性) ";
				// 注释文本两边的空白要去掉
				if (!string.IsNullOrEmpty(member.Summary))
				{
					return kind + member.Description + "\n" + member.Summary.Trim();
				}
				return kind + member.Description;
			}
			return null;
		}

		/// <summary>
		/// <para>取标识符前面的限定符链</para>
		/// <para>例如 sb. 中的 sb、System.Text. 中的 System.Text；没有点号时返回 null</para>
		/// </summary>
		private static string GetQualifierChain(string text, int wordStart, int limit)
		{
			if (text == null) return null;
			int i = wordStart - 1;
			// 点号与标识符之间可能有空白
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit || text[i] != '.') return null;

			int j = i - 1;
			// 空传播运算符 ?.
			if (j >= limit && text[j] == '?') j--;
			while (j >= limit && char.IsWhiteSpace(text[j])) j--;
			int end = j + 1;
			// 向前扫描名称链
			while (j >= limit && (IsIdentifierChar(text[j]) || text[j] == '.')) j--;
			int start = j + 1;
			if (end <= start) return null;
			return text.Substring(start, end - start).Trim('.');
		}

		/// <summary>
		/// <para>获取指定位置所在的标识符</para>
		/// <para>鼠标停在标识符的任意一个字符上都能取到，范围也覆盖整个标识符</para>
		/// </summary>
		private static bool TryGetWordAt(string text, int position, out int start, out int length)
		{
			start = 0;
			length = 0;
			if (text == null) return false;
			if (position < 0 || position > text.Length) return false;

			// 鼠标停在标识符的某个字符上
			if (position < text.Length && IsIdentifierChar(text[position]))
			{
				int s = position;
				while (s > 0 && IsIdentifierChar(text[s - 1])) s--;
				int e = position + 1;
				while (e < text.Length && IsIdentifierChar(text[e])) e++;
				start = s;
				length = e - s;
				return length > 0;
			}

			// 鼠标停在标识符之后（紧邻最后一个字符）
			if (position > 0 && IsIdentifierChar(text[position - 1]))
			{
				int s = position - 1;
				while (s > 0 && IsIdentifierChar(text[s - 1])) s--;
				start = s;
				length = position - s;
				return length > 0;
			}
			return false;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
