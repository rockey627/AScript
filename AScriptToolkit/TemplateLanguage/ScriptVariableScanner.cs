using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 变量的类别
	/// </summary>
	public enum ScriptVariableCategory
	{
		/// <summary>局部变量</summary>
		Local = 0,
		/// <summary>参数（由 @parameter 声明）</summary>
		Parameter = 1,
		/// <summary>字段（模板内置对象、@context 声明的对象）</summary>
		Field = 2,
	}

	/// <summary>
	/// 脚本中声明的变量
	/// </summary>
	public sealed class ScriptVariable
	{
		/// <summary>变量名</summary>
		public string Name { get; private set; }
		/// <summary>类型名，未知时为 null</summary>
		public string TypeName { get; private set; }
		/// <summary>说明</summary>
		public string Description { get; private set; }
		/// <summary>是否由语句声明（parameter、context）</summary>
		public bool IsStatement { get; private set; }
		/// <summary>变量类别</summary>
		public ScriptVariableCategory Category { get; private set; }
		/// <summary>
		/// <para>类型的补充说明</para>
		/// <para>例如 LINQ 查询的元素是匿名类型时的说明（'a 是 new { int Age }）</para>
		/// </summary>
		public string TypeDescription { get; set; }

		/// <summary>
		/// <para>声明在脚本内容中的位置</para>
		/// <para>不知道时为 -1</para>
		/// </summary>
		public int DeclarationStart { get; set; } = -1;

		/// <summary>
		/// <para>foreach 循环的集合</para>
		/// <para>不是 foreach 声明的变量为 null</para>
		/// </summary>
		public string ForeachCollection { get; set; }

		public ScriptVariable(string name, string typeName, string description, bool isStatement,
			ScriptVariableCategory category = ScriptVariableCategory.Local)
		{
			this.Name = name;
			this.TypeName = typeName;
			this.Description = description;
			this.IsStatement = isStatement;
			this.Category = category;
		}

		/// <summary>
		/// 类别对应的中文名称
		/// </summary>
		public static string GetCategoryLabel(ScriptVariableCategory category)
		{
			switch (category)
			{
				case ScriptVariableCategory.Parameter: return "(参数)";
				case ScriptVariableCategory.Field: return "(字段)";
				default: return "(局部变量)";
			}
		}

		/// <summary>
		/// <para>变量的显示文本，格式为：类别 类型 变量名</para>
		/// <para>例如：局部变量 int total、参数 string name、字段 output</para>
		/// </summary>
		public string DisplayText
		{
			get
			{
				return GetDisplayText(this.TypeName);
			}
		}

		/// <summary>
		/// <para>显示文本（类型名可以替换）</para>
		/// <para>类型名中的匿名类型要按提示的上下文重新编号，因此显示时可以替换类型名</para>
		/// </summary>
		/// <param name="typeName">类型名（为 null 时使用变量自己的类型名）</param>
		public string GetDisplayText(string typeName)
		{
			string label = GetCategoryLabel(this.Category);
			string name = typeName ?? this.TypeName;
			return name == null
				? label + " " + this.Name
				: label + " " + name + " " + this.Name;
		}
	}

	/// <summary>
	/// <para>扫描脚本块中的变量声明</para>
	/// <para>支持 parameter / context 语句声明的变量，以及 var、类型声明、foreach、for 中声明的局部变量</para>
	/// </summary>
	public static class ScriptVariableScanner
	{
		private static readonly Regex _foreachRegex = new Regex(
			@"foreach\s*\(\s*(?:var\s+)?([A-Za-z_]\w*)\s+([A-Za-z_]\w*)\s+in\s+([^)]*)\)",
			RegexOptions.Compiled);

		private static readonly Regex _forRegex = new Regex(
			@"for\s*\(\s*(?:var\s+)?([A-Za-z_]\w*)\s+([A-Za-z_]\w*)\s*=",
			RegexOptions.Compiled);

		private static readonly Regex _varRegex = new Regex(
			@"(?<![\w\.])var\s+([A-Za-z_]\w*)",
			RegexOptions.Compiled);

		private static readonly Regex _typedRegex = new Regex(
			@"(?<![\w\.\)\]])(?:readonly\s+|const\s+|static\s+)*(string|bool|char|byte|sbyte|short|ushort|int|uint|long|ulong|float|double|decimal|object|DateTime|TimeSpan|Guid|Version|List|HashSet|Dictionary|IList|IDictionary|IEnumerable|Array|Task|Thread|ExpandoObject|[A-Z][A-Za-z0-9_]*)(?![A-Za-z0-9_])\s*([A-Za-z_]\w*)\s*(?=[=;,)])",
			RegexOptions.Compiled);

		private static readonly Regex _assignmentRegex = new Regex(
			@"(?<![\w\.\]\)])([A-Za-z_]\w*)\s*=(?![=>])",
			RegexOptions.Compiled);

		/// <summary>
		/// <para>lambda 表达式：x =&gt; ... 或 (x, y) =&gt; ...</para>
		/// <para>lambda 的参数也是局部变量</para>
		/// </summary>
		private static readonly Regex _lambdaRegex = new Regex(
			@"(?<![\w\.])(?:\((?<list>[^()]*)\)|(?<single>[A-Za-z_]\w*))\s*=>",
			RegexOptions.Compiled);

		/// <summary>
		/// 用于推断变量类型的赋值语句
		/// <para>lambda 的箭头（=&gt;）不是赋值，不能当成赋值语句</para>
		/// </summary>
		private static readonly Regex _inferRegex = new Regex(
			@"([A-Za-z_]\w*)\s*=(?![=>])\s*([^;\r\n]+)",
			RegexOptions.Compiled);

		/// <summary>
		/// <para>扫描整个文档中语句声明的变量</para>
		/// <para>parameter、context 是脚本语句，它们声明的变量在整个文档中都可见；</para>
		/// <para>语句可以出现在脚本行、脚本块、表达式中</para>
		/// </summary>
		public static List<ScriptVariable> ScanStatements(TemplateDocument document)
		{
			var result = new List<ScriptVariable>();
			if (document == null) return result;
			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptLine
					&& region.Type != TemplateRegionType.ScriptBlock
					&& region.Type != TemplateRegionType.Expression)
				{
					continue;
				}
				string text = document.GetScriptText(region);
				var declarations = new List<Tuple<string, string, TemplateStatementKind>>();
				TemplateStatement.GetDeclarations(text, declarations);
				foreach (var declaration in declarations)
				{
					string name = declaration.Item1;
					string typeName = declaration.Item2;
					TemplateStatementKind kind = declaration.Item3;
					string desc = kind == TemplateStatementKind.Parameter
						? "模板参数（由 parameter 语句声明）"
						: "模板上下文对象（由 context 语句声明）";
					ScriptVariableCategory category = kind == TemplateStatementKind.Parameter
						? ScriptVariableCategory.Parameter
						: ScriptVariableCategory.Field;
					ScriptVariable variable = new ScriptVariable(name, typeName, desc, true, category);
					// 语句声明的对象也可以是匿名对象（@context user = new { Name = "John" }）
					if (string.IsNullOrEmpty(typeName))
					{
						TemplateAnonymousType.Declaration anonymous =
							TemplateAnonymousType.Find(text, text.Length, name);
						if (anonymous != null)
						{
							variable = new ScriptVariable(name, TemplateAnonymousType.TypeName, desc, true, category);
							variable.TypeDescription = TemplateAnonymousType.GetTypeDescription(anonymous.Properties,
								p => TemplateAnonymousType.GetPropertyTypeName(document, region, null, p));
						}
					}
					result.Add(variable);
				}
			}
			return result;
		}

		/// <summary>
		/// <para>扫描文档中可见的变量</para>
		/// <para>包括：语句（parameter、context）声明的变量、当前脚本区域中光标之前声明的局部变量，</para>
		/// <para>以及当前区域之前的脚本块、脚本行中声明的变量（后续脚本块中依然可见）</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="currentRegion">当前所在的区域</param>
		/// <param name="caretInCurrentRegion">光标在当前区域脚本内容中的偏移</param>
		/// <param name="positionCaret">
		/// <para>按位置解析变量时使用的位置（脚本内容内的偏移）</para>
		/// <para>同一个名字可以被多次声明（例如两个 foreach 都用 a）时，</para>
		/// <para>按这个位置决定用哪一个声明；为 -1 时与光标的位置相同</para>
		/// </param>
		public static List<ScriptVariable> ScanDocument(TemplateDocument document, TemplateRegion currentRegion,
			int caretInCurrentRegion, int positionCaret = -1)
		{
			var result = ScanStatements(document);
			if (document == null || currentRegion == null) return result;

			// 按位置解析变量时使用的位置
			int resolveCaret = positionCaret < 0 ? caretInCurrentRegion : positionCaret;

			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptBlock && region.Type != TemplateRegionType.ScriptLine)
				{
					continue;
				}
				string script = document.GetScriptText(region);
				if (region.Start == currentRegion.Start)
				{
					result.AddRange(ScanLocals(script, caretInCurrentRegion, resolveCaret));
				}
				else if (region.Start < currentRegion.Start)
				{
					// 之前的脚本块中声明的变量，在后面的脚本块中依然可见
					result.AddRange(ScanLocals(script, script.Length));
				}
			}

			result = Deduplicate(result);

			// 推断变量的类型：此时指令声明的变量（例如 @context 的集合）也能参与推断，
			// 例如 var order = orders[0]; 中 order 的类型是集合的元素类型
			List<string> namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptBlock && region.Type != TemplateRegionType.ScriptLine)
				{
					continue;
				}
				string script = document.GetScriptText(region);
				int regionCaret = region.Start == currentRegion.Start ? resolveCaret : -1;
				// 推断类型时忽略注释中的内容（注释中的代码不是脚本的一部分）
				InferTypes(ScriptLexer.MaskComments(script), result);
				InferExpressionTypes(document, region, script, result);
				InferForeachElementTypes(script, result, regionCaret);
				// 类型之间有依赖：foreach 变量的类型要用集合变量的类型，
				// 集合变量的类型是推断出来的（例如 var q = q1.Where(...)），
				// 因此再推断一轮，后面的变量才能用上前面变量的类型
				InferExpressionTypes(document, region, script, result);
				InferForeachElementTypes(script, result, regionCaret);
				// 光标所在区域中的 lambda 参数按光标的位置确定类型：
				// 同名的参数出现在多个 lambda 中时，用光标处可见的那一个
				InferLambdaParameterTypes(script, result, namespaces, regionCaret);
			}

			return result;
		}

		/// <summary>
		/// <para>推断 lambda 参数的类型</para>
		/// <para>优先按调用方法的委托参数推断（例如 Func&lt;Order, bool&gt; 中的 Order），</para>
		/// <para>推断不出来时按集合的元素类型推断</para>
		/// <para>（例如 orders.OrderByDescending(a =&gt; a.Created) 中 a 的类型是集合的元素类型）</para>
		/// <para>同名的参数出现在多个 lambda 中时（例如两个 Where 的参数都叫 a），</para>
		/// <para>按光标的位置确定用哪一个：光标处可见的是最后一个（也是最内层的）那个</para>
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="variables">可见的变量（会被就地更新）</param>
		/// <param name="namespaces">可见的命名空间（用于查找扩展方法）</param>
		/// <param name="caret">光标在脚本内容中的位置（不知道时为 -1）</param>
		private static void InferLambdaParameterTypes(string scriptText, List<ScriptVariable> variables,
			List<string> namespaces, int caret)
		{
			if (string.IsNullOrEmpty(scriptText) || variables == null || variables.Count == 0) return;
			string masked = ScriptLexer.MaskStringsAndComments(scriptText);

			// 每个 lambda 的参数类型都记下来，最后按光标的位置确定用哪一个
			var candidates = new List<LambdaParameterType>();

			foreach (Match lambda in _lambdaRegex.Matches(masked))
			{
				List<ParameterEntry> parameters = GetLambdaParameters(lambda);
				if (parameters.Count == 0) continue;

				List<string> typeNames = GetLambdaParameterTypeNames(masked, lambda, variables, namespaces,
					parameters.Count);
				// lambda 的作用域：从参数列表到表达式体结束
				int scopeEnd = ScriptMethodScanner.FindBodyEnd(masked, lambda.Index + lambda.Length);
				if (scopeEnd < 0) scopeEnd = masked.Length;
				for (int i = 0; i < parameters.Count && i < typeNames.Count; i++)
				{
					if (string.IsNullOrEmpty(typeNames[i])) continue;
					candidates.Add(new LambdaParameterType
					{
						Name = parameters[i].Name,
						TypeName = typeNames[i],
						Start = parameters[i].Start,
						ScopeStart = lambda.Index,
						ScopeEnd = scopeEnd,
					});
				}
			}

			if (candidates.Count == 0) return;

			if (caret < 0)
			{
				// 不知道光标的位置：各个 lambda 的参数类型都按推断结果给出
				foreach (LambdaParameterType candidate in candidates)
				{
					SetVariableType(variables, candidate.Name, candidate.TypeName);
				}
				return;
			}

			// 光标处可见的 lambda 参数：光标在它的作用域之内
			// （作用域之外时这个参数不可见，不能用它覆盖同名变量的类型，
			//  例如 foreach(var a in q3) 中的 a 与前面 lambda 中的参数 a 同名）
			var visible = new List<LambdaParameterType>();
			var handled = new HashSet<string>(StringComparer.Ordinal);
			foreach (LambdaParameterType candidate in candidates)
			{
				if (!handled.Add(candidate.Name)) continue;
				LambdaParameterType found = FindVisibleLambdaParameter(candidates, candidate.Name, caret);
				if (found == null) continue;
				visible.Add(found);
			}

			foreach (LambdaParameterType candidate in visible)
			{
				// 覆盖之前推断出来的类型：前面 lambda 中的同名参数不能影响这里
				SetVariableType(variables, candidate.Name, candidate.TypeName, true);
			}
		}

		/// <summary>
		/// <para>找出光标处可见的同名 lambda 参数</para>
		/// <para>光标要在参数的作用域之内才算可见；</para>
		/// <para>作用域重叠时取最内层的那个（参数的位置最靠后的）</para>
		/// </summary>
		/// <param name="candidates">各个 lambda 中参数的类型</param>
		/// <param name="name">参数名</param>
		/// <param name="caret">光标在脚本内容中的位置</param>
		private static LambdaParameterType FindVisibleLambdaParameter(List<LambdaParameterType> candidates,
			string name, int caret)
		{
			LambdaParameterType visible = null;
			foreach (LambdaParameterType candidate in candidates)
			{
				if (!string.Equals(candidate.Name, name, StringComparison.Ordinal)) continue;
				// 光标不在这个参数的作用域内：它在光标处不可见
				if (caret < candidate.ScopeStart || caret > candidate.ScopeEnd) continue;
				if (visible == null || candidate.Start > visible.Start) visible = candidate;
			}
			return visible;
		}

		/// <summary>
		/// <para>推断 lambda 的参数类型</para>
		/// <para>优先按调用方法的委托参数推断（例如 Func&lt;Order, bool&gt; 中的 Order），</para>
		/// <para>推断不出来时按集合的元素类型推断</para>
		/// <para>（例如 orders.OrderByDescending(a =&gt; a.Created) 中 a 的类型是集合的元素类型）</para>
		/// </summary>
		/// <param name="masked">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="lambda">lambda 表达式</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="namespaces">可见的命名空间</param>
		/// <param name="count">参数的个数</param>
		/// <returns>各个参数的类型名，推断不出来的位置为 null</returns>
		private static List<string> GetLambdaParameterTypeNames(string masked, Match lambda,
			List<ScriptVariable> variables, List<string> namespaces, int count)
		{
			var typeNames = new List<string>();
			for (int i = 0; i < count; i++) typeNames.Add(null);

			// 调用方法的参数是委托类型时，按委托的参数类型推断
			ScriptCallContext context = ScriptCallAnalyzer.Analyze(masked, lambda.Index, variables, namespaces);
			if (context.IsDelegateArgument && context.DelegateParameterTypeNames != null)
			{
				bool inferred = false;
				for (int i = 0; i < typeNames.Count && i < context.DelegateParameterTypeNames.Length; i++)
				{
					// 类型解析不出来时（得到 object）按集合的元素类型推断更准确
					if (!IsKnownType(context.DelegateParameterTypes, i)) continue;
					typeNames[i] = context.DelegateParameterTypeNames[i];
					inferred = true;
				}
				if (inferred) return typeNames;
			}

			// 集合上的 lambda：按集合的元素类型推断
			string collection = FindEnclosingCollection(masked, lambda.Index);
			if (string.IsNullOrEmpty(collection)) return typeNames;

			string collectionType = FindVariableType(variables, collection);
			if (string.IsNullOrEmpty(collectionType)) return typeNames;

			string elementType = ScriptTypeResolver.GetElementTypeName(collectionType);
			if (string.IsNullOrEmpty(elementType)) return typeNames;

			for (int i = 0; i < typeNames.Count; i++) typeNames[i] = elementType;
			return typeNames;
		}

		/// <summary>
		/// <para>lambda 表达式的参数（按顺序）</para>
		/// <para>记录参数名与参数名在脚本内容中的位置</para>
		/// </summary>
		/// <param name="lambda">lambda 表达式</param>
		private static List<ParameterEntry> GetLambdaParameters(Match lambda)
		{
			var result = new List<ParameterEntry>();
			if (lambda.Groups["single"].Success)
			{
				Group group = lambda.Groups["single"];
				result.Add(new ParameterEntry
				{
					Name = group.Value,
					Start = group.Index,
					Length = group.Length,
				});
				return result;
			}
			if (!lambda.Groups["list"].Success) return result;

			string list = lambda.Groups["list"].Value;
			int listStart = lambda.Groups["list"].Index;
			int offset = 0;
			foreach (string part in list.Split(','))
			{
				string parameter = part.Trim();
				// 去掉默认值
				int equal = parameter.IndexOf('=');
				if (equal >= 0) parameter = parameter.Substring(0, equal).Trim();
				string[] words = parameter.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				string name = words.Length > 0 ? words[words.Length - 1].Replace("[]", string.Empty) : string.Empty;

				// 参数名在参数列表中的位置
				int leading = part.Length - part.TrimStart().Length;
				int nameOffset = 0;
				if (name.Length > 0)
				{
					nameOffset = parameter.LastIndexOf(name, StringComparison.Ordinal);
					if (nameOffset < 0) nameOffset = 0;
				}
				result.Add(new ParameterEntry
				{
					Name = name,
					Start = listStart + offset + leading + nameOffset,
					Length = name.Length,
				});
				offset += part.Length + 1;
			}
			return result;
		}

		/// <summary>
		/// <para>推断 lambda 参数的类型</para>
		/// <para>用于悬停提示：lambda 的参数在补全列表中能推导出类型，</para>
		/// <para>鼠标停在参数上时也要能给出类型</para>
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="parameter">参数</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="namespaces">可见的命名空间</param>
		/// <returns>类型名，推断不出来时返回 null</returns>
		public static string InferLambdaParameterTypeName(string scriptText, ScriptScopedParameter parameter,
			List<ScriptVariable> variables, List<string> namespaces)
		{
			if (string.IsNullOrEmpty(scriptText) || parameter == null) return null;
			if (!parameter.IsLambda) return parameter.TypeName;

			string masked = ScriptLexer.MaskStringsAndComments(scriptText);
			masked = TemplateStatement.MaskStatements(masked);

			foreach (Match lambda in _lambdaRegex.Matches(masked))
			{
				List<ParameterEntry> parameters = GetLambdaParameters(lambda);
				int index = -1;
				for (int i = 0; i < parameters.Count; i++)
				{
					if (parameters[i].Start != parameter.Start) continue;
					index = i;
					break;
				}
				if (index < 0) continue;

				List<string> typeNames = GetLambdaParameterTypeNames(masked, lambda, variables, namespaces,
					parameters.Count);
				if (index < typeNames.Count) return typeNames[index];
				return null;
			}
			return null;
		}

		/// <summary>
		/// <para>委托中指定位置的参数类型是不是明确的类型</para>
		/// <para>类型解析不出来时得到 object，这时按集合的元素类型推断更准确</para>
		/// </summary>
		private static bool IsKnownType(Type[] types, int index)
		{
			if (types == null || index < 0 || index >= types.Length) return false;
			Type type = types[index];
			return type != null && type != typeof(object);
		}

		/// <summary>
		/// <para>找出 lambda 所在的调用表达式中的集合</para>
		/// <para>例如 orders.OrderByDescending(a =&gt; ...) 中的集合是 orders</para>
		/// </summary>
		private static string FindEnclosingCollection(string masked, int lambdaIndex)
		{
			int limit = Math.Max(0, lambdaIndex - 200);
			for (int i = lambdaIndex - 1; i >= limit; i--)
			{
				if (masked[i] != '(') continue;

				int j = i - 1;
				while (j >= 0 && char.IsWhiteSpace(masked[j])) j--;
				int methodEnd = j + 1;
				while (j >= 0 && IsIdentifierChar(masked[j])) j--;
				int methodStart = j + 1;
				if (methodStart >= methodEnd) continue;

				while (j >= 0 && char.IsWhiteSpace(masked[j])) j--;
				if (j < 0 || masked[j] != '.') continue;
				j--;
				while (j >= 0 && char.IsWhiteSpace(masked[j])) j--;
				int nameEnd = j + 1;
				while (j >= 0 && IsIdentifierChar(masked[j])) j--;
				int nameStart = j + 1;
				if (nameStart >= nameEnd) continue;
				return masked.Substring(nameStart, nameEnd - nameStart);
			}
			return null;
		}

		/// <summary>
		/// 查找变量的类型
		/// </summary>
		private static string FindVariableType(List<ScriptVariable> variables, string name)
		{
			foreach (ScriptVariable variable in variables)
			{
				if (!string.Equals(variable.Name, name, StringComparison.Ordinal)) continue;
				return variable.TypeName;
			}
			return null;
		}

		/// <summary>
		/// 设置变量的类型（已经有类型的不覆盖）
		/// </summary>
		/// <param name="variables">可见的变量（会被就地更新）</param>
		/// <param name="name">变量的名字</param>
		/// <param name="typeName">类型名</param>
		/// <param name="overwrite">是否覆盖已经推断出来的类型</param>
		private static void SetVariableType(List<ScriptVariable> variables, string name, string typeName,
			bool overwrite = false)
		{
			for (int i = 0; i < variables.Count; i++)
			{
				ScriptVariable variable = variables[i];
				if (!string.Equals(variable.Name, name, StringComparison.Ordinal)) continue;
				if (variable.TypeName != null && !overwrite) return;
				var replacement = new ScriptVariable(variable.Name, typeName, variable.Description,
					variable.IsStatement, variable.Category);
				replacement.TypeDescription = variable.TypeDescription;
				replacement.DeclarationStart = variable.DeclarationStart;
				replacement.ForeachCollection = variable.ForeachCollection;
				variables[i] = replacement;
				return;
			}
		}

		/// <summary>
		/// <para>设置变量类型的补充说明</para>
		/// <para>例如 LINQ 查询的元素是匿名类型时的说明</para>
		/// </summary>
		/// <param name="variables">可见的变量（会被就地更新）</param>
		/// <param name="name">变量的名字</param>
		/// <param name="description">补充说明</param>
		private static void SetVariableDescription(List<ScriptVariable> variables, string name, string description)
		{
			if (string.IsNullOrEmpty(description)) return;
			for (int i = 0; i < variables.Count; i++)
			{
				ScriptVariable variable = variables[i];
				if (!string.Equals(variable.Name, name, StringComparison.Ordinal)) continue;
				variable.TypeDescription = description;
				return;
			}
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		/// <summary>
		/// <para>找出某个位置之前最后一次声明的 foreach 循环变量</para>
		/// <para>同一个名字可以被多个 foreach 声明（例如两个 foreach 都用 a），</para>
		/// <para>位置处的变量属于最后一次声明的那个</para>
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="name">变量的名字</param>
		/// <param name="position">位置（脚本内容内的偏移）</param>
		/// <param name="collection">循环的集合</param>
		/// <returns>找到时返回 true</returns>
		public static bool TryGetForeachCollection(string scriptText, string name, int position,
			out string collection)
		{
			collection = null;
			if (string.IsNullOrEmpty(scriptText) || string.IsNullOrEmpty(name)) return false;
			string masked = ScriptLexer.MaskStringsAndComments(scriptText);
			foreach (Match match in _foreachRegex.Matches(masked))
			{
				if (!string.Equals(match.Groups[2].Value, name, StringComparison.Ordinal)) continue;
				// 位置之后的声明在位置处还看不到
				if (match.Index > position) continue;
				collection = match.Groups[3].Value.Trim();
			}
			return !string.IsNullOrEmpty(collection);
		}

		/// <summary>
		/// <para>推断 foreach 循环变量的类型</para>
		/// <para>集合变量的类型是泛型容器时，取它的元素类型作为循环变量的类型</para>
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="variables">可见的变量（会被就地更新）</param>
		/// <param name="caret">光标在脚本内容中的位置（不知道时为 -1）</param>
		private static void InferForeachElementTypes(string scriptText, List<ScriptVariable> variables, int caret)
		{
			if (string.IsNullOrEmpty(scriptText) || variables == null || variables.Count == 0) return;
			string masked = ScriptLexer.MaskStringsAndComments(scriptText);

			// 同一个名字可以被多个 foreach 声明（例如两个 foreach 都用 a），
			// 光标处可见的是光标之前的最后一个声明
			var declarations = new Dictionary<string, Match>(StringComparer.Ordinal);
			var order = new List<string>();
			foreach (Match match in _foreachRegex.Matches(masked))
			{
				// 光标之后的声明在光标处还看不到
				if (caret >= 0 && match.Index > caret) continue;
				// 循环变量的作用域是整个 foreach 语句：作用域之外不可见
				if (caret >= 0 && FindStatementScopeEnd(masked, match.Index + match.Length) < caret) continue;
				string name = match.Groups[2].Value;
				if (string.IsNullOrEmpty(name)) continue;
				if (!declarations.ContainsKey(name)) order.Add(name);
				declarations[name] = match;
			}

			foreach (string name in order)
			{
				Match match = declarations[name];
				string collection = match.Groups[3].Value.Trim();
				if (collection.Length == 0) continue;

				string collectionType = FindVariableType(variables, collection);
				if (string.IsNullOrEmpty(collectionType)) continue;

				string elementType = ScriptTypeResolver.GetElementTypeName(collectionType);
				if (string.IsNullOrEmpty(elementType)) continue;

				SetVariableType(variables, name, elementType);

				// 集合的元素是匿名类型时，循环变量的说明用集合的说明
				// （不同查询中的匿名类型都叫 'a，按类型名查会拿到别的查询的匿名类型）
				if (!ScriptAnonymousTypes.IsAnonymousName(elementType)) continue;
				foreach (ScriptVariable variable in variables)
				{
					if (!string.Equals(variable.Name, collection, StringComparison.Ordinal)) continue;
					if (string.IsNullOrEmpty(variable.TypeDescription)) break;
					SetVariableDescription(variables, name, variable.TypeDescription);
					break;
				}
			}
		}

		/// <summary>
		/// <para>求语句的作用域结束位置</para>
		/// <para>循环变量（foreach、for）的作用域是整个语句（包含它的代码块），语句之后不可见</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="bodyStart">语句头之后的位置</param>
		/// <returns>作用域的结束位置，找不到时为内容的末尾</returns>
		private static int FindStatementScopeEnd(string text, int bodyStart)
		{
			if (string.IsNullOrEmpty(text)) return 0;
			int i = bodyStart;
			while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
			if (i >= text.Length) return text.Length;
			// 代码块：作用域到与左括号配对的右括号为止
			if (text[i] == '{')
			{
				int depth = 0;
				for (int j = i; j < text.Length; j++)
				{
					char c = text[j];
					if (c == '{') depth++;
					else if (c == '}')
					{
						depth--;
						if (depth == 0) return j;
					}
				}
				return text.Length;
			}
			// 不是代码块：作用域到语句结束为止
			int end = ScriptMethodScanner.FindExpressionEnd(text, i);
			return end < 0 ? text.Length : end;
		}

		/// <summary>
		/// <para>求位置所在的代码块的结束位置</para>
		/// <para>局部变量的作用域是所在的代码块，代码块之后不可见；</para>
		/// <para>不在代码块中时作用域到内容末尾</para>
		/// </summary>
		/// <param name="blocks">内容中的代码块（每项是起始位置与结束位置）</param>
		/// <param name="position">位置</param>
		private static int FindEnclosingBlockEnd(List<int[]> blocks, int position)
		{
			if (blocks == null) return int.MaxValue;
			int end = int.MaxValue;
			foreach (int[] block in blocks)
			{
				if (block[0] >= position) continue;
				if (block[1] < position) continue;
				if (block[1] < end) end = block[1];
			}
			return end;
		}

		/// <summary>
		/// <para>找出内容中的所有代码块</para>
		/// <para>每项是左括号与右括号的位置</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		private static List<int[]> FindBlocks(string text)
		{
			var result = new List<int[]>();
			if (string.IsNullOrEmpty(text)) return result;
			var starts = new Stack<int>();
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '{') starts.Push(i);
				else if (c == '}' && starts.Count > 0)
				{
					result.Add(new[] { starts.Pop(), i });
				}
			}
			return result;
		}

		/// <summary>
		/// <para>屏蔽 foreach 的括号部分</para>
		/// <para>循环变量的声明由 foreach 单独处理，屏蔽之后不会被当成普通的变量声明</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		private static string MaskForeachHeaders(string text)
		{
			if (string.IsNullOrEmpty(text)) return text;
			var sb = new StringBuilder(text);
			foreach (Match match in _foreachRegex.Matches(text))
			{
				int end = match.Index + match.Length;
				if (end > sb.Length) end = sb.Length;
				for (int i = match.Index; i < end; i++) sb[i] = ' ';
			}
			return sb.ToString();
		}

		/// <summary>
		/// <para>屏蔽 for 的括号部分</para>
		/// <para>循环变量的声明由 for 单独处理，屏蔽之后不会被当成普通的变量声明</para>
		/// <para>（否则 for(var x=0;...) 中的 var x 会被当成块级局部变量，for 之后也可见）</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		private static string MaskForHeaders(string text)
		{
			if (string.IsNullOrEmpty(text)) return text;
			var sb = new StringBuilder(text);
			int i = 0;
			while (i < text.Length)
			{
				if (!IsKeywordAt(text, i, "for"))
				{
					i++;
					continue;
				}
				int open = i + 3;
				while (open < text.Length && char.IsWhiteSpace(text[open])) open++;
				if (open >= text.Length || text[open] != '(')
				{
					i += 3;
					continue;
				}
				int close = FindMatchingParen(text, open);
				if (close < 0)
				{
					break;
				}
				for (int j = i; j <= close && j < sb.Length; j++) sb[j] = ' ';
				i = close + 1;
			}
			return sb.ToString();
		}

		/// <summary>
		/// <para>位置处是否是关键字（前后不是标识符字符）</para>
		/// </summary>
		/// <param name="text">文本</param>
		/// <param name="index">位置</param>
		/// <param name="keyword">关键字</param>
		private static bool IsKeywordAt(string text, int index, string keyword)
		{
			if (index + keyword.Length > text.Length) return false;
			if (string.Compare(text, index, keyword, 0, keyword.Length, StringComparison.Ordinal) != 0) return false;
			if (index > 0 && IsIdentifierChar(text[index - 1])) return false;
			int after = index + keyword.Length;
			if (after < text.Length && IsIdentifierChar(text[after])) return false;
			return true;
		}

		/// <summary>
		/// <para>求与左括号配对的右括号的位置</para>
		/// <para>找不到时返回 -1</para>
		/// </summary>
		/// <param name="text">文本</param>
		/// <param name="open">左括号的位置</param>
		private static int FindMatchingParen(string text, int open)
		{
			int depth = 0;
			for (int i = open; i < text.Length; i++)
			{
				char c = text[i];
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
		/// <para>求 for 语句的作用域结束位置</para>
		/// <para>循环变量的作用域是整个 for 语句（头部与循环体）</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="forIndex">for 关键字的位置</param>
		private static int FindForScopeEnd(string text, int forIndex)
		{
			int open = forIndex + 3;
			while (open < text.Length && char.IsWhiteSpace(text[open])) open++;
			if (open >= text.Length || text[open] != '(') return FindStatementScopeEnd(text, forIndex);
			int close = FindMatchingParen(text, open);
			if (close < 0) return text.Length;
			return FindStatementScopeEnd(text, close + 1);
		}

		/// <summary>
		/// 扫描脚本区域中声明的局部变量
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="caret">光标位置（脚本内容内的偏移），只扫描该位置之前的声明</param>
		/// <param name="positionCaret">
		/// <para>按作用域过滤声明时使用的位置（脚本内容内的偏移）</para>
		/// <para>为 -1 时与光标的位置相同</para>
		/// </param>
		public static List<ScriptVariable> ScanLocals(string scriptText, int caret, int positionCaret = -1)
		{
			var result = new List<ScriptVariable>();
			if (string.IsNullOrEmpty(scriptText)) return result;

			int limit = caret < 0 ? scriptText.Length : Math.Min(caret, scriptText.Length);
			string head = scriptText.Substring(0, limit);
			// 按作用域过滤声明时使用的位置
			int position = positionCaret < 0 ? limit : positionCaret;

			// 参数只在方法体（或 lambda 表达式体）内部可见：
			// 方法体与表达式体的位置需要在完整的内容中计算，因此先处理完整的内容
			string fullMasked = ScriptLexer.MaskStringsAndComments(scriptText);
			// 语句（using、parameter、context）声明的变量不是局部变量
			fullMasked = TemplateStatement.MaskStatements(fullMasked);
			List<ScriptMethod> methods = ScriptMethodScanner.ScanText(fullMasked);
			// 参数列表中的内容不是变量声明（例如 int Add(int a) 中的 a），
			// 屏蔽之后由下面的参数解析按可见范围重新加入
			string masked = MaskParameterLists(fullMasked, methods).Substring(0, limit);

			// 声明过的变量名：这些名字是局部变量，不是模板的字段
			// （不论声明的作用域在哪里，都不是字段）
			var declaredNames = new HashSet<string>(StringComparer.Ordinal);
			foreach (Match match in _foreachRegex.Matches(masked))
			{
				declaredNames.Add(match.Groups[2].Value);
			}

			// foreach (var item in list)
			foreach (Match match in _foreachRegex.Matches(masked))
			{
				// 循环变量的作用域是整个 foreach 语句：作用域之外不可见
				int scopeEnd = FindStatementScopeEnd(fullMasked, match.Index + match.Length);
				if (position > scopeEnd) continue;

				string typeName = match.Groups[1].Value == "var" ? null : match.Groups[1].Value;
				var variable = new ScriptVariable(match.Groups[2].Value, typeName, "foreach 循环变量", false);
				variable.DeclarationStart = match.Groups[2].Index;
				variable.ForeachCollection = match.Groups[3].Value.Trim();
				result.Add(variable);
			}

			// foreach 的括号部分屏蔽之后，循环变量不会被当成普通的变量声明
			string withoutForeach = MaskForeachHeaders(masked);
			// for 的括号部分屏蔽之后，循环变量不会被当成普通的变量声明
			string withoutControl = MaskForHeaders(withoutForeach);
			// 代码块：局部变量的作用域是所在的代码块
			List<int[]> blocks = FindBlocks(fullMasked);

			// for (int i = 0; ...)
			foreach (Match match in _forRegex.Matches(withoutForeach))
			{
				declaredNames.Add(match.Groups[2].Value);
				// 循环变量的作用域是整个 for 语句：作用域之外不可见
				int scopeEnd = FindForScopeEnd(fullMasked, match.Index);
				if (position > scopeEnd) continue;

				string typeName = match.Groups[1].Value == "var" ? null : match.Groups[1].Value;
				result.Add(new ScriptVariable(match.Groups[2].Value, typeName, "for 循环变量", false));
			}

			// var name
			foreach (Match match in _varRegex.Matches(withoutControl))
			{
				declaredNames.Add(match.Groups[1].Value);
				// 局部变量的作用域是所在的代码块：代码块之后不可见
				if (position > FindEnclosingBlockEnd(blocks, match.Groups[1].Index)) continue;
				result.Add(new ScriptVariable(match.Groups[1].Value, null, "局部变量", false));
			}

			// 初始化器中的「属性名 = 值」是这个对象的属性，不是变量声明，
			// 因此扫描类型声明时也要把初始化器中的内容屏蔽掉
			// （否则 Amount = 5m 会被当成「类型 Amount 的变量 t」之类的声明）
			string withoutInitializers = TemplateObjectInitializer.MaskInitializers(withoutControl);

			// Type name
			foreach (Match match in _typedRegex.Matches(withoutInitializers))
			{
				declaredNames.Add(match.Groups[2].Value);
				// 局部变量的作用域是所在的代码块：代码块之后不可见
				if (position > FindEnclosingBlockEnd(blocks, match.Groups[2].Index)) continue;
				result.Add(new ScriptVariable(match.Groups[2].Value, match.Groups[1].Value, "局部变量", false));
			}

			// 自定义方法的参数：参数只在方法体内部可见
			foreach (ScriptMethod method in methods)
			{
				if (!method.Contains(limit)) continue;
				foreach (ScriptVariable parameter in ParseParameters(method))
				{
					declaredNames.Add(parameter.Name);
					result.Add(parameter);
				}
			}

			// lambda 表达式的参数：参数只在表达式体内部可见
			foreach (ScriptVariable parameter in ParseLambdaParameters(fullMasked, limit))
			{
				declaredNames.Add(parameter.Name);
				result.Add(parameter);
			}

			// 赋值语句：没有声明过的名称是模板的字段，不算局部变量定义
			// 初始化器中的「属性名 = 值」是这个对象的属性，不是模板的字段
			foreach (Match match in _assignmentRegex.Matches(withoutInitializers))
			{
				string name = match.Groups[1].Value;
				// using、parameter、context 也可能是变量名，因此不排除这三个关键字
				if (AScriptSymbols.IsKeyword(name) && !IsStatementKeyword(name)) continue;
				// 已经声明过的名字是局部变量，不是字段
				// （例如 var x = 1; 中的 x 不能当成字段，否则作用域之外也会出现在补全中）
				if (declaredNames.Contains(name)) continue;
				result.Add(new ScriptVariable(name, null, "字段赋值", false, ScriptVariableCategory.Field));
			}

			// 推断类型时忽略注释中的内容（注释中的代码不是脚本的一部分），
			// 字符串中的内容要保留（var name = "abc" 的类型是 string）
			return InferTypes(ScriptLexer.MaskComments(head), Deduplicate(result));
		}

		/// <summary>
		/// <para>单词是否是语句关键字（using、parameter、context）</para>
		/// <para>这三个关键字也可能是变量名</para>
		/// </summary>
		/// <param name="word">单词</param>
		private static bool IsStatementKeyword(string word)
		{
			return string.Equals(word, "using", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, "parameter", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, "context", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// <para>扫描脚本中带作用域的参数</para>
		/// <para>包括自定义方法的参数与 lambda 表达式的参数；</para>
		/// <para>参数只在参数列表与方法体（或表达式体）内部可见</para>
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		public static List<ScriptScopedParameter> ScanScopedParameters(string scriptText)
		{
			var result = new List<ScriptScopedParameter>();
			if (string.IsNullOrEmpty(scriptText)) return result;

			// 屏蔽字符串与注释后，各处的位置与原文一致（屏蔽只是替换成空格）
			string masked = ScriptLexer.MaskStringsAndComments(scriptText);
			masked = TemplateStatement.MaskStatements(masked);

			// 自定义方法的参数
			foreach (ScriptMethod method in ScriptMethodScanner.ScanText(masked))
			{
				if (method.ParametersStart < 0) continue;
				int scopeEnd = method.HasBody
					? method.BodyEnd
					: method.ParametersStart + method.ParametersLength;
				// 参数列表的原始内容（去掉首尾空白之后位置会发生变化，因此按位置取原文）
				string parameters = method.ParametersStart + method.ParametersLength <= masked.Length
					? masked.Substring(method.ParametersStart, method.ParametersLength)
					: method.Parameters;
				foreach (ParameterEntry entry in ParseParameterList(parameters, method.ParametersStart))
				{
					result.Add(new ScriptScopedParameter(entry.Name, entry.TypeName,
						entry.Start, entry.Length, method.ParametersStart, scopeEnd, false));
				}
			}

			// lambda 表达式的参数
			foreach (Match match in _lambdaRegex.Matches(masked))
			{
				Group group = match.Groups["list"].Success ? match.Groups["list"] : match.Groups["single"];
				int bodyStart = match.Index + match.Length;
				int bodyEnd = ScriptMethodScanner.FindBodyEnd(masked, bodyStart);
				if (bodyEnd < 0) continue;

				if (match.Groups["single"].Success)
				{
					string name = match.Groups["single"].Value;
					if (!_parameterNameRegex.IsMatch(name)) continue;
					result.Add(new ScriptScopedParameter(name, null,
						group.Index, group.Length, group.Index, bodyEnd, true));
					continue;
				}

				foreach (ParameterEntry entry in ParseParameterList(group.Value, group.Index))
				{
					result.Add(new ScriptScopedParameter(entry.Name, entry.TypeName,
						entry.Start, entry.Length, group.Index, bodyEnd, true));
				}
			}

			return result;
		}

		/// <summary>
		/// <para>参数列表中的一个参数</para>
		/// <para>记录参数名、类型名以及参数名在脚本内容中的位置</para>
		/// </summary>
		private sealed class ParameterEntry
		{
			public string Name { get; set; }
			public string TypeName { get; set; }
			public int Start { get; set; }
			public int Length { get; set; }
		}

		/// <summary>
		/// <para>某个 lambda 中参数的类型</para>
		/// <para>记录参数名、类型名以及参数名在脚本内容中的位置</para>
		/// </summary>
		private sealed class LambdaParameterType
		{
			public string Name { get; set; }
			public string TypeName { get; set; }
			public int Start { get; set; }

			/// <summary>作用域的起始位置（参数列表的起始位置）</summary>
			public int ScopeStart { get; set; }

			/// <summary>作用域的结束位置（表达式体的结束位置）</summary>
			public int ScopeEnd { get; set; }
		}

		/// <summary>
		/// <para>解析参数列表，记录每个参数的名字、类型与位置</para>
		/// <para>例如 int a, string b = "x" → a、b</para>
		/// </summary>
		/// <param name="list">参数列表的内容</param>
		/// <param name="listStart">参数列表在脚本内容中的起始位置</param>
		private static IEnumerable<ParameterEntry> ParseParameterList(string list, int listStart)
		{
			if (string.IsNullOrEmpty(list)) yield break;
			int offset = 0;
			foreach (string part in list.Split(','))
			{
				string parameter = part.Trim();
				if (parameter.Length > 0)
				{
					// 去掉默认值
					int equal = parameter.IndexOf('=');
					if (equal >= 0) parameter = parameter.Substring(0, equal).Trim();
					string[] words = parameter.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
					if (words.Length > 0)
					{
						string name = words[words.Length - 1].Replace("[]", string.Empty);
						if (_parameterNameRegex.IsMatch(name))
						{
							string typeName = words.Length >= 2 ? words[words.Length - 2] : null;
							if (typeName != null && _parameterModifiers.Contains(typeName)) typeName = null;

							// 参数名在参数列表中的位置
							int leading = part.Length - part.TrimStart().Length;
							int nameOffset = parameter.LastIndexOf(words[words.Length - 1], StringComparison.Ordinal);
							if (nameOffset < 0) nameOffset = 0;
							yield return new ParameterEntry
							{
								Name = name,
								TypeName = typeName,
								Start = listStart + offset + leading + nameOffset,
								Length = name.Length,
							};
						}
					}
				}
				offset += part.Length + 1;
			}
		}

		/// <summary>
		/// <para>解析方法的参数列表</para>
		/// <para>例如 int a, string b = "x" → a、b；参数的类型也会被解析出来</para>
		/// </summary>
		private static IEnumerable<ScriptVariable> ParseParameters(ScriptMethod method)
		{
			if (string.IsNullOrEmpty(method.Parameters)) yield break;
			foreach (string part in method.Parameters.Split(','))
			{
				string parameter = part.Trim();
				if (parameter.Length == 0) continue;
				// 去掉默认值
				int equal = parameter.IndexOf('=');
				if (equal >= 0) parameter = parameter.Substring(0, equal).Trim();
				string[] words = parameter.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				if (words.Length == 0) continue;
				string name = words[words.Length - 1].Replace("[]", string.Empty);
				if (!_parameterNameRegex.IsMatch(name)) continue;
				string typeName = words.Length >= 2 ? words[words.Length - 2] : null;
				if (typeName != null && _parameterModifiers.Contains(typeName)) typeName = null;
				yield return new ScriptVariable(name, typeName, "方法参数", false, ScriptVariableCategory.Local);
			}
		}

		/// <summary>
		/// <para>解析 lambda 表达式的参数</para>
		/// <para>例如 x =&gt; x + 1、(x, y) =&gt; x + y；参数同样按局部变量处理</para>
		/// <para>参数只在表达式体内部可见，因此按光标的位置过滤</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="caret">光标位置（脚本内容内的偏移）</param>
		private static IEnumerable<ScriptVariable> ParseLambdaParameters(string text, int caret)
		{
			foreach (Match match in _lambdaRegex.Matches(text))
			{
				int bodyStart = match.Index + match.Length;
				int bodyEnd = ScriptMethodScanner.FindBodyEnd(text, bodyStart);
				if (bodyEnd < 0) continue;
				// 光标不在表达式体内部时，参数不可见
				if (caret < bodyStart || caret > bodyEnd) continue;

				if (match.Groups["single"].Success)
				{
					string name = match.Groups["single"].Value;
					if (!_parameterNameRegex.IsMatch(name)) continue;
					yield return new ScriptVariable(name, null, "lambda 参数", false, ScriptVariableCategory.Local);
					continue;
				}

				string list = match.Groups["list"].Value;
				if (string.IsNullOrEmpty(list)) continue;
				foreach (string part in list.Split(','))
				{
					string parameter = part.Trim();
					if (parameter.Length == 0) continue;
					string[] words = parameter.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
					if (words.Length == 0) continue;
					string name = words[words.Length - 1].Replace("[]", string.Empty);
					if (!_parameterNameRegex.IsMatch(name)) continue;
					string typeName = words.Length >= 2 ? words[words.Length - 2] : null;
					if (typeName != null && _parameterModifiers.Contains(typeName)) typeName = null;
					yield return new ScriptVariable(name, typeName, "lambda 参数", false, ScriptVariableCategory.Local);
				}
			}
		}

		/// <summary>
		/// <para>把方法与 lambda 的参数列表替换成空格</para>
		/// <para>参数不是全局可见的变量：例如 int Add(int a) 中的 a 只是方法的参数，</para>
		/// <para>不能出现在整个脚本的变量列表中</para>
		/// </summary>
		/// <param name="masked">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="methods">脚本中定义的方法</param>
		private static string MaskParameterLists(string masked, List<ScriptMethod> methods)
		{
			var chars = masked.ToCharArray();
			if (methods != null)
			{
				foreach (ScriptMethod method in methods)
				{
					if (method.ParametersStart < 0) continue;
					MaskRange(chars, method.ParametersStart, method.ParametersStart + method.ParametersLength);
				}
			}
			foreach (Match match in _lambdaRegex.Matches(masked))
			{
				Group group = match.Groups["list"].Success ? match.Groups["list"] : match.Groups["single"];
				MaskRange(chars, group.Index, group.Index + group.Length);
			}
			return new string(chars);
		}

		/// <summary>
		/// 把一段内容替换成空格（换行符保留）
		/// </summary>
		private static void MaskRange(char[] chars, int start, int end)
		{
			for (int i = Math.Max(0, start); i < Math.Min(chars.Length, end); i++)
			{
				if (chars[i] == '\r' || chars[i] == '\n') continue;
				chars[i] = ' ';
			}
		}

		/// <summary>
		/// <para>参数前面的修饰符</para>
		/// </summary>
		private static readonly HashSet<string> _parameterModifiers = new HashSet<string>(StringComparer.Ordinal)
		{
			"ref", "out", "in", "params", "this",
		};

		/// <summary>
		/// 合法的标识符名
		/// </summary>
		private static readonly Regex _parameterNameRegex = new Regex(
			@"^[A-Za-z_]\w*$", RegexOptions.Compiled);

		/// <summary>
		/// <para>下标表达式：orders[0]、orders[i]</para>
		/// </summary>
		private static readonly Regex _indexerRegex = new Regex(
			@"^([A-Za-z_]\w*)\s*\[[^\]]*\]$",
			RegexOptions.Compiled);

		/// <summary>
		/// <para>根据赋值语句推断变量的类型</para>
		/// <para>例如 var total = 0; 推断为 int，var name = "abc"; 推断为 string</para>
		/// </summary>
		private static List<ScriptVariable> InferTypes(string text, List<ScriptVariable> variables)
		{
			if (variables.Count == 0 || string.IsNullOrEmpty(text)) return variables;

			var inferred = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (Match match in _inferRegex.Matches(text))
			{
				string name = match.Groups[1].Value;
				string value = match.Groups[2].Value.Trim();
				string type = InferType(value);
				if (type == null) type = InferIndexerType(value, variables);
				if (type == null) continue;
				if (!inferred.ContainsKey(name)) inferred[name] = type;
			}
			if (inferred.Count == 0) return variables;

			for (int i = 0; i < variables.Count; i++)
			{
				ScriptVariable variable = variables[i];
				if (variable.TypeName != null) continue;
				string type;
				if (!inferred.TryGetValue(variable.Name, out type)) continue;
				variables[i] = new ScriptVariable(variable.Name, type, variable.Description, variable.IsStatement, variable.Category);
			}
			return variables;
		}

		/// <summary>
		/// <para>根据表达式的类型推断变量的类型</para>
		/// <para>例如 var age = a.Age;（a 是匿名对象）、var year = a.Year;（a 是 DateTime）、</para>
		/// <para>var result = mul(1, 2);（mul 是脚本中定义的方法）</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="variables">可见的变量（会被就地更新）</param>
		private static void InferExpressionTypes(TemplateDocument document, TemplateRegion region,
			string scriptText, List<ScriptVariable> variables)
		{
			if (document == null || string.IsNullOrEmpty(scriptText) || variables == null || variables.Count == 0)
			{
				return;
			}

			string masked = ScriptLexer.MaskStringsAndComments(scriptText);
			// 初始化器中的「属性名 = 值」不是变量声明
			masked = TemplateObjectInitializer.MaskInitializers(masked);
			List<ScriptMethod> methods = ScriptMethodScanner.ScanText(masked);

			foreach (Match match in _inferRegex.Matches(masked))
			{
				string name = match.Groups[1].Value;
				// 值取原文：屏蔽之后字符串的内容就没有了
				string value = GetAssignedValue(scriptText, masked, match.Groups[2].Index, out int valueOffset);
				if (value.Length == 0) continue;
				// 变量的类型已经推断出来了
				if (!string.IsNullOrEmpty(FindVariableType(variables, name))) continue;

				// LINQ 查询表达式：结果类型是 IEnumerable<元素类型>
				if (LinqQueryType.IsQuery(value))
				{
					// 查询表达式可以跨行书写：值取到语句结束为止
					string query = GetStatementValue(scriptText, masked, match.Groups[2].Index, out int queryOffset);
					LinqQueryTypeInfo info = LinqQueryType.Analyze(document, region, variables, query, queryOffset);
					if (!string.IsNullOrEmpty(info.TypeName))
					{
						SetVariableType(variables, name, info.TypeName);
						SetVariableDescription(variables, name, info.ElementDescription);
					}
					continue;
				}

				// 方法调用：泛型方法的类型参数按实参推断
				// （例如 list.Select(a => new { Age = a }) 的结果是 IEnumerable<'a>）
				ScriptCallType call = InferCallType(document, region, scriptText, variables, value, valueOffset);
				if (call != null)
				{
					if (!string.IsNullOrEmpty(call.TypeName))
					{
						SetVariableType(variables, name, call.TypeName);
						SetVariableDescription(variables, name, call.ElementDescription);
					}
					continue;
				}

				string type = ResolveExpressionType(document, region, scriptText, methods, variables,
					value, match.Groups[2].Index);
				if (string.IsNullOrEmpty(type)) continue;
				SetVariableType(variables, name, type);
			}
		}

		/// <summary>
		/// <para>推断方法调用的结果类型</para>
		/// <para>只处理「变量.方法(参数)」这种写法，</para>
		/// <para>泛型方法的类型参数按实参推断（例如 Select 的 TResult 是 lambda 的返回值）</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="value">表达式的文本</param>
		/// <param name="valueOffset">表达式在脚本内容中的起始位置</param>
		private static ScriptCallType InferCallType(TemplateDocument document, TemplateRegion region,
			string scriptText, List<ScriptVariable> variables, string value, int valueOffset)
		{
			if (string.IsNullOrEmpty(value)) return null;

			// 调用：接收者.方法(参数)
			int paren = value.IndexOf('(');
			if (paren <= 0 || !value.EndsWith(")")) return null;
			string call = value.Substring(0, paren).Trim();
			int dot = call.LastIndexOf('.');
			if (dot <= 0) return null;
			string receiver = call.Substring(0, dot).Trim();
			string methodName = call.Substring(dot + 1).Trim();
			if (!IsSimpleIdentifier(receiver) || !IsSimpleIdentifier(methodName)) return null;

			string sourceTypeName = FindVariableType(variables, receiver);
			if (string.IsNullOrEmpty(sourceTypeName)) return null;
			Type sourceType = ScriptTypeResolver.Resolve(sourceTypeName);
			if (sourceType == null) return null;

			var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
			System.Reflection.MethodInfo method = FindExtensionMethod(sourceType, methodName, namespaces);
			if (method == null) return null;

			string argumentsText = value.Substring(paren + 1, value.Length - paren - 2);
			int argumentsStart = valueOffset + paren + 1;
			// 接收者元素的说明（不同查询中的匿名类型都叫 'a，说明只能按接收者的变量取）
			string sourceDescription = null;
			foreach (ScriptVariable variable in variables)
			{
				if (!string.Equals(variable.Name, receiver, StringComparison.Ordinal)) continue;
				sourceDescription = variable.TypeDescription;
				break;
			}
			return ScriptCallInference.Infer(document, region, variables, scriptText, sourceTypeName,
				method, argumentsText, argumentsStart, sourceDescription);
		}

		/// <summary>
		/// <para>查找指定名字的扩展方法</para>
		/// <para>返回方法的定义：泛型参数还没有闭合，推断类型参数时需要它</para>
		/// </summary>
		/// <param name="sourceType">接收者的类型</param>
		/// <param name="methodName">方法名</param>
		/// <param name="namespaces">可见的命名空间</param>
		private static System.Reflection.MethodInfo FindExtensionMethod(Type sourceType, string methodName,
			List<string> namespaces)
		{
			if (namespaces == null || namespaces.Count == 0) return null;
			// 与目标类型最匹配的方法优先（当前类型 → 当前实现的接口 → 父类型 → 父接口）
			return ScriptTypeResolver.FindExtensionMethod(
				ScriptTypeResolver.GetApplicableExtensionMethodDefinitions(sourceType, namespaces),
				methodName, sourceType);
		}

		/// <summary>
		/// <para>取赋值语句中赋给变量的值</para>
		/// <para>值取自原文：屏蔽字符串之后字面量的内容就没有了</para>
		/// </summary>
		/// <param name="text">脚本原文</param>
		/// <param name="masked">屏蔽字符串与初始化器之后的文本</param>
		/// <param name="valueStart">值在屏蔽后的文本中的起始位置</param>
		private static string GetAssignedValue(string text, string masked, int valueStart)
		{
			return GetAssignedValue(text, masked, valueStart, out int valueOffset);
		}

		/// <summary>
		/// <para>取赋值语句中赋给变量的值</para>
		/// <para>值取自原文：屏蔽字符串之后字面量的内容就没有了</para>
		/// </summary>
		/// <param name="text">脚本原文</param>
		/// <param name="masked">屏蔽字符串与初始化器之后的文本</param>
		/// <param name="valueStart">值在屏蔽后的文本中的起始位置</param>
		/// <param name="valueOffset">值在原文中的起始位置</param>
		private static string GetAssignedValue(string text, string masked, int valueStart, out int valueOffset)
		{
			valueOffset = -1;
			int start = GetValueStart(text, masked, valueStart);
			if (start < 0) return null;

			// 值到分号（或换行）为止
			int end = start;
			while (end < text.Length && text[end] != ';' && text[end] != '\r' && text[end] != '\n') end++;
			string value = text.Substring(start, end - start);
			int lead = 0;
			while (lead < value.Length && char.IsWhiteSpace(value[lead])) lead++;
			valueOffset = start + lead;
			return value.Trim();
		}

		/// <summary>
		/// <para>取赋值语句中赋给变量的值（取到语句结束为止）</para>
		/// <para>查询表达式可以跨行书写，因此值要取到分号为止</para>
		/// </summary>
		/// <param name="text">脚本原文</param>
		/// <param name="masked">屏蔽字符串与初始化器之后的文本</param>
		/// <param name="valueStart">值在屏蔽后的文本中的起始位置</param>
		private static string GetStatementValue(string text, string masked, int valueStart)
		{
			return GetStatementValue(text, masked, valueStart, out int start);
		}

		/// <summary>
		/// <para>取语句的值（到语句结束为止）</para>
		/// </summary>
		/// <param name="text">脚本原文</param>
		/// <param name="masked">屏蔽字符串与初始化器之后的文本</param>
		/// <param name="valueStart">值在屏蔽后的文本中的起始位置</param>
		/// <param name="start">语句内容在脚本原文中的起始位置</param>
		private static string GetStatementValue(string text, string masked, int valueStart, out int start)
		{
			start = GetValueStart(text, masked, valueStart);
			if (start < 0) return null;
			int end = FindStatementEnd(text, start);
			// 去掉两头的空白，起始位置跟着移动
			while (start < end && char.IsWhiteSpace(text[start])) start++;
			while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
			return text.Substring(start, end - start);
		}

		/// <summary>
		/// <para>取赋值号之后的位置</para>
		/// <para>没有赋值号时返回 -1</para>
		/// </summary>
		/// <param name="text">脚本原文</param>
		/// <param name="masked">屏蔽字符串与初始化器之后的文本</param>
		/// <param name="valueStart">值在屏蔽后的文本中的起始位置</param>
		private static int GetValueStart(string text, string masked, int valueStart)
		{
			if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(masked)) return -1;
			int i = valueStart - 1;
			while (i >= 0 && char.IsWhiteSpace(masked[i])) i--;
			if (i < 0 || masked[i] != '=') return -1;
			return i + 1;
		}

		/// <summary>
		/// <para>取语句结束的位置（分号的位置；没有分号时是文本末尾）</para>
		/// <para>字符串与注释中的分号不算，小括号与大括号中的分号也不算</para>
		/// </summary>
		/// <param name="text">脚本原文</param>
		/// <param name="start">语句内容的起始位置</param>
		private static int FindStatementEnd(string text, int start)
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
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
				{
					while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
				{
					i += 2;
					while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) i++;
					i = Math.Min(text.Length - 1, i + 1);
					continue;
				}
				if (c == '(' || c == '[' || c == '{') { depth++; continue; }
				if (c == ')' || c == ']' || c == '}')
				{
					if (depth > 0) depth--;
					continue;
				}
				if (c == ';' && depth == 0) return i;
			}
			return text.Length;
		}

		/// <summary>
		/// <para>跳过字符串字面量，返回结束后的位置</para>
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
		/// <para>取表达式的类型</para>
		/// <para>支持：脚本中定义方法的调用、匿名对象的属性、已知类型的成员</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="methods">脚本中定义的方法</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="value">表达式的文本</param>
		/// <param name="limit">表达式在脚本中的位置（之前的内容才可见）</param>
		private static string ResolveExpressionType(TemplateDocument document, TemplateRegion region,
			string scriptText, List<ScriptMethod> methods, List<ScriptVariable> variables,
			string value, int limit)
		{
			string text = value.Trim();
			if (text.Length == 0) return null;
			// 匿名对象没有类型名，new 开头的表达式不在这里处理
			if (text.StartsWith("new ") || text == "new") return null;

			// 方法调用：脚本中定义的方法（int mul(int a, int b) => ...）
			int paren = text.IndexOf('(');
			if (paren > 0 && text.EndsWith(")"))
			{
				string methodName = text.Substring(0, paren).Trim();
				if (IsSimpleIdentifier(methodName) && methods != null)
				{
					foreach (ScriptMethod method in methods)
					{
						if (!string.Equals(method.Name, methodName, StringComparison.Ordinal)) continue;
						if (!string.IsNullOrEmpty(method.ReturnType)) return method.ReturnType;
					}
				}
			}

			// 成员访问：匿名对象的属性（a.Age）、已知类型的成员（a.Year）
			int dot = text.LastIndexOf('.');
			if (dot > 0)
			{
				string baseName = text.Substring(0, dot).Trim();
				string memberName = text.Substring(dot + 1).Trim();

				// 字面量的成员："abc".Length → int、10.ToString() → string
				Type literalType = ScriptTypeResolver.GetLiteralClrType(baseName);
				if (literalType != null && IsSimpleIdentifier(memberName))
				{
					foreach (var member in ScriptTypeResolver.GetInstanceMembers(literalType))
					{
						if (!string.Equals(member.Name, memberName, StringComparison.Ordinal)) continue;
						string typeName = ScriptTypeResolver.GetWrittenTypeName(member.Type);
						if (!string.IsNullOrEmpty(typeName)) return typeName;
					}
				}

				if (IsSimpleIdentifier(baseName) && IsSimpleIdentifier(memberName))
				{
					TemplateAnonymousType.Declaration declaration =
						TemplateAnonymousType.Find(scriptText, limit, baseName);
					if (declaration != null)
					{
						TemplateAnonymousType.Property property = declaration.Find(memberName);
						if (property != null)
						{
							string typeName = TemplateAnonymousType.GetPropertyTypeName(document, region,
								variables, property);
							if (!string.IsNullOrEmpty(typeName)) return typeName;
						}
					}
				}
			}

			// 已知类型的成员：例如 a.Year（a 的类型是 DateTime）
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, variables, text, null);
			if (reference == null) return null;
			// 类型名以脚本中书写的为准（例如 List<'a>：元素是匿名类型）
			if (!string.IsNullOrEmpty(reference.TypeName)) return reference.TypeName;
			if (reference.ClrType != null) return ScriptTypeResolver.GetWrittenTypeName(reference.ClrType);
			return null;
		}

		/// <summary>
		/// 是否是简单的标识符（例如 Age）
		/// </summary>
		private static bool IsSimpleIdentifier(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			if (!char.IsLetter(text[0]) && text[0] != '_') return false;
			foreach (char c in text)
			{
				if (!IsIdentifierChar(c)) return false;
			}
			return true;
		}

		/// <summary>
		/// 根据字面量推断类型
		/// </summary>
		private static string InferType(string value)
		{
			if (string.IsNullOrEmpty(value)) return null;
			if (value == "true" || value == "false") return "bool";
			if (value == "null") return "object";
			// 字符串：整个值就是一个字符串字面量
			// （"abc".Length 是成员访问，不是字符串）
			if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"') return "string";
			// 单引号与双引号一样表示字符串（AScript 中没有字符字面量）
			if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'') return "string";
			if (value.StartsWith("new "))
			{
				int start = 4;
				int end = start;
				while (end < value.Length && (char.IsLetterOrDigit(value[end]) || value[end] == '_' || value[end] == '.')) end++;
				if (end == start) return null;
				// 泛型参数也属于类型名的一部分（例如 new List<string>()）
				if (end < value.Length && value[end] == '<')
				{
					int depth = 0;
					int genericEnd = end;
					while (genericEnd < value.Length)
					{
						char c = value[genericEnd];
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
					if (depth == 0) end = genericEnd;
				}
				return value.Substring(start, end - start);
			}
			// 数值字面量：5、5m、1.5、1.5f、2L、3d
			// 成员访问（例如 a.Am）不是数值，不能按后缀推断成 decimal
			string literalType = InferNumericLiteralType(value);
			if (literalType != null) return literalType;

			// 静态成员：var now = DateTime.Now; 推断为 DateTime
			string staticMember = GetStaticMemberType(value);
			if (staticMember != null) return staticMember;
			return null;
		}

		/// <summary>
		/// <para>推断数值字面量的类型</para>
		/// <para>只有数值字面量才有 m、f、d、l 这样的后缀，</para>
		/// <para>成员访问（例如 a.Am）不是数值，不能推断成 decimal</para>
		/// </summary>
		/// <param name="value">赋给变量的值</param>
		/// <returns>不是数值字面量时返回 null</returns>
		private static string InferNumericLiteralType(string value)
		{
			if (string.IsNullOrEmpty(value)) return null;

			// 十六进制：0x1F、0x1FL
			if (value.Length > 2 && value[0] == '0' && (value[1] == 'x' || value[1] == 'X'))
			{
				int i = 2;
				while (i < value.Length && Uri.IsHexDigit(value[i])) i++;
				if (i == 2) return null;
				if (i == value.Length) return "int";
				if (i == value.Length - 1 && (value[i] == 'l' || value[i] == 'L')) return "long";
				return null;
			}

			int index = 0;
			if (value[index] == '-' || value[index] == '+') index++;
			int digits = 0;
			while (index < value.Length && char.IsDigit(value[index]))
			{
				index++;
				digits++;
			}
			bool hasPoint = false;
			if (index < value.Length && value[index] == '.')
			{
				hasPoint = true;
				index++;
				while (index < value.Length && char.IsDigit(value[index]))
				{
					index++;
					digits++;
				}
			}
			if (digits == 0) return null;

			// 指数：1e5、1.5E-3
			if (index < value.Length && (value[index] == 'e' || value[index] == 'E'))
			{
				int exp = index + 1;
				if (exp < value.Length && (value[exp] == '-' || value[exp] == '+')) exp++;
				int expDigits = 0;
				while (exp < value.Length && char.IsDigit(value[exp]))
				{
					exp++;
					expDigits++;
				}
				if (expDigits == 0) return null;
				index = exp;
				if (index == value.Length) return "double";
			}

			if (index == value.Length) return hasPoint ? "double" : "int";
			// 后面还有别的字符：不是数值字面量
			if (index != value.Length - 1) return null;

			switch (value[index])
			{
				case 'm':
				case 'M':
					return "decimal";
				case 'f':
				case 'F':
					return "float";
				case 'd':
				case 'D':
					return "double";
				case 'l':
				case 'L':
					return "long";
			}
			return null;
		}

		/// <summary>
		/// <para>根据下标表达式推断类型</para>
		/// <para>例如 var order = orders[i]; 得到集合的元素类型</para>
		/// </summary>
		private static string InferIndexerType(string value, List<ScriptVariable> variables)
		{
			if (string.IsNullOrEmpty(value) || variables == null) return null;
			Match match = _indexerRegex.Match(value);
			if (!match.Success) return null;

			string collectionType = FindVariableType(variables, match.Groups[1].Value);
			if (string.IsNullOrEmpty(collectionType)) return null;
			return ScriptTypeResolver.GetElementTypeName(collectionType);
		}

		/// <summary>
		/// <para>取静态成员所属的类型</para>
		/// <para>例如 DateTime.Now 得到 DateTime（前提是 DateTime 是一个已知的类型名）</para>
		/// </summary>
		private static string GetStaticMemberType(string value)
		{
			int dot = value.IndexOf('.');
			if (dot <= 0 || dot >= value.Length - 1) return null;
			string typeName = value.Substring(0, dot);
			// 只认类型名（首字母大写），避免把 a.b 这样的成员访问当成类型
			if (!char.IsUpper(typeName[0])) return null;
			if (!IsTypeName(typeName)) return null;
			return typeName;
		}

		/// <summary>
		/// 是否是已知的类型名
		/// </summary>
		private static bool IsTypeName(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			if (AScriptSymbols.IsType(name)) return true;
			if (TemplateProjectInfo.GetTypeFullName(name) != null) return true;
			return ScriptTypeResolver.IsKnownTypeName(name);
		}

		private static List<ScriptVariable> Deduplicate(List<ScriptVariable> items)
		{
			var seen = new Dictionary<string, ScriptVariable>(StringComparer.Ordinal);
			var ordered = new List<ScriptVariable>();
			foreach (var item in items)
			{
				ScriptVariable exist;
				if (seen.TryGetValue(item.Name, out exist))
				{
					// 已存在且新的一条没有类型信息，保留信息更完整的一条
					if (exist.TypeName == null && item.TypeName != null)
					{
						seen[item.Name] = item;
					}
					continue;
				}
				seen[item.Name] = item;
				ordered.Add(item);
			}
			return ordered;
		}
	}
}
