using System;
using System.Collections.Generic;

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

				case TemplateRegionType.Directive:
					if (IsOnDirectiveName(document, region, position, out int directiveStart, out int directiveLength))
					{
						return new TemplateHoverInfo(GetDirectiveDescription(document, region), directiveStart, directiveLength);
					}
					break;
			}

			// 脚本内容：变量、内置对象、类型、关键字（模板的普通文本中不提供）
			if (region.Type == TemplateRegionType.Text)
			{
				return null;
			}
			// 注释中不提供悬停提示
			if (TemplateScript.IsInComment(document, region, position))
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
		/// 判断位置是否在指令名上（例如 @using 中的 using）
		/// </summary>
		private static bool IsOnDirectiveName(TemplateDocument document, TemplateRegion region, int position,
			out int start, out int length)
		{
			string content = document.GetScriptText(region);
			int nameLength = 0;
			while (nameLength < content.Length && !char.IsWhiteSpace(content[nameLength]) && content[nameLength] != ';')
			{
				nameLength++;
			}
			start = region.Start + 1;
			length = nameLength;
			return position >= start && position < start + length;
		}

		private static string GetDirectiveDescription(TemplateDocument document, TemplateRegion region)
		{
			string content = document.GetScriptText(region);
			if (content.StartsWith("using", StringComparison.Ordinal))
			{
				return "using 引入命名空间，例如：using System.Text;";
			}
			if (content.StartsWith("parameter", StringComparison.Ordinal))
			{
				return "parameter 声明模板参数，例如：parameter name string;";
			}
			if (content.StartsWith("context", StringComparison.Ordinal))
			{
				return "context 声明上下文变量，例如：context name string defaultValue;";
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
			// 变量优先于类型：变量名可能与类型名相似（例如变量 list 与类型 List），
			// 此时提示的应该是变量而不是类型
			// 悬停时扫描整个脚本区域，变量在光标之后声明也能提示；
			// 之前的脚本块中声明的变量同样可以提示
			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength);
			foreach (var variable in variables)
			{
				if (!string.Equals(variable.Name, word, StringComparison.Ordinal)) continue;
				return variable.DisplayText;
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
					// 说明为空时不提供智能提示
					if (string.IsNullOrEmpty(symbol.Description)) return null;
					return "(关键字) " + symbol.Description;
				}
			}
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (string.Equals(symbol.Name, word, StringComparison.Ordinal))
				{
					string description = GetTypeDescription(document, region, wordStart, word);
					return description == null ? null : "(类型) " + description;
				}
			}

			// 其他类型（当前项目中的类型、程序集中的类型等）
			string typeDescription = GetTypeDescription(document, region, wordStart, word);
			if (!string.IsNullOrEmpty(typeDescription))
			{
				return "(类型) " + typeDescription;
			}

			// 命名空间
			if (TemplateProjectInfo.IsNamespacePrefix(word))
			{
				return "(命名空间) " + word;
			}
			return null;
		}

		/// <summary>
		/// <para>获取类型的说明</para>
		/// <para>优先使用内置符号表中的说明（例如 DateTime → System.DateTime），</para>
		/// <para>没有说明时把类型解析成 CLR 类型，给出完整的类型名称（例如 List&lt;Order&gt;）</para>
		/// </summary>
		private static string GetTypeDescription(TemplateDocument document, TemplateRegion region, int wordStart, string word)
		{
			// 内置符号表中的说明
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (!string.Equals(symbol.Name, word, StringComparison.Ordinal)) continue;
				if (!string.IsNullOrEmpty(symbol.Description)) return symbol.Description;
			}

			// 脚本中书写的类型表达式，例如 List<Order>、System.Text.StringBuilder
			string expression = GetTypeExpression(document.Text, wordStart, region.ContentStart);
			Type type = ScriptTypeResolver.Resolve(expression);
			if (type == null && !string.Equals(expression, word, StringComparison.Ordinal))
			{
				// 带限定符或泛型参数时解析不出来，退回到只有类型名的写法
				expression = word;
				type = ScriptTypeResolver.Resolve(expression);
			}
			if (type != null)
			{
				string display = ScriptTypeResolver.GetTypeDisplayName(type, expression);
				string summary = TemplateProjectInfo.GetTypeSummary(type);
				if (!string.IsNullOrEmpty(summary)) return display + "\n" + summary;
				return display;
			}

			// 当前项目中的类型（源文件中扫描到的）
			string fullName = TemplateProjectInfo.GetTypeFullName(word);
			if (!string.IsNullOrEmpty(fullName)) return fullName;
			return null;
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
		/// <para>获取带限定符的成员（变量或类型的成员）的说明</para>
		/// <para>例如 sb.Append 中的 Append、DateTime.Now 中的 Now</para>
		/// </summary>
		private static string GetMemberDescription(TemplateDocument document, TemplateRegion region, int wordStart, string word)
		{
			string expression = GetQualifierExpression(document.Text, wordStart, region.ContentStart);
			if (string.IsNullOrEmpty(expression)) return null;

			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength);

			// 简单的限定符：变量或类型
			if (expression.IndexOf('(') < 0 && expression.IndexOf('.') < 0)
			{
				// 变量：实例成员
				foreach (var variable in variables)
				{
					if (!string.Equals(variable.Name, expression, StringComparison.Ordinal)) continue;

					Type type = ScriptTypeResolver.Resolve(variable.TypeName);
					if (type != null)
					{
						string description = FindMemberDescription(ScriptTypeResolver.GetInstanceMembers(type), word);
						if (!string.IsNullOrEmpty(description)) return description;

						// 扩展方法（例如 ToList、OrderByDescending）
						description = FindExtensionMethodDescription(document, type, word, ScriptTypeResolver.GetElementTypeName(variable.TypeName));
						if (!string.IsNullOrEmpty(description)) return description;
					}

					// 项目自身的类型：程序集在 VS 中无法加载时，成员信息来自源代码
					return FindSourceMemberDescription(variable.TypeName, word);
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
			Type wholeType = ScriptTypeResolver.Resolve(expression);
			if (wholeType != null)
			{
				return FindMemberDescription(ScriptTypeResolver.GetStaticMembers(wholeType), word);
			}

			ChainType chainType = ResolveChainType(document, variables, expression);
			if (chainType == null) return null;

			if (chainType.ClrType != null)
			{
				string chainDescription = FindMemberDescription(ScriptTypeResolver.GetInstanceMembers(chainType.ClrType), word);
				if (!string.IsNullOrEmpty(chainDescription)) return chainDescription;
				chainDescription = FindExtensionMethodDescription(document, chainType.ClrType, word, chainType.ElementTypeName);
				if (!string.IsNullOrEmpty(chainDescription)) return chainDescription;
			}
			if (!string.IsNullOrEmpty(chainType.TypeName))
			{
				return FindSourceMemberDescription(chainType.TypeName, word);
			}
			return null;
		}

		/// <summary>
		/// 表达式链的类型
		/// </summary>
		private sealed class ChainType
		{
			/// <summary>CLR 类型（程序集中的类型）</summary>
			public Type ClrType { get; set; }
			/// <summary>脚本中书写的类型名（项目自身的类型没有 CLR 类型）</summary>
			public string TypeName { get; set; }
			/// <summary>脚本中书写的元素类型名（例如 List&lt;Order&gt; 中的 Order）</summary>
			public string ElementTypeName { get; set; }
		}

		/// <summary>
		/// <para>取限定符表达式的类型</para>
		/// <para>例如 orders.OrderByDescending(a =&gt; a.Created) 得到 OrderByDescending 的返回类型</para>
		/// </summary>
		private static ChainType ResolveChainType(TemplateDocument document, List<ScriptVariable> variables, string expression)
		{
			if (string.IsNullOrEmpty(expression)) return null;
			int i = 0;
			while (i < expression.Length && char.IsWhiteSpace(expression[i])) i++;
			int start = i;
			while (i < expression.Length && IsIdentifierChar(expression[i])) i++;
			string baseName = expression.Substring(start, i - start);
			if (baseName.Length == 0) return null;

			ChainType current = null;
			bool staticAccess = false;
			foreach (ScriptVariable variable in variables)
			{
				if (!string.Equals(variable.Name, baseName, StringComparison.Ordinal)) continue;
				current = new ChainType
				{
					ClrType = ScriptTypeResolver.Resolve(variable.TypeName),
					TypeName = variable.TypeName,
					ElementTypeName = ScriptTypeResolver.GetElementTypeName(variable.TypeName),
				};
				break;
			}
			if (current == null)
			{
				// 起始是类型名（静态成员访问）
				Type baseType = ScriptTypeResolver.Resolve(baseName);
				if (baseType == null) return null;
				current = new ChainType { ClrType = baseType, TypeName = baseType.Name };
				staticAccess = true;
			}

			while (i < expression.Length)
			{
				while (i < expression.Length && char.IsWhiteSpace(expression[i])) i++;
				if (i >= expression.Length || expression[i] != '.') break;
				i++;
				while (i < expression.Length && char.IsWhiteSpace(expression[i])) i++;
				int memberStart = i;
				while (i < expression.Length && IsIdentifierChar(expression[i])) i++;
				string memberName = expression.Substring(memberStart, i - memberStart);
				if (memberName.Length == 0) return null;

				// 跳过调用参数
				while (i < expression.Length && char.IsWhiteSpace(expression[i])) i++;
				bool isCall = i < expression.Length && expression[i] == '(';
				if (isCall)
				{
					int depth = 0;
					while (i < expression.Length)
					{
						if (expression[i] == '(') depth++;
						else if (expression[i] == ')')
						{
							depth--;
							if (depth == 0)
							{
								i++;
								break;
							}
						}
						i++;
					}
				}

				current = ResolveMemberType(document, current, memberName, staticAccess);
				if (current == null) return null;
				staticAccess = false;
			}
			return current;
		}

		/// <summary>
		/// 取成员的类型（方法的返回类型、属性的类型）
		/// </summary>
		private static ChainType ResolveMemberType(TemplateDocument document, ChainType owner, string memberName, bool staticAccess)
		{
			if (owner == null) return null;

			if (owner.ClrType != null)
			{
				var members = staticAccess
					? ScriptTypeResolver.GetStaticMembers(owner.ClrType)
					: ScriptTypeResolver.GetInstanceMembers(owner.ClrType);
				foreach (MemberInfoEntry member in members)
				{
					if (!string.Equals(member.Name, memberName, StringComparison.Ordinal)) continue;
					return new ChainType { ClrType = member.Type, TypeName = member.Type == null ? null : member.Type.Name };
				}

				// 扩展方法的返回类型
				var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
				foreach (MemberInfoEntry member in ScriptTypeResolver.GetExtensionMethods(owner.ClrType, namespaces, owner.ElementTypeName))
				{
					if (!string.Equals(member.Name, memberName, StringComparison.Ordinal)) continue;
					return new ChainType
					{
						ClrType = member.Type,
						TypeName = member.Type == null ? null : member.Type.Name,
						ElementTypeName = owner.ElementTypeName,
					};
				}
				return null;
			}

			// 项目自身的类型：成员信息来自源代码
			var sourceMembers = TemplateProjectInfo.GetSourceMembers(owner.TypeName);
			foreach (SourceMemberInfo member in sourceMembers)
			{
				if (!string.Equals(member.Name, memberName, StringComparison.Ordinal)) continue;
				return new ChainType
				{
					ClrType = ScriptTypeResolver.Resolve(member.TypeName),
					TypeName = member.TypeName,
				};
			}
			return null;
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

			int end = i;
			int depth = 0;
			while (i >= limit)
			{
				char c = text[i];
				if (c == ')' || c == ']')
				{
					depth++;
					i--;
					continue;
				}
				if (c == '(' || c == '[')
				{
					if (depth == 0) break;
					depth--;
					i--;
					continue;
				}
				// 括号之外的表达式只能由标识符、点号组成
				if (depth == 0 && !IsIdentifierChar(c) && c != '.') break;
				i--;
			}
			int start = i + 1;
			string expression = text.Substring(start, end - start).Trim();
			return expression.Length == 0 ? null : expression;
		}

		/// <summary>
		/// <para>在扩展方法中查找指定名称的成员</para>
		/// <para>扩展方法定义在模板可见的命名空间中（例如 System.Linq）</para>
		/// </summary>
		private static string FindExtensionMethodDescription(TemplateDocument document, Type targetType, string word, string elementTypeName)
		{
			var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
			if (namespaces.Count == 0) return null;
			foreach (var member in ScriptTypeResolver.GetExtensionMethods(targetType, namespaces, elementTypeName))
			{
				if (!string.Equals(member.Name, word, StringComparison.Ordinal)) continue;
				return "(扩展方法) " + member.Description;
			}
			return null;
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
				return "(" + member.Kind + ") " + member.DisplayText;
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
				if (!string.IsNullOrEmpty(member.Summary))
				{
					return kind + member.Description + "\n" + member.Summary;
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
