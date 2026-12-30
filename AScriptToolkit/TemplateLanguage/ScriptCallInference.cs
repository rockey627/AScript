using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>匿名类型的注册信息</para>
	/// <para>脚本中出现的每个匿名对象（new { ... }）都按出现的顺序编号：'a、'b…</para>
	/// </summary>
	public sealed class ScriptAnonymousTypeInfo
	{
		/// <summary>new 的位置（脚本内容中的偏移）</summary>
		public int Start { get; set; }

		/// <summary>名字（'a、'b…）</summary>
		public string Name { get; set; }

		/// <summary>属性</summary>
		public List<TemplateAnonymousType.Property> Properties { get; set; }

		/// <summary>属性的类型（按属性名索引，解析出来之后缓存）</summary>
		public Dictionary<string, string> PropertyTypes { get; set; }

		/// <summary>
		/// 查找指定名字的属性
		/// </summary>
		/// <param name="name">属性名</param>
		public TemplateAnonymousType.Property Find(string name)
		{
			if (Properties == null || string.IsNullOrEmpty(name)) return null;
			foreach (TemplateAnonymousType.Property property in Properties)
			{
				if (string.Equals(property.Name, name, StringComparison.Ordinal)) return property;
			}
			return null;
		}
	}

	/// <summary>
	/// <para>匿名类型的注册表</para>
	/// <para>脚本中的匿名对象按出现的顺序编号：'a、'b…</para>
	/// </summary>
	public static class ScriptAnonymousTypes
	{
		/// <summary>
		/// 扫描脚本中的匿名对象
		/// </summary>
		/// <param name="script">脚本内容</param>
		/// <param name="limit">扫描的范围（脚本中的位置）</param>
		public static List<ScriptAnonymousTypeInfo> Scan(string script, int limit)
		{
			var result = new List<ScriptAnonymousTypeInfo>();
			if (string.IsNullOrEmpty(script)) return result;
			foreach (TemplateAnonymousType.Declaration declaration in TemplateAnonymousType.ScanAll(script, limit))
			{
				result.Add(new ScriptAnonymousTypeInfo
				{
					Start = declaration.NewStart,
					Name = GetName(result.Count),
					Properties = declaration.Properties,
					PropertyTypes = new Dictionary<string, string>(StringComparer.Ordinal),
				});
			}
			return result;
		}

		/// <summary>
		/// 第 n 个匿名类型的名字（0 → 'a、1 → 'b）
		/// </summary>
		/// <param name="index">序号</param>
		public static string GetName(int index)
		{
			if (index < 0) index = 0;
			return "'" + (char)('a' + (index % 26));
		}

		/// <summary>
		/// 按名字查找匿名类型
		/// </summary>
		/// <param name="types">匿名类型的注册表</param>
		/// <param name="name">名字（例如 'a）</param>
		public static ScriptAnonymousTypeInfo FindByName(List<ScriptAnonymousTypeInfo> types, string name)
		{
			if (types == null || string.IsNullOrEmpty(name)) return null;
			foreach (ScriptAnonymousTypeInfo info in types)
			{
				if (string.Equals(info.Name, name, StringComparison.Ordinal)) return info;
			}
			return null;
		}

		/// <summary>
		/// 按 new 的位置查找匿名类型
		/// </summary>
		/// <param name="types">匿名类型的注册表</param>
		/// <param name="start">new 的位置（脚本内容中的偏移）</param>
		public static ScriptAnonymousTypeInfo FindByStart(List<ScriptAnonymousTypeInfo> types, int start)
		{
			if (types == null || start < 0) return null;
			foreach (ScriptAnonymousTypeInfo info in types)
			{
				if (info.Start == start) return info;
			}
			return null;
		}

		/// <summary>
		/// 是否是匿名类型的名字（例如 'a）
		/// </summary>
		/// <param name="name">类型名</param>
		public static bool IsAnonymousName(string name)
		{
			if (string.IsNullOrEmpty(name) || name[0] != '\'') return false;
			if (name.Length != 2) return false;
			return char.IsLetter(name[1]);
		}

		/// <summary>
		/// 取类型名中出现的匿名类型的名字（按出现的顺序）
		/// </summary>
		/// <param name="typeName">类型名（例如 IEnumerable&lt;'a&gt;）</param>
		public static List<string> GetNames(string typeName)
		{
			var result = new List<string>();
			if (string.IsNullOrEmpty(typeName)) return result;
			for (int i = 0; i + 1 < typeName.Length; i++)
			{
				if (typeName[i] != '\'' || !char.IsLetter(typeName[i + 1])) continue;
				string name = typeName.Substring(i, 2);
				if (!result.Contains(name)) result.Add(name);
				i++;
			}
			return result;
		}
	}

	/// <summary>
	/// <para>匿名类型的显示名字</para>
	/// <para>同一条提示中，匿名类型按出现的顺序重新编号（'a、'b…）</para>
	/// </summary>
	public sealed class ScriptAnonymousRenamer
	{
		private readonly Dictionary<string, string> _map = new Dictionary<string, string>(StringComparer.Ordinal);

		/// <summary>
		/// 登记一个匿名类型，返回它的显示名字
		/// </summary>
		/// <param name="canonicalName">匿名类型的名字（例如 'a）</param>
		public string Register(string canonicalName)
		{
			if (string.IsNullOrEmpty(canonicalName)) return canonicalName;
			// 只有匿名类型才重新编号，其它类型（int、Order 等）保持原样
			if (!ScriptAnonymousTypes.IsAnonymousName(canonicalName)) return canonicalName;
			string mapped;
			if (_map.TryGetValue(canonicalName, out mapped)) return mapped;
			mapped = ScriptAnonymousTypes.GetName(_map.Count);
			_map[canonicalName] = mapped;
			return mapped;
		}

		/// <summary>
		/// 按类型名中出现的顺序登记其中的匿名类型
		/// </summary>
		/// <param name="typeName">类型名（例如 IEnumerable&lt;'a&gt;）</param>
		public void RegisterAll(string typeName)
		{
			foreach (string name in ScriptAnonymousTypes.GetNames(typeName))
			{
				Register(name);
			}
		}

		/// <summary>
		/// 替换文本中的匿名类型名字
		/// </summary>
		/// <param name="text">文本</param>
		public string Rename(string text)
		{
			if (string.IsNullOrEmpty(text) || _map.Count == 0) return text;
			var builder = new StringBuilder();
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '\'' && i + 1 < text.Length && char.IsLetter(text[i + 1]))
				{
					string token = text.Substring(i, 2);
					string mapped;
					if (_map.TryGetValue(token, out mapped))
					{
						builder.Append(mapped);
						i++;
						continue;
					}
				}
				builder.Append(c);
			}
			return builder.ToString();
		}
	}

	/// <summary>
	/// <para>方法调用的类型推断结果</para>
	/// </summary>
	public sealed class ScriptCallType
	{
		/// <summary>结果类型名（例如 IEnumerable&lt;'a&gt;）</summary>
		public string TypeName { get; set; }

		/// <summary>结果元素类型名（例如 'a）</summary>
		public string ElementTypeName { get; set; }

		/// <summary>接收者的元素类型名（例如 int、'a）</summary>
		public string SourceElementTypeName { get; set; }

		/// <summary>泛型参数的替换表（泛型参数名 → 类型名）</summary>
		public Dictionary<string, string> GenericMap { get; set; }

		/// <summary>结果元素的说明（元素是匿名类型时给出）</summary>
		public string ElementDescription { get; set; }

		/// <summary>接收者元素的说明（元素是匿名类型时给出）</summary>
		public string SourceDescription { get; set; }
	}

	/// <summary>
	/// <para>方法调用的类型推断</para>
	/// <para>泛型方法的类型参数按调用的实参推断：</para>
	/// <para>接收者的元素类型是第一个类型参数（TSource），</para>
	/// <para>lambda 的返回值是第二个类型参数（例如 Select 的 TResult）</para>
	/// </summary>
	public static class ScriptCallInference
	{
		/// <summary>
		/// <para>推断方法调用的结果类型</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="script">脚本内容</param>
		/// <param name="sourceTypeName">接收者的类型名（例如 List&lt;int&gt;）</param>
		/// <param name="method">调用的方法</param>
		/// <param name="argumentsText">调用的参数（不含括号）</param>
		/// <param name="argumentsStart">参数在脚本内容中的起始位置</param>
		/// <param name="sourceDescription">接收者元素的说明（元素是匿名类型时）</param>
		public static ScriptCallType Infer(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, string script, string sourceTypeName,
			MethodInfo method, string argumentsText, int argumentsStart, string sourceDescription = null)
		{
			if (method == null) return null;

			var result = new ScriptCallType
			{
				GenericMap = new Dictionary<string, string>(StringComparer.Ordinal),
			};

			List<ScriptAnonymousTypeInfo> registry = ScriptAnonymousTypes.Scan(script, script == null ? 0 : script.Length);

			// 接收者的元素类型是第一个泛型参数（TSource）
			string sourceElement = ScriptTypeResolver.GetElementTypeName(sourceTypeName);
			result.SourceElementTypeName = sourceElement;
			// 不同查询中的匿名类型都叫 'a，说明只能按接收者的变量取
			string sourceDescriptionText = null;
			if (!string.IsNullOrEmpty(sourceDescription) && IsAnonymousName(sourceElement)
				&& sourceDescription.StartsWith(sourceElement + " 是 ", StringComparison.Ordinal))
			{
				sourceDescriptionText = sourceDescription;
			}
			Type[] openArguments = method.IsGenericMethodDefinition ? method.GetGenericArguments() : Type.EmptyTypes;
			if (openArguments.Length > 0 && !string.IsNullOrEmpty(sourceElement))
			{
				result.GenericMap[openArguments[0].Name] = sourceElement;
			}

			// 扩展方法的第一个参数是接收者，实参的序号要往后挪一个
			bool isExtension = method.IsDefined(typeof(ExtensionAttribute), false);
			int argumentOffset = isExtension ? 1 : 0;

			List<ArgumentInfo> arguments = SplitArguments(argumentsText, argumentsStart);
			ParameterInfo[] parameters = method.GetParameters();

			// 委托类型的参数：lambda 的返回值决定第二个泛型参数
			int delegateIndex = -1;
			MethodInfo invoke = null;
			for (int i = argumentOffset; i < parameters.Length; i++)
			{
				Type parameterType = parameters[i].ParameterType;
				if (parameterType == null || !typeof(Delegate).IsAssignableFrom(parameterType)) continue;
				MethodInfo candidateInvoke = parameterType.GetMethod("Invoke");
				if (candidateInvoke == null) continue;
				if (delegateIndex < 0)
				{
					delegateIndex = i;
					invoke = candidateInvoke;
					continue;
				}
				// 参数个数与 lambda 相同的方法更合适
				ArgumentInfo argument = GetArgument(arguments, i - argumentOffset);
				if (argument == null) continue;
				int count = GetLambdaParameterCount(argument.Text);
				if (count >= 0 && count == candidateInvoke.GetParameters().Length)
				{
					delegateIndex = i;
					invoke = candidateInvoke;
				}
			}

			if (delegateIndex >= 0)
			{
				ArgumentInfo argument = GetArgument(arguments, delegateIndex - argumentOffset);
				if (argument != null)
				{
					string[] parameterNames = GetLambdaParameterNames(argument.Text);
					ParameterInfo[] invokeParameters = invoke.GetParameters();

					// lambda 参数的类型（按委托的参数类型推断）
					var scope = new Dictionary<string, string>(StringComparer.Ordinal);
					for (int i = 0; i < invokeParameters.Length && i < parameterNames.Length; i++)
					{
						scope[parameterNames[i]] = ResolveTypeName(invokeParameters[i].ParameterType, result.GenericMap);
					}

					int bodyOffset = GetLambdaBodyOffset(argument.Text);
					if (bodyOffset >= 0)
					{
						string body = argument.Text.Substring(bodyOffset);
						int lead = 0;
						while (lead < body.Length && char.IsWhiteSpace(body[lead])) lead++;
						string bodyType = InferBodyType(document, region, variables, registry, body.Trim(),
							argument.Start + bodyOffset + lead, scope);
						if (!string.IsNullOrEmpty(bodyType))
						{
							result.ElementTypeName = bodyType;
							// 委托的返回值是泛型参数时（TResult），用推断出来的类型替换
							if (invoke.ReturnType.IsGenericParameter)
							{
								result.GenericMap[invoke.ReturnType.Name] = bodyType;
							}
						}
					}
				}
			}

			result.TypeName = FormatReturnType(method, result.GenericMap);
			// 结果的元素类型（例如 Where 的结果是 IEnumerable<'a>）
			string resultElement = ScriptTypeResolver.GetElementTypeName(result.TypeName);
			if (!string.IsNullOrEmpty(sourceDescriptionText)
				&& string.Equals(resultElement, sourceElement, StringComparison.Ordinal))
			{
				// 结果的元素与接收者的元素相同（例如 Where）：说明用接收者的
				result.ElementDescription = sourceDescriptionText;
			}
			else
			{
				result.ElementDescription = GetDescription(result.ElementTypeName, variables, registry, null,
					document, region);
				if (string.IsNullOrEmpty(result.ElementDescription)
					&& string.IsNullOrEmpty(result.ElementTypeName))
				{
					result.ElementDescription = GetDescription(resultElement, variables, registry, null,
						document, region);
				}
			}
			result.SourceDescription = string.IsNullOrEmpty(sourceDescriptionText)
				? GetDescription(sourceElement, variables, registry, null, document, region)
				: sourceDescriptionText;
			return result;
		}

		/// <summary>
		/// <para>取匿名类型的说明</para>
		/// <para>格式：'a 是 new { int Age, string Name }</para>
		/// </summary>
		/// <param name="canonicalName">匿名类型的名字</param>
		/// <param name="variables">可见的变量（推断变量类型时算出来的说明）</param>
		/// <param name="registry">匿名类型的注册表</param>
		/// <param name="scope">当前可见的 lambda 参数</param>
		/// <param name="document">模板文档</param>
		/// <param name="region">脚本区域</param>
		public static string GetDescription(string canonicalName, IList<ScriptVariable> variables,
			List<ScriptAnonymousTypeInfo> registry, Dictionary<string, string> scope,
			TemplateDocument document, TemplateRegion region)
		{
			if (string.IsNullOrEmpty(canonicalName)) return null;
			if (!IsAnonymousName(canonicalName)) return null;

			// 变量中已经算出来的说明（推断变量类型时得到的）
			if (variables != null)
			{
				foreach (ScriptVariable variable in variables)
				{
					if (string.IsNullOrEmpty(variable.TypeDescription)) continue;
					if (!variable.TypeDescription.StartsWith(canonicalName + " 是 ", StringComparison.Ordinal)) continue;
					return variable.TypeDescription;
				}
			}

			ScriptAnonymousTypeInfo entry = ScriptAnonymousTypes.FindByName(registry, canonicalName);
			if (entry == null) return null;
			ResolvePropertyTypes(registry, entry, scope, variables, document, region,
				new HashSet<ScriptAnonymousTypeInfo>());
			return BuildDescription(entry);
		}

		/// <summary>
		/// 生成匿名类型的说明
		/// </summary>
		/// <param name="entry">匿名类型</param>
		public static string BuildDescription(ScriptAnonymousTypeInfo entry)
		{
			if (entry == null) return null;
			return TemplateAnonymousType.GetTypeDescription(entry.Name, entry.Properties,
				p => GetPropertyType(entry, p));
		}

		private static string GetPropertyType(ScriptAnonymousTypeInfo entry,
			TemplateAnonymousType.Property property)
		{
			if (entry == null || property == null) return null;
			string typeName;
			if (entry.PropertyTypes != null && entry.PropertyTypes.TryGetValue(property.Name, out typeName))
			{
				return typeName;
			}
			return null;
		}

		/// <summary>
		/// <para>解析匿名类型中各个属性的类型</para>
		/// <para>属性的值是 lambda 参数时按参数的类型推断，</para>
		/// <para>是其它表达式的成员时按该成员的类型推断</para>
		/// </summary>
		private static void ResolvePropertyTypes(List<ScriptAnonymousTypeInfo> registry,
			ScriptAnonymousTypeInfo entry, Dictionary<string, string> scope, IList<ScriptVariable> variables,
			TemplateDocument document, TemplateRegion region, HashSet<ScriptAnonymousTypeInfo> resolving)
		{
			if (entry == null || entry.Properties == null) return;
			if (entry.PropertyTypes == null)
			{
				entry.PropertyTypes = new Dictionary<string, string>(StringComparer.Ordinal);
			}
			if (!resolving.Add(entry)) return;

			foreach (TemplateAnonymousType.Property property in entry.Properties)
			{
				if (entry.PropertyTypes.ContainsKey(property.Name)) continue;
				entry.PropertyTypes[property.Name] = ResolvePropertyType(registry, property, scope, variables,
					document, region, resolving);
			}
			resolving.Remove(entry);
		}

		/// <summary>
		/// 解析一个属性的类型
		/// </summary>
		private static string ResolvePropertyType(List<ScriptAnonymousTypeInfo> registry,
			TemplateAnonymousType.Property property, Dictionary<string, string> scope, IList<ScriptVariable> variables,
			TemplateDocument document, TemplateRegion region, HashSet<ScriptAnonymousTypeInfo> resolving)
		{
			if (property == null) return null;
			// 字面量的类型在解析时已经推断出来了
			if (!string.IsNullOrEmpty(property.TypeName)) return property.TypeName;

			string value = property.ValueText == null ? null : property.ValueText.Trim();
			if (string.IsNullOrEmpty(value)) return null;

			// 简单标识符：lambda 参数或变量
			if (IsIdentifier(value))
			{
				string typeName;
				if (scope != null && scope.TryGetValue(value, out typeName)) return typeName;
				return FindVariableType(variables, value);
			}

			// 成员访问：a.Age（a 是匿名类型时按匿名类型的属性推断）
			int dot = value.LastIndexOf('.');
			if (dot > 0)
			{
				string baseName = value.Substring(0, dot).Trim();
				string memberName = value.Substring(dot + 1).Trim();
				string baseType = null;
				if (scope == null || !scope.TryGetValue(baseName, out baseType))
				{
					baseType = FindVariableType(variables, baseName);
				}
				if (!string.IsNullOrEmpty(baseType))
				{
					ScriptAnonymousTypeInfo owner = ScriptAnonymousTypes.FindByName(registry, baseType);
					if (owner != null)
					{
						TemplateAnonymousType.Property member = owner.Find(memberName);
						if (member != null)
						{
							string typeName;
							// 匿名类型的属性类型已经推断出来时直接用
							if (owner.PropertyTypes != null && owner.PropertyTypes.TryGetValue(memberName, out typeName))
							{
								return typeName;
							}
							// 变量的说明中已经有这个匿名类型的定义（例如 'a 是 new { int Age }）
							Dictionary<string, string> described;
							if (TryGetDescribedPropertyTypes(variables, baseType, out described)
								&& described.TryGetValue(memberName, out typeName))
							{
								return typeName;
							}
							// 推断不出来时按匿名类型的定义推断
							ResolvePropertyTypes(registry, owner, scope, variables, document, region, resolving);
							if (owner.PropertyTypes != null && owner.PropertyTypes.TryGetValue(memberName, out typeName))
							{
								return typeName;
							}
							return null;
						}
					}
					else
					{
						// 不是一个匿名类型：按类型查成员
						// （项目自身的类型来自源文件，例如 Order 的 Amount 是 decimal）
						ScriptTypeReference member = ScriptExpressionResolver.GetMemberType(document, baseType, memberName);
						if (member != null)
						{
							if (!string.IsNullOrEmpty(member.TypeName)) return member.TypeName;
							if (member.ClrType != null) return ScriptTypeResolver.GetWrittenTypeName(member.ClrType);
						}
					}
				}
			}

			// 其它表达式：按表达式的类型
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, variables, value, null);
			if (reference == null) return null;
			if (!string.IsNullOrEmpty(reference.TypeName)) return reference.TypeName;
			if (reference.ClrType != null) return ScriptTypeResolver.GetWrittenTypeName(reference.ClrType);
			return null;
		}

		/// <summary>
		/// 推断 lambda 的表达式部分的类型
		/// </summary>
		private static string InferBodyType(TemplateDocument document, TemplateRegion region,
			IList<ScriptVariable> variables, List<ScriptAnonymousTypeInfo> registry, string body, int bodyStart,
			Dictionary<string, string> scope)
		{
			if (string.IsNullOrEmpty(body)) return null;

			// 匿名对象：new { ... }
			int newStart = body.IndexOf("new", StringComparison.Ordinal);
			if (newStart >= 0)
			{
				ScriptAnonymousTypeInfo entry = ScriptAnonymousTypes.FindByStart(registry, bodyStart + newStart);
				if (entry != null)
				{
					ResolvePropertyTypes(registry, entry, scope, variables, document, region,
						new HashSet<ScriptAnonymousTypeInfo>());
					return entry.Name;
				}
			}

			// 简单的标识符：lambda 参数或变量
			if (IsIdentifier(body))
			{
				string typeName;
				if (scope != null && scope.TryGetValue(body, out typeName)) return typeName;
				return FindVariableType(variables, body);
			}

			// 其它表达式：按表达式的类型
			ScriptTypeReference reference = ScriptExpressionResolver.Resolve(document, variables, body, null);
			if (reference == null) return null;
			if (!string.IsNullOrEmpty(reference.TypeName)) return reference.TypeName;
			if (reference.ClrType != null) return ScriptTypeResolver.GetWrittenTypeName(reference.ClrType);
			return null;
		}

		/// <summary>
		/// 取类型的名字（泛型参数按替换表中的名字）
		/// </summary>
		private static string ResolveTypeName(Type type, Dictionary<string, string> map)
		{
			if (type == null) return null;
			if (type.IsGenericParameter)
			{
				string actual;
				if (map != null && map.TryGetValue(type.Name, out actual)) return actual;
				return type.Name;
			}
			return ScriptTypeResolver.GetWrittenTypeName(type);
		}

		/// <summary>
		/// 取结果类型的名字
		/// </summary>
		private static string FormatReturnType(MethodInfo method, Dictionary<string, string> map)
		{
			Type returnType = method.ReturnType;
			if (returnType.ContainsGenericParameters)
			{
				return ScriptTypeResolver.FormatType(returnType, map);
			}
			return ScriptTypeResolver.GetWrittenTypeName(returnType);
		}

		/// <summary>
		/// 查找变量的类型
		/// </summary>
		private static string FindVariableType(IList<ScriptVariable> variables, string name)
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
		/// <para>从变量的说明中取匿名类型的属性类型</para>
		/// <para>说明的格式是「'a 是 new { int Age, string Name }」，可以从中取出每个属性的类型</para>
		/// <para>匿名类型在自己的上下文（lambda 参数）中推断出来的类型才是正确的，</para>
		/// <para>因此优先用已经推断出来的说明</para>
		/// </summary>
		/// <param name="variables">可见的变量</param>
		/// <param name="name">匿名类型的名字</param>
		/// <param name="types">属性的类型（按属性名索引）</param>
		private static bool TryGetDescribedPropertyTypes(IList<ScriptVariable> variables, string name,
			out Dictionary<string, string> types)
		{
			types = null;
			if (variables == null || string.IsNullOrEmpty(name)) return false;

			foreach (ScriptVariable variable in variables)
			{
				if (string.IsNullOrEmpty(variable.TypeDescription)) continue;
				if (!variable.TypeDescription.StartsWith(name + " 是 new {", StringComparison.Ordinal)) continue;
				types = ParseDescriptionProperties(variable.TypeDescription, name);
				return types != null;
			}
			return false;
		}

		/// <summary>
		/// <para>从匿名类型的说明中解析各个属性的类型</para>
		/// <para>说明的格式是「'a 是 new { int Age, string Name }」</para>
		/// </summary>
		/// <param name="description">匿名类型的说明</param>
		/// <param name="name">匿名类型的名字</param>
		private static Dictionary<string, string> ParseDescriptionProperties(string description, string name)
		{
			string prefix = name + " 是 new {";
			if (!description.StartsWith(prefix, StringComparison.Ordinal)) return null;
			int end = description.LastIndexOf('}');
			if (end < 0) return null;

			string body = description.Substring(prefix.Length, end - prefix.Length);
			var types = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (string part in body.Split(','))
			{
				string item = part.Trim();
				if (item.Length == 0) continue;
				int space = item.LastIndexOf(' ');
				if (space <= 0) continue;
				types[item.Substring(space + 1).Trim()] = item.Substring(0, space).Trim();
			}
			return types;
		}

		/// <summary>
		/// 是否是匿名类型的名字（例如 'a）
		/// </summary>
		private static bool IsAnonymousName(string name)
		{
			return ScriptAnonymousTypes.IsAnonymousName(name);
		}

		/// <summary>
		/// 是否是简单的标识符
		/// </summary>
		private static bool IsIdentifier(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			if (!char.IsLetter(text[0]) && text[0] != '_') return false;
			foreach (char c in text)
			{
				if (!IsIdentifierChar(c)) return false;
			}
			return true;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		#region 参数与 lambda 的解析

		/// <summary>
		/// 调用中的一个参数
		/// </summary>
		private sealed class ArgumentInfo
		{
			/// <summary>参数的内容</summary>
			public string Text { get; set; }
			/// <summary>参数在脚本内容中的起始位置</summary>
			public int Start { get; set; }
		}

		/// <summary>
		/// 拆分调用的参数
		/// </summary>
		private static List<ArgumentInfo> SplitArguments(string argumentsText, int argumentsStart)
		{
			var result = new List<ArgumentInfo>();
			if (string.IsNullOrEmpty(argumentsText)) return result;

			int depth = 0;
			int start = 0;
			for (int i = 0; i < argumentsText.Length; i++)
			{
				char c = argumentsText[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(argumentsText, i) - 1;
					continue;
				}
				if (c == '(' || c == '[' || c == '{') { depth++; continue; }
				if (c == ')' || c == ']' || c == '}') { depth--; continue; }
				if (c == ',' && depth == 0)
				{
					AddArgument(result, argumentsText, start, i, argumentsStart);
					start = i + 1;
				}
			}
			AddArgument(result, argumentsText, start, argumentsText.Length, argumentsStart);
			return result;
		}

		private static void AddArgument(List<ArgumentInfo> result, string text, int from, int to, int argumentsStart)
		{
			string item = text.Substring(from, to - from);
			int lead = 0;
			while (lead < item.Length && char.IsWhiteSpace(item[lead])) lead++;
			if (lead >= item.Length) return;
			result.Add(new ArgumentInfo
			{
				Text = item.Substring(lead),
				Start = argumentsStart + from + lead,
			});
		}

		private static ArgumentInfo GetArgument(List<ArgumentInfo> arguments, int index)
		{
			if (index < 0 || index >= arguments.Count) return null;
			return arguments[index];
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
		/// 取 lambda 的参数名
		/// </summary>
		private static string[] GetLambdaParameterNames(string argument)
		{
			var result = new List<string>();
			if (string.IsNullOrEmpty(argument)) return result.ToArray();

			int arrow = GetLambdaArrowOffset(argument);
			if (arrow < 0) return result.ToArray();

			string head = argument.Substring(0, arrow).Trim();
			if (head.StartsWith("(", StringComparison.Ordinal) && head.EndsWith(")", StringComparison.Ordinal))
			{
				head = head.Substring(1, head.Length - 2);
			}
			foreach (string part in head.Split(','))
			{
				string name = part.Trim();
				if (name.Length == 0) continue;
				int space = name.LastIndexOf(' ');
				if (space >= 0) name = name.Substring(space + 1).Trim();
				result.Add(name);
			}
			return result.ToArray();
		}

		/// <summary>
		/// 取 lambda 的参数个数
		/// </summary>
		private static int GetLambdaParameterCount(string argument)
		{
			string[] names = GetLambdaParameterNames(argument);
			return names.Length == 0 ? -1 : names.Length;
		}

		/// <summary>
		/// 取 lambda 箭头的位置（没有箭头时返回 -1）
		/// </summary>
		private static int GetLambdaArrowOffset(string argument)
		{
			if (string.IsNullOrEmpty(argument)) return -1;
			int depth = 0;
			for (int i = 0; i + 1 < argument.Length; i++)
			{
				char c = argument[i];
				if (c == '"' || c == '\'')
				{
					i = SkipString(argument, i) - 1;
					continue;
				}
				if (c == '(' || c == '[' || c == '{') { depth++; continue; }
				if (c == ')' || c == ']' || c == '}') { depth--; continue; }
				if (depth != 0) continue;
				if (c == '=' && argument[i + 1] == '>') return i;
			}
			return -1;
		}

		/// <summary>
		/// 取 lambda 的表达式部分的起始位置（没有箭头时返回 -1）
		/// </summary>
		private static int GetLambdaBodyOffset(string argument)
		{
			int arrow = GetLambdaArrowOffset(argument);
			return arrow < 0 ? -1 : arrow + 2;
		}

		#endregion
	}
}
