using System;
using System.Collections.Generic;
using System.Text;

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
		/// <para>匿名类型的名字</para>
		/// <para>与 C# 一样，匿名类型的名字是固定的（不随变量名变化），写作 'a</para>
		/// </summary>
		public const string TypeName = "'a";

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
			/// <para>属性名在脚本内容中的位置</para>
			/// <para>两种写法都有位置：「属性名 = 值」是属性名的位置，</para>
			/// <para>成员访问的写法（new { o.OrderNo }）是表达式最后一段的位置</para>
			/// </summary>
			public int NameStart { get; set; } = -1;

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

			/// <summary>
			/// <para>new 的位置（脚本内容中的偏移）</para>
			/// <para>用来区分脚本中的多个匿名对象</para>
			/// </summary>
			public int NewStart { get; set; } = -1;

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
		/// <para>解析匿名对象表达式（new { ... }）</para>
		/// <para>不需要变量名（例如 select new { Age = a } 中的匿名类型）</para>
		/// </summary>
		/// <param name="script">脚本文本</param>
		/// <param name="newStart">new 的位置</param>
		/// <returns>不是匿名对象时返回 null</returns>
		public static Declaration ParseExpression(string script, int newStart)
		{
			if (script == null || newStart < 0 || newStart >= script.Length) return null;
			int i = newStart;
			while (i < script.Length && char.IsWhiteSpace(script[i])) i++;
			if (i + 2 >= script.Length) return null;
			if (script[i] != 'n' || script[i + 1] != 'e' || script[i + 2] != 'w') return null;
			int braceStart = SkipWhitespace(script, i + 3, script.Length);
			if (braceStart >= script.Length || script[braceStart] != '{') return null;
			int braceEnd = FindClosingBrace(script, braceStart, script.Length);
			if (braceEnd < 0) return null;
			return new Declaration
			{
				VariableName = null,
				NewStart = newStart,
				Properties = ParseProperties(script, braceStart + 1, braceEnd),
			};
		}

		/// <summary>
		/// <para>匿名类型的说明</para>
		/// <para>格式：'a 是 new { int Age, string Name }</para>
		/// </summary>
		/// <param name="properties">匿名类型的属性</param>
		/// <param name="typeNameResolver">取属性类型的方法（推断不出时返回 null）</param>
		public static string GetTypeDescription(IList<Property> properties, Func<Property, string> typeNameResolver)
		{
			return GetTypeDescription(TypeName, properties, typeNameResolver);
		}

		/// <summary>
		/// <para>匿名类型的说明（名字可以指定）</para>
		/// <para>格式：'a 是 new { int Age, string Name }</para>
		/// </summary>
		/// <param name="typeName">匿名类型的名字（例如 'a、'b）</param>
		/// <param name="properties">匿名类型的属性</param>
		/// <param name="typeNameResolver">取属性类型的方法（推断不出时返回 null）</param>
		public static string GetTypeDescription(string typeName, IList<Property> properties,
			Func<Property, string> typeNameResolver)
		{
			var builder = new StringBuilder();
			builder.Append(string.IsNullOrEmpty(typeName) ? TypeName : typeName).Append(" 是 new {");
			if (properties != null && properties.Count > 0)
			{
				builder.Append(" ");
				for (int i = 0; i < properties.Count; i++)
				{
					if (i > 0) builder.Append(", ");
					Property property = properties[i];
					string typeName2 = typeNameResolver == null ? null : typeNameResolver(property);
					builder.Append(GetPropertyDisplayText(property, typeName2));
				}
			}
			builder.Append(" }");
			return builder.ToString();
		}

		/// <summary>
		/// <para>取元素类型的补充说明</para>
		/// <para>元素是匿名类型时（例如 'a），给出匿名类型的定义</para>
		/// <para>补充说明来自可见的变量：LINQ 查询的元素是匿名类型时，</para>
		/// <para>查询变量的补充说明就是匿名类型的定义</para>
		/// </summary>
		/// <param name="elementTypeName">元素类型名（例如 'a）</param>
		/// <param name="variables">可见的变量</param>
		public static string GetElementDescription(string elementTypeName, IList<ScriptVariable> variables)
		{
			if (string.IsNullOrEmpty(elementTypeName) || variables == null) return null;
			// 匿名类型的名字按脚本中的出现顺序编号（'a、'b…），不只可能是 'a
			if (!ScriptAnonymousTypes.IsAnonymousName(elementTypeName)) return null;

			foreach (ScriptVariable variable in variables)
			{
				if (string.IsNullOrEmpty(variable.TypeDescription)) continue;
				string element = ScriptTypeResolver.GetElementTypeName(variable.TypeName);
				if (!string.Equals(element, elementTypeName, StringComparison.Ordinal)) continue;
				return variable.TypeDescription;
			}
			return null;
		}

		/// <summary>
		/// <para>取匿名类型的说明</para>
		/// <para>说明来自可见的变量：变量的说明中写的就是这个匿名类型的定义，</para>
		/// <para>或者变量的元素是这个匿名类型（例如 IEnumerable&lt;'a&gt;）</para>
		/// </summary>
		/// <param name="typeName">匿名类型的名字（例如 'a）</param>
		/// <param name="variables">可见的变量</param>
		public static string GetAnonymousDescription(string typeName, IList<ScriptVariable> variables)
		{
			if (string.IsNullOrEmpty(typeName) || variables == null) return null;
			if (!ScriptAnonymousTypes.IsAnonymousName(typeName)) return null;

			// 变量的说明中就是这个匿名类型的定义
			foreach (ScriptVariable variable in variables)
			{
				if (string.IsNullOrEmpty(variable.TypeDescription)) continue;
				if (!variable.TypeDescription.StartsWith(typeName + " 是 new {", StringComparison.Ordinal)) continue;
				return variable.TypeDescription;
			}
			// 元素是这个匿名类型的变量（例如 IEnumerable<'a>）
			return GetElementDescription(typeName, variables);
		}

		/// <summary>
		/// <para>从匿名类型的说明中解析各个属性的类型</para>
		/// <para>说明的格式是「'a 是 new { int Age, string Name }」</para>
		/// </summary>
		/// <param name="description">变量的说明</param>
		/// <param name="typeName">匿名类型的名字</param>
		/// <returns>属性名与属性类型（按属性名索引）</returns>
		public static List<KeyValuePair<string, string>> ParseDescriptionProperties(string description,
			string typeName)
		{
			if (string.IsNullOrEmpty(description)) return null;
			string prefix = typeName + " 是 new {";
			if (!description.StartsWith(prefix, StringComparison.Ordinal)) return null;
			int end = description.LastIndexOf('}');
			if (end < 0) return null;

			string body = description.Substring(prefix.Length, end - prefix.Length);
			var result = new List<KeyValuePair<string, string>>();
			foreach (string part in body.Split(','))
			{
				string item = part.Trim();
				if (item.Length == 0) continue;
				int space = item.LastIndexOf(' ');
				if (space <= 0) continue;
				result.Add(new KeyValuePair<string, string>(item.Substring(space + 1).Trim(),
					item.Substring(0, space).Trim()));
			}
			return result;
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
			foreach (Declaration declaration in ScanAll(script, limit))
			{
				// 只有变量声明中的匿名对象才算（方法调用中的 new { ... } 不是变量声明）
				if (string.IsNullOrEmpty(declaration.VariableName)) continue;
				result.Add(declaration);
			}
			return result;
		}

		/// <summary>
		/// <para>查找脚本中某个位置上的匿名对象声明</para>
		/// <para>位置是属性名在脚本内容中的偏移（成员访问的写法是表达式最后一段的位置）</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="position">位置（脚本内容中的偏移）</param>
		/// <returns>该位置不是匿名对象的属性时返回 null</returns>
		public static Declaration FindDeclarationAt(string script, int position)
		{
			if (string.IsNullOrEmpty(script)) return null;
			foreach (Declaration declaration in ScanAll(script, script.Length))
			{
				if (declaration.Properties == null) continue;
				foreach (Property property in declaration.Properties)
				{
					if (property.NameStart == position) return declaration;
				}
			}
			return null;
		}

		/// <summary>
		/// <para>扫描脚本中的所有匿名对象</para>
		/// <para>与 <see cref="Scan"/> 的区别：这里包含没有赋值给变量的匿名对象</para>
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="limit">扫描的范围（脚本中的位置）</param>
		public static List<Declaration> ScanAll(string script, int limit)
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

				result.Add(CreateDeclaration(script, wordStart, j, close));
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
		/// <para>变量名从 new 往前找（<c>var a = new { ... }</c> 中的 a），</para>
		/// <para>没有赋值给变量时（例如方法调用中的 new { ... }）变量名为 null</para>
		/// </summary>
		private static Declaration CreateDeclaration(string script, int newStart, int braceStart, int braceEnd)
		{
			return new Declaration
			{
				VariableName = FindVariableName(script, newStart),
				NewStart = newStart,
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
		/// <para>解析匿名对象中的属性</para>
		/// <para>两种写法：<c>属性名 = 值</c> 与 <c>o.OrderNo</c>（成员访问，属性名取最后一段）</para>
		/// </summary>
		private static List<Property> ParseProperties(string script, int from, int to)
		{
			var properties = new List<Property>();
			int i = from;
			while (i < to)
			{
				// 一个属性的内容：到下一个逗号为止（括号内的逗号不算）
				int itemStart = i;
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

				string item = script.Substring(itemStart, i - itemStart);
				if (i < to && script[i] == ',') i++;

				Property property = ParseProperty(item, itemStart);
				if (property != null) properties.Add(property);
			}
			return properties;
		}

		/// <summary>
		/// <para>解析一个属性的内容</para>
		/// <para><c>Age = 18</c> → 属性名 Age，值 18；</para>
		/// <para><c>o.OrderNo</c> → 属性名 OrderNo，值 o.OrderNo（成员访问）</para>
		/// </summary>
		/// <param name="item">属性的原始文本</param>
		/// <param name="itemStart">属性在脚本内容中的起始位置</param>
		private static Property ParseProperty(string item, int itemStart)
		{
			if (string.IsNullOrEmpty(item)) return null;

			int equal = FindAssignment(item);
			if (equal > 0)
			{
				string name = item.Substring(0, equal).Trim();
				string value = item.Substring(equal + 1).Trim();
				// 属性名必须是简单的标识符
				if (!IsSimpleIdentifier(name)) return null;
				// 属性名在脚本中的位置（悬停提示时用）
				int nameStart = itemStart + item.IndexOf(name, StringComparison.Ordinal);
				return new Property
				{
					Name = name,
					TypeName = InferTypeName(value),
					ValueText = value,
					NameStart = nameStart,
				};
			}

			// 没有赋值号：成员访问（new { o.OrderNo }），属性名取最后一段
			string propertyName = GetLastIdentifier(item);
			if (string.IsNullOrEmpty(propertyName)) return null;
			// 属性名在脚本中的位置（成员访问的写法中，属性名是表达式的最后一段）
			int memberNameStart = itemStart + item.LastIndexOf(propertyName, StringComparison.Ordinal);
			return new Property
			{
				Name = propertyName,
				ValueText = item,
				NameStart = memberNameStart,
			};
		}

		/// <summary>
		/// <para>找出赋值号的位置</para>
		/// <para>没有赋值号时返回 -1（==、!=、&lt;=、&gt;= 与 lambda 的 =&gt; 都不算）</para>
		/// </summary>
		private static int FindAssignment(string item)
		{
			int depth = 0;
			for (int i = 0; i < item.Length; i++)
			{
				char c = item[i];
				if (c == '(' || c == '[' || c == '{') { depth++; continue; }
				if (c == ')' || c == ']' || c == '}') { depth--; continue; }
				if (c != '=' || depth != 0) continue;
				// ==、!=、<=、>=
				if (i > 0 && (item[i - 1] == '=' || item[i - 1] == '!' || item[i - 1] == '<' || item[i - 1] == '>')) continue;
				// lambda 的 =>
				if (i + 1 < item.Length && item[i + 1] == '>') continue;
				return i;
			}
			return -1;
		}

		/// <summary>
		/// <para>取表达式最后一段的标识符</para>
		/// <para>例如 o.OrderNo 得到 OrderNo；不是名称链时返回 null</para>
		/// </summary>
		private static string GetLastIdentifier(string expression)
		{
			if (string.IsNullOrEmpty(expression)) return null;
			string text = expression.Trim();
			// 去掉调用的参数：o.GetName() → o.GetName
			int paren = text.IndexOf('(');
			if (paren >= 0) text = text.Substring(0, paren).Trim();

			// 名称链中只能有标识符与点号
			int dot = text.LastIndexOf('.');
			string last = dot >= 0 ? text.Substring(dot + 1).Trim() : text;
			if (last.Length == 0) return null;
			if (!IsIdentifierStart(last[0])) return null;
			foreach (char c in last)
			{
				if (!IsIdentifierChar(c)) return null;
			}
			return last;
		}

		/// <summary>
		/// 是否是简单的标识符（例如 Age）
		/// </summary>
		private static bool IsSimpleIdentifier(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			if (!IsIdentifierStart(text[0])) return false;
			foreach (char c in text)
			{
				if (!IsIdentifierChar(c)) return false;
			}
			return true;
		}

		/// <summary>
		/// <para>取匿名对象属性的类型名</para>
		/// <para>字面量按写法推断；表达式（例如 o.OrderNo）按表达式的类型推断</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="property">属性</param>
		public static string GetPropertyTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, Property property)
		{
			return GetPropertyTypeName(document, region, variables, property, 0);
		}

		/// <summary>
		/// <para>取匿名对象属性的类型名</para>
		/// <para>字面量按写法推断；表达式（例如 o.OrderNo）按表达式的类型推断</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="property">属性</param>
		/// <param name="scriptOffset">属性所在的脚本在脚本内容中的起始位置</param>
		public static string GetPropertyTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, Property property, int scriptOffset)
		{
			if (property == null) return null;
			// 字面量的类型在解析时已经推断出来了
			if (!string.IsNullOrEmpty(property.TypeName)) return property.TypeName;

			string value = property.ValueText;
			if (string.IsNullOrEmpty(value)) return null;
			value = value.Trim();
			// 只有名称链才是表达式
			if (!IsIdentifierStart(value[0])) return null;

			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, variables, value, null);
			if (reference != null)
			{
				// 程序集中的类型用关键字别名（int、string），项目自身的类型用脚本中书写的类型名
				if (reference.ClrType != null) return ScriptTypeResolver.GetWrittenTypeName(reference.ClrType);
				if (!string.IsNullOrEmpty(reference.TypeName)) return reference.TypeName;
			}

			// 表达式解析器解析不出来时（范围变量、匿名类型的成员）按名称链逐段解析
			int position = region == null ? -1 : region.ContentStart + scriptOffset + property.NameStart;
			return GetValueTypeName(document, region, variables, value, position);
		}

		/// <summary>
		/// <para>按名称链解析表达式的类型</para>
		/// <para>支持范围变量（from a in list 中的 a）与匿名类型的成员（item.Age）</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="value">表达式（名称链）</param>
		/// <param name="position">表达式在文档中的位置（用于查找范围变量）</param>
		private static string GetValueTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string value, int position)
		{
			string[] parts = value.Split('.');
			string typeName = FindVariableTypeName(variables, parts[0]);
			// 范围变量的匿名类型说明（不同查询中的匿名类型都叫 'a，说明要按数据源变量取）
			string anonymousDescription = null;
			string rangeTypeName = FindRangeVariableTypeName(document, region, variables, parts[0], position,
				out anonymousDescription);
			if (string.IsNullOrEmpty(typeName))
			{
				typeName = rangeTypeName;
			}
			if (string.IsNullOrEmpty(typeName))
			{
				typeName = FindScopedParameterTypeName(document, region, variables, parts[0], position);
			}
			if (string.IsNullOrEmpty(typeName)) return null;

			for (int i = 1; i < parts.Length; i++)
			{
				// 匿名类型的成员（item.Age 中的 Age）
				string memberType = GetAnonymousMemberTypeName(document, region, variables, typeName, parts[i],
					anonymousDescription);
				if (string.IsNullOrEmpty(memberType))
				{
					// 其它类型：按类型查成员（成员的类型来自类型定义或源代码）
					ScriptTypeReference reference = ScriptExpressionResolver.GetMemberType(document, typeName, parts[i]);
					if (reference == null) return null;
					memberType = reference.ClrType != null
						? ScriptTypeResolver.GetWrittenTypeName(reference.ClrType)
						: reference.TypeName;
				}
				if (string.IsNullOrEmpty(memberType)) return null;
				typeName = memberType;
				// 匿名类型的说明只对第一段有效
				anonymousDescription = null;
			}
			return typeName;
		}

		/// <summary>
		/// 取可见变量中某个变量的类型
		/// </summary>
		private static string FindVariableTypeName(IList<ScriptVariable> variables, string name)
		{
			if (variables == null || string.IsNullOrEmpty(name)) return null;
			foreach (ScriptVariable variable in variables)
			{
				if (!string.Equals(variable.Name, name, StringComparison.Ordinal)) continue;
				return variable.TypeName;
			}
			return null;
		}

		/// <summary>
		/// <para>取 LINQ 查询的范围变量的类型</para>
		/// <para>例如 from a in list 中的 a，类型是 list 的元素类型</para>
		/// <para>范围变量是匿名类型时，同时给出匿名类型的说明（按数据源变量取）</para>
		/// </summary>
		private static string FindRangeVariableTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string name, int position, out string anonymousDescription)
		{
			anonymousDescription = null;
			if (document == null || position < 0) return null;
			LinqQueryScope scope = LinqQueryScopeScanner.GetScope(document, position);
			foreach (LinqRangeVariable rangeVariable in scope.RangeVariables)
			{
				if (!string.Equals(rangeVariable.Name, name, StringComparison.Ordinal)) continue;
				anonymousDescription = LinqRangeVariableType.GetAnonymousDescription(document, region, variables,
					rangeVariable.Source);
				return LinqRangeVariableType.Infer(document, region, variables, rangeVariable.Source);
			}
			return null;
		}

		/// <summary>
		/// <para>取带作用域的参数（lambda 参数、方法参数）的类型</para>
		/// <para>例如 list.Select(x => x) 中的 x</para>
		/// </summary>
		private static string FindScopedParameterTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string name, int position)
		{
			if (document == null || region == null || position < 0) return null;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return null;
			int offset = position - region.ContentStart;
			if (offset < 0 || offset > script.Length) return null;

			foreach (ScriptScopedParameter parameter in ScriptVariableScanner.ScanScopedParameters(script))
			{
				if (!string.Equals(parameter.Name, name, StringComparison.Ordinal)) continue;
				if (!parameter.Contains(offset)) continue;

				string typeName = parameter.TypeName;
				// lambda 参数的类型要按委托的类型推导（例如 query1.Select(x => x) 中的 'a）
				if (string.IsNullOrEmpty(typeName) && parameter.IsLambda)
				{
					var namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
					typeName = ScriptVariableScanner.InferLambdaParameterTypeName(script, parameter,
						new List<ScriptVariable>(variables), namespaces);
				}
				return typeName;
			}
			return null;
		}

		/// <summary>
		/// <para>取匿名类型中某个属性的类型</para>
		/// <para>匿名类型的定义来自可见变量中的说明（'a 是 new { int Age, string Name }），</para>
		/// <para>说明中没有时从脚本中的匿名对象声明中取</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="typeName">匿名类型的名字（例如 'a）</param>
		/// <param name="memberName">属性名</param>
		public static string GetAnonymousMemberTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string typeName, string memberName)
		{
			return GetAnonymousMemberTypeName(document, region, variables, typeName, memberName, null);
		}

		/// <summary>
		/// <para>取匿名类型中某个属性的类型</para>
		/// <para>匿名类型的定义来自可见变量中的说明（'a 是 new { int Age, string Name }），</para>
		/// <para>说明中没有时从脚本中的匿名对象声明中取</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="typeName">匿名类型的名字（例如 'a）</param>
		/// <param name="memberName">属性名</param>
		/// <param name="description">匿名类型的说明（已知时给出，否则按类型名查找）</param>
		public static string GetAnonymousMemberTypeName(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string typeName, string memberName, string description)
		{
			if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(memberName)) return null;
			if (!ScriptAnonymousTypes.IsAnonymousName(typeName)) return null;

			if (string.IsNullOrEmpty(description)) description = GetAnonymousDescription(typeName, variables);
			List<KeyValuePair<string, string>> properties = null;
			if (!string.IsNullOrEmpty(description))
			{
				properties = ParseDescriptionProperties(description, typeName);
			}

			// 说明中没有属性时：从脚本中的匿名对象声明中取
			if (properties == null || properties.Count == 0)
			{
				if (document == null || region == null) return null;
				string script = document.GetScriptText(region);
				if (string.IsNullOrEmpty(script)) return null;
				ScriptAnonymousTypeInfo info = ScriptAnonymousTypes.FindByName(
					ScriptAnonymousTypes.Scan(script, script.Length), typeName);
				if (info == null || info.Properties == null) return null;

				properties = new List<KeyValuePair<string, string>>();
				foreach (Property property in info.Properties)
				{
					properties.Add(new KeyValuePair<string, string>(property.Name,
						GetPropertyTypeName(document, region, variables, property)));
				}
			}

			foreach (KeyValuePair<string, string> property in properties)
			{
				if (!string.Equals(property.Key, memberName, StringComparison.Ordinal)) continue;
				return property.Value;
			}
			return null;
		}

		/// <summary>
		/// <para>属性的显示文本（例如 int Age）</para>
		/// </summary>
		/// <param name="property">属性</param>
		/// <param name="typeName">属性的类型名（没有时为 null）</param>
		public static string GetPropertyDisplayText(Property property, string typeName)
		{
			if (property == null) return null;
			if (string.IsNullOrEmpty(typeName)) return property.Name;
			return typeName + " " + property.Name;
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
			if (value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\'') return "string";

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
