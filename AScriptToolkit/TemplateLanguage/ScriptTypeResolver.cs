using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>把脚本中书写的类型名解析为 CLR 类型，用于成员补全</para>
	/// <para>除了常见的内置类型与泛型容器，还能解析当前项目引用的程序集中的类型</para>
	/// </summary>
	public static class ScriptTypeResolver
	{
		private static readonly Dictionary<string, Type> _simpleTypes = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
		{
			{ "string", typeof(string) },
			{ "bool", typeof(bool) },
			{ "char", typeof(char) },
			{ "byte", typeof(byte) },
			{ "sbyte", typeof(sbyte) },
			{ "short", typeof(short) },
			{ "ushort", typeof(ushort) },
			{ "int", typeof(int) },
			{ "uint", typeof(uint) },
			{ "long", typeof(long) },
			{ "ulong", typeof(ulong) },
			{ "float", typeof(float) },
			{ "double", typeof(double) },
			{ "decimal", typeof(decimal) },
			{ "object", typeof(object) },
			{ "DateTime", typeof(DateTime) },
			{ "TimeSpan", typeof(TimeSpan) },
			{ "Guid", typeof(Guid) },
			{ "Version", typeof(Version) },
			{ "Math", typeof(Math) },
			{ "Convert", typeof(Convert) },
			{ "Console", typeof(Console) },
			{ "Exception", typeof(Exception) },
			{ "ArgumentException", typeof(ArgumentException) },
			{ "ArgumentNullException", typeof(ArgumentNullException) },
			{ "FormatException", typeof(FormatException) },
			{ "InvalidOperationException", typeof(InvalidOperationException) },
			{ "NotImplementedException", typeof(NotImplementedException) },
			{ "Task", typeof(System.Threading.Tasks.Task) },
			{ "Thread", typeof(System.Threading.Thread) },
			{ "ExpandoObject", typeof(System.Dynamic.ExpandoObject) },
			{ "EventArgs", typeof(EventArgs) },
		};

		/// <summary>
		/// 泛型容器的类型参数个数
		/// </summary>
		private static readonly Dictionary<string, int> _genericArity = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
		{
			{ "List", 1 },
			{ "IList", 1 },
			{ "ICollection", 1 },
			{ "IEnumerable", 1 },
			{ "IList`1", 1 },
			{ "HashSet", 1 },
			{ "ISet", 1 },
			{ "Dictionary", 2 },
			{ "IDictionary", 2 },
			{ "SortedDictionary", 2 },
			{ "Queue", 1 },
			{ "Stack", 1 },
			{ "Tuple", 2 },
			{ "KeyValuePair", 2 },
			{ "Nullable", 1 },
		};

		/// <summary>
		/// 尝试把脚本中的类型名解析为 CLR 类型
		/// </summary>
		/// <param name="typeName">类型名，可以带泛型参数，例如 List&lt;string&gt;</param>
		/// <returns>解析失败返回 null</returns>
		public static Type Resolve(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string name = typeName.Trim();
			if (name.Length == 0) return null;

			int lt = name.IndexOf('<');
			if (lt > 0 && name.EndsWith(">", StringComparison.Ordinal))
			{
				string bare = name.Substring(0, lt).Trim();
				string argsText = name.Substring(lt + 1, name.Length - lt - 2);
				var args = SplitGenericArguments(argsText);
				if (args.Count == 0) return null;

				Type[] resolvedArgs = new Type[args.Count];
				for (int i = 0; i < args.Count; i++)
				{
					resolvedArgs[i] = Resolve(args[i]) ?? typeof(object);
				}
				return ResolveGeneric(bare, resolvedArgs);
			}
			if (name.IndexOf('<') >= 0) return null;

			Type simple;
			if (_simpleTypes.TryGetValue(name, out simple)) return simple;

			// 已知的泛型容器（未指定类型参数时按最常见的形态处理）
			switch (name.ToLowerInvariant())
			{
				case "list":
				case "ilist":
				case "ienumerable":
				case "icollection":
					return typeof(List<>);
				case "hashset":
					return typeof(HashSet<>);
				case "dictionary":
				case "idictionary":
					return typeof(Dictionary<,>);
				case "array":
					return typeof(Array);
				case "delegate":
					return typeof(Delegate);
			}

			// 当前项目引用的程序集中的类型（支持 System.Text.StringBuilder 这样的完整名称）
			return TemplateProjectInfo.ResolveType(name);
		}

		/// <summary>
		/// 是否是已知的类型名（用于区分变量与类型）
		/// </summary>
		public static bool IsKnownTypeName(string typeName)
		{
			return Resolve(typeName) != null;
		}

		/// <summary>
		/// 基本类型的关键字别名（与 C# 一致）
		/// </summary>
		private static readonly Dictionary<Type, string> _primitiveAliases = new Dictionary<Type, string>
		{
			{ typeof(bool), "bool" },
			{ typeof(byte), "byte" },
			{ typeof(sbyte), "sbyte" },
			{ typeof(short), "short" },
			{ typeof(ushort), "ushort" },
			{ typeof(int), "int" },
			{ typeof(uint), "uint" },
			{ typeof(long), "long" },
			{ typeof(ulong), "ulong" },
			{ typeof(float), "float" },
			{ typeof(double), "double" },
			{ typeof(decimal), "decimal" },
			{ typeof(char), "char" },
			{ typeof(string), "string" },
		};

		/// <summary>
		/// <para>获取类型的完整显示名称</para>
		/// <para>基本类型显示为「int（System.Int32）」，泛型类型显示为「System.Collections.Generic.List&lt;Order&gt;」</para>
		/// <para>泛型参数优先使用脚本中书写的名字，解析不出来时保留原样</para>
		/// </summary>
		/// <param name="type">类型</param>
		/// <param name="written">脚本中书写的类型表达式，例如 List&lt;Order&gt;</param>
		public static string GetTypeDisplayName(Type type, string written)
		{
			if (type == null) return null;

			if (type.IsArray)
			{
				string element = GetTypeDisplayName(type.GetElementType(), null);
				return element + "[]";
			}

			string alias;
			if (_primitiveAliases.TryGetValue(type, out alias))
			{
				return alias + "（" + type.FullName + "）";
			}

			if (type.IsGenericType)
			{
				Type definition = type.GetGenericTypeDefinition();
				string name = definition.FullName ?? definition.Name;
				int tick = name.IndexOf('`');
				if (tick > 0) name = name.Substring(0, tick);

				string[] writtenArgs = GetWrittenGenericArguments(written);
				Type[] args = type.GetGenericArguments();
				var parts = new List<string>();
				for (int i = 0; i < args.Length; i++)
				{
					string part;
					if (writtenArgs != null && i < writtenArgs.Length)
					{
						Type writtenType = Resolve(writtenArgs[i]);
						part = writtenType != null
							? GetTypeDisplayName(writtenType, writtenArgs[i])
							: writtenArgs[i];
					}
					else
					{
						part = GetTypeDisplayName(args[i], null);
					}
					parts.Add(part);
				}
				return name + "<" + string.Join(", ", parts) + ">";
			}

			return type.FullName ?? type.Name;
		}

		/// <summary>
		/// <para>取出类型表达式中书写的泛型参数</para>
		/// <para>例如 List&lt;Order&gt; 得到 ["Order"]，Dictionary&lt;string,int&gt; 得到 ["string", "int"]</para>
		/// </summary>
		/// <param name="written">类型表达式</param>
		public static string[] GetWrittenGenericArguments(string written)
		{
			if (string.IsNullOrEmpty(written)) return null;
			int lt = written.IndexOf('<');
			if (lt < 0 || !written.EndsWith(">", StringComparison.Ordinal)) return null;
			string argsText = written.Substring(lt + 1, written.Length - lt - 2);
			var args = SplitGenericArguments(argsText);
			return args.Count == 0 ? null : args.ToArray();
		}

		/// <summary>
		/// 获取泛型容器的元素类型（例如 List&lt;Order&gt; 的 Order、Order[] 的 Order）
		/// </summary>
		/// <param name="typeName">类型名</param>
		/// <returns>不是泛型容器时返回 null</returns>
		public static string GetElementTypeName(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string name = typeName.Trim();
			if (name.EndsWith("[]", StringComparison.Ordinal))
			{
				string element = name.Substring(0, name.Length - 2).Trim();
				return element.Length == 0 ? null : element;
			}
			string[] args = GetWrittenGenericArguments(name);
			if (args == null || args.Length == 0) return null;
			return args[0];
		}

		private static Type ResolveGeneric(string bare, Type[] args)
		{
			int arity;
			if (!_genericArity.TryGetValue(bare, out arity)) return null;
			if (arity != args.Length) return null;

			switch (bare.ToLowerInvariant())
			{
				case "list": return typeof(List<>).MakeGenericType(args);
				case "ilist": return typeof(IList<>).MakeGenericType(args);
				case "icollection": return typeof(ICollection<>).MakeGenericType(args);
				case "ienumerable": return typeof(IEnumerable<>).MakeGenericType(args);
				case "hashset": return typeof(HashSet<>).MakeGenericType(args);
				case "iset": return typeof(ISet<>).MakeGenericType(args);
				case "dictionary": return typeof(Dictionary<,>).MakeGenericType(args);
				case "idictionary": return typeof(IDictionary<,>).MakeGenericType(args);
				case "sorteddictionary": return typeof(SortedDictionary<,>).MakeGenericType(args);
				case "queue": return typeof(Queue<>).MakeGenericType(args);
				case "stack": return typeof(Stack<>).MakeGenericType(args);
				case "nullable": return typeof(Nullable<>).MakeGenericType(args);
			}
			return null;
		}

		private static List<string> SplitGenericArguments(string text)
		{
			var result = new List<string>();
			int depth = 0;
			int start = 0;
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '<') depth++;
				else if (c == '>') depth--;
				else if (c == ',' && depth == 0)
				{
					result.Add(text.Substring(start, i - start));
					start = i + 1;
				}
			}
			result.Add(text.Substring(start));
			return result;
		}

		/// <summary>
		/// 获取类型的成员（实例成员与静态成员）
		/// </summary>
		public static IEnumerable<MemberInfoEntry> GetMembers(Type type)
		{
			foreach (var member in GetInstanceMembers(type)) yield return member;
			foreach (var member in GetStaticMembers(type)) yield return member;
		}

		/// <summary>
		/// 获取类型的静态成员（静态属性、静态方法、静态字段）
		/// </summary>
		/// <param name="type"></param>
		public static IEnumerable<MemberInfoEntry> GetStaticMembers(Type type)
		{
			if (type == null) yield break;

			const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
			foreach (var method in type.GetMethods(flags))
			{
				if (method.IsSpecialName) continue;
				yield return new MemberInfoEntry(method.Name, method.ReturnType, MemberInfoEntryKind.Method,
					Describe(method), TemplateProjectInfo.GetMemberSummary(type, method));
			}
			foreach (var property in type.GetProperties(flags))
			{
				yield return new MemberInfoEntry(property.Name, property.PropertyType, MemberInfoEntryKind.Property,
					Describe(property, type), TemplateProjectInfo.GetMemberSummary(type, property));
			}
			foreach (var field in type.GetFields(flags))
			{
				if (field.IsSpecialName) continue;
				yield return new MemberInfoEntry(field.Name, field.FieldType, MemberInfoEntryKind.Property,
					Describe(field), TemplateProjectInfo.GetMemberSummary(type, field));
			}
		}

		/// <summary>
		/// 获取类型的实例成员（属性、方法、字段）
		/// </summary>
		/// <param name="type"></param>
		public static IEnumerable<MemberInfoEntry> GetInstanceMembers(Type type)
		{
			if (type == null) yield break;

			const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
			foreach (var method in type.GetMethods(flags))
			{
				if (method.IsSpecialName) continue;
				yield return new MemberInfoEntry(method.Name, method.ReturnType, MemberInfoEntryKind.Method,
					Describe(method), TemplateProjectInfo.GetMemberSummary(type, method));
			}
			foreach (var property in type.GetProperties(flags))
			{
				yield return new MemberInfoEntry(property.Name, property.PropertyType, MemberInfoEntryKind.Property,
					Describe(property, type), TemplateProjectInfo.GetMemberSummary(type, property));
			}
			foreach (var field in type.GetFields(flags))
			{
				if (field.IsSpecialName) continue;
				yield return new MemberInfoEntry(field.Name, field.FieldType, MemberInfoEntryKind.Property,
					Describe(field), TemplateProjectInfo.GetMemberSummary(type, field));
			}
		}

		/// <summary>
		/// <para>获取类型的可写实例属性</para>
		/// <para>对象初始化器中只能给属性赋值（字段不能赋值），因此只返回有公开 setter 的属性，</para>
		/// <para>索引器（this[...]）不算属性</para>
		/// </summary>
		/// <param name="type"></param>
		public static IEnumerable<MemberInfoEntry> GetWritableProperties(Type type)
		{
			if (type == null) yield break;

			const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
			foreach (var property in type.GetProperties(flags))
			{
				if (property.GetIndexParameters().Length > 0) continue;
				if (property.GetSetMethod(false) == null) continue;
				yield return new MemberInfoEntry(property.Name, property.PropertyType, MemberInfoEntryKind.Property,
					Describe(property, type), TemplateProjectInfo.GetMemberSummary(type, property));
			}
		}

		/// <summary>
		/// 获取类型的内部类型（嵌套类）
		/// </summary>
		/// <param name="type"></param>
		public static IEnumerable<MemberInfoEntry> GetNestedTypes(Type type)
		{
			if (type == null) yield break;
			foreach (Type nested in type.GetNestedTypes(BindingFlags.Public))
			{
				string full = nested.FullName ?? nested.Name;
				yield return new MemberInfoEntry(nested.Name, nested, MemberInfoEntryKind.Type,
					"类型 " + full.Replace('+', '.'), TemplateProjectInfo.GetTypeSummary(nested));
			}
		}

		#region 扩展方法

		private static readonly Dictionary<string, List<MethodInfo>> _extensionMethodsByNamespace =
			new Dictionary<string, List<MethodInfo>>(StringComparer.Ordinal);

		private static readonly object _extensionSync = new object();

		/// <summary>
		/// <para>获取某个命名空间中定义的扩展方法</para>
		/// <para>扩展方法定义在静态类中，第一个参数是扩展的目标类型</para>
		/// </summary>
		/// <param name="ns">命名空间</param>
		public static IReadOnlyList<MethodInfo> GetExtensionMethods(string ns)
		{
			if (string.IsNullOrEmpty(ns)) return new MethodInfo[0];
			// 按项目范围缓存：不同项目里可能有同名的命名空间，其中的扩展方法并不相同
			string key = TemplateProjectInfo.CurrentScopeKey + "|" + ns;
			lock (_extensionSync)
			{
				List<MethodInfo> list;
				if (_extensionMethodsByNamespace.TryGetValue(key, out list)) return list;

				list = new List<MethodInfo>();
				foreach (Type type in TemplateProjectInfo.GetClrTypesInNamespace(ns))
				{
					if (type == null) continue;
					// 扩展方法所在的类必须是静态类
					if (!type.IsAbstract || !type.IsSealed) continue;
					foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
					{
						if (!method.IsDefined(typeof(ExtensionAttribute), false)) continue;
						list.Add(method);
					}
				}
				_extensionMethodsByNamespace[key] = list;
				return list;
			}
		}

		/// <summary>
		/// <para>获取适用于指定类型的扩展方法</para>
		/// <para>只查找给定命名空间中的扩展方法（通常是模板中已 using 的命名空间）</para>
		/// </summary>
		/// <param name="targetType">扩展的目标类型</param>
		/// <param name="namespaces">命名空间</param>
		public static IEnumerable<MemberInfoEntry> GetExtensionMethods(Type targetType, IEnumerable<string> namespaces)
		{
			return GetExtensionMethods(targetType, namespaces, null);
		}

		/// <summary>
		/// <para>获取适用于指定类型的扩展方法</para>
		/// <para>elementTypeName 是脚本中书写的元素类型名（例如 List&lt;Order&gt; 中的 Order），</para>
		/// <para>项目自身的类型在 VS 中无法加载为程序集，只能用书写的名字来显示</para>
		/// </summary>
		public static IEnumerable<MemberInfoEntry> GetExtensionMethods(Type targetType, IEnumerable<string> namespaces, string elementTypeName)
		{
			if (targetType == null || namespaces == null) yield break;
			foreach (string ns in namespaces)
			{
				foreach (MethodInfo method in GetExtensionMethods(ns))
				{
					ParameterInfo[] parameters = method.GetParameters();
					if (parameters.Length == 0) continue;
					if (!IsApplicable(parameters[0].ParameterType, targetType)) continue;

					// 泛型方法要闭合之后，返回类型才是具体的类型
					// 例如 OrderByDescending 的返回类型 IOrderedEnumerable<TSource> 才能确定是 IOrderedEnumerable<Order>
					MethodInfo closed = CloseGenericMethod(method, targetType);
					yield return new MemberInfoEntry(closed.Name, closed.ReturnType, MemberInfoEntryKind.ExtensionMethod,
						DescribeExtensionMethod(method, targetType, elementTypeName), TemplateProjectInfo.GetMemberSummary(closed.DeclaringType, closed));
				}
			}
		}

		/// <summary>
		/// <para>闭合泛型方法</para>
		/// <para>方法的泛型参数用目标类型的元素类型填充，得到具体的返回类型</para>
		/// </summary>
		private static MethodInfo CloseGenericMethod(MethodInfo method, Type targetType)
		{
			if (method == null || !method.IsGenericMethodDefinition) return method;
			Type[] arguments = method.GetGenericArguments();
			Type elementType = GetElementType(targetType);
			var closed = new Type[arguments.Length];
			for (int i = 0; i < arguments.Length; i++)
			{
				closed[i] = elementType ?? typeof(object);
			}
			try
			{
				return method.MakeGenericMethod(closed);
			}
			catch (Exception)
			{
				return method;
			}
		}

		/// <summary>
		/// 获取集合类型的元素类型
		/// </summary>
		private static Type GetElementType(Type type)
		{
			if (type == null) return null;
			if (type.IsArray) return type.GetElementType();
			if (type.IsGenericType)
			{
				Type[] arguments = type.GetGenericArguments();
				if (arguments.Length == 1 && !arguments[0].IsGenericParameter) return arguments[0];
			}
			try
			{
				foreach (Type item in type.GetInterfaces())
				{
					if (!item.IsGenericType) continue;
					if (item.GetGenericTypeDefinition() != typeof(IEnumerable<>)) continue;
					return item.GetGenericArguments()[0];
				}
			}
			catch (Exception)
			{
				// 忽略无法读取的类型
			}
			return null;
		}

		/// <summary>
		/// <para>判断扩展方法的第一个参数是否适用于目标类型</para>
		/// <para>泛型集合（例如 IEnumerable&lt;T&gt;）按其非泛型接口来判断</para>
		/// </summary>
		private static bool IsApplicable(Type parameterType, Type targetType)
		{
			if (parameterType == null || targetType == null) return false;
			if (!parameterType.ContainsGenericParameters) return parameterType.IsAssignableFrom(targetType);
			if (targetType.ContainsGenericParameters) return false;
			if (!parameterType.IsGenericType) return false;

			Type definition = parameterType.GetGenericTypeDefinition();
			if (definition == typeof(IEnumerable<>)) return typeof(System.Collections.IEnumerable).IsAssignableFrom(targetType);
			if (definition == typeof(ICollection<>)) return typeof(System.Collections.ICollection).IsAssignableFrom(targetType);
			if (definition == typeof(IList<>)) return typeof(System.Collections.IList).IsAssignableFrom(targetType);
			if (definition == typeof(IReadOnlyCollection<>)) return typeof(System.Collections.IEnumerable).IsAssignableFrom(targetType);
			if (definition == typeof(IReadOnlyList<>)) return typeof(System.Collections.IEnumerable).IsAssignableFrom(targetType);
			if (definition == typeof(List<>)) return typeof(System.Collections.IList).IsAssignableFrom(targetType);
			if (definition == typeof(Dictionary<,>)) return typeof(System.Collections.IDictionary).IsAssignableFrom(targetType);
			if (definition == typeof(HashSet<>)) return targetType.IsGenericType
				&& targetType.GetGenericTypeDefinition() == typeof(HashSet<>);
			return false;
		}

		#endregion

		private static string Describe(System.Reflection.MethodInfo method)
		{
			var pars = method.GetParameters().Select(p => GetShortTypeName(p.ParameterType) + " " + p.Name);
			string declaring = GetClassShortName(method.DeclaringType);
			string prefix = string.IsNullOrEmpty(declaring) ? string.Empty : declaring + ".";
			return GetShortTypeName(method.ReturnType) + " " + prefix + method.Name + "(" + string.Join(", ", pars) + ")";
		}

		/// <summary>
		/// <para>描述扩展方法的签名</para>
		/// <para>只把能够推断出来的泛型参数（例如元素类型）替换为具体类型，其余保留原名</para>
		/// </summary>
		private static string DescribeExtensionMethod(MethodInfo method, Type targetType, string elementTypeName)
		{
			var map = new Dictionary<string, string>();
			Type[] openArguments = method.GetGenericArguments();
			if (openArguments.Length > 0)
			{
				string element = elementTypeName;
				if (string.IsNullOrEmpty(element))
				{
					Type elementType = GetElementType(targetType);
					if (elementType != null) element = GetShortTypeName(elementType);
				}
				if (!string.IsNullOrEmpty(element)) map[openArguments[0].Name] = element;
			}

			string returnText = FormatType(method.ReturnType, map);
			var pars = method.GetParameters().Select(p => FormatType(p.ParameterType, map) + " " + p.Name);
			return returnText + " " + method.Name + "(" + string.Join(", ", pars) + ")";
		}

		/// <summary>
		/// <para>格式化类型，泛型参数可以用 map 中的实际类型替换</para>
		/// <para>无法替换的泛型参数保留原名，例如 Func&lt;Order, TKey&gt;</para>
		/// </summary>
		private static string FormatType(Type type, Dictionary<string, string> map)
		{
			if (type == null) return "?";
			if (type.IsGenericParameter)
			{
				string actual;
				if (map != null && map.TryGetValue(type.Name, out actual)) return actual;
				return type.Name;
			}
			if (type.IsArray) return FormatType(type.GetElementType(), map) + "[]";
			if (type.IsGenericType)
			{
				string name = type.Name;
				int tick = name.IndexOf('`');
				if (tick > 0) name = name.Substring(0, tick);
				Type[] arguments = type.GetGenericArguments();
				var parts = new List<string>();
				foreach (Type argument in arguments) parts.Add(FormatType(argument, map));
				return name + "<" + string.Join(", ", parts) + ">";
			}
			return GetShortTypeName(type);
		}

		/// <summary>
		/// <para>类型的简短名称，用于成员签名</para>
		/// <para>基本类型使用别名（int、string），泛型类型使用 List&lt;Order&gt; 这样的写法</para>
		/// </summary>
		private static string GetShortTypeName(Type type)
		{
			if (type == null) return "?";
			if (type.IsArray) return GetShortTypeName(type.GetElementType()) + "[]";
			string alias;
			if (_primitiveAliases.TryGetValue(type, out alias)) return alias;
			if (type.IsGenericType)
			{
				string name = type.Name;
				int tick = name.IndexOf('`');
				if (tick > 0) name = name.Substring(0, tick);
				Type[] arguments = type.GetGenericArguments();
				var parts = new List<string>();
				foreach (Type argument in arguments) parts.Add(GetShortTypeName(argument));
				return name + "<" + string.Join(", ", parts) + ">";
			}
			return type.Name;
		}

		private static string Describe(PropertyInfo property, Type declaringType)
		{
			string accessor = property.CanRead ? "get; " : string.Empty;
			if (property.CanWrite) accessor += "set; ";
			return GetShortTypeName(property.PropertyType) + " " + GetClassShortName(declaringType) + "."
				+ property.Name + " { " + accessor + "}";
		}

		private static string Describe(FieldInfo field)
		{
			return GetShortTypeName(field.FieldType) + " " + field.Name;
		}

		/// <summary>
		/// <para>类型的短名称（不含命名空间与泛型参数），例如 Order、List</para>
		/// <para>属性的说明里用它标出属性属于哪个类：string Order.OrderNo</para>
		/// </summary>
		private static string GetClassShortName(Type type)
		{
			if (type == null) return string.Empty;
			string name = type.Name;
			int tick = name.IndexOf('`');
			if (tick > 0) name = name.Substring(0, tick);
			return name;
		}
	}

	/// <summary>
	/// 成员的种类
	/// </summary>
	public enum MemberInfoEntryKind
	{
		Method = 0,
		Property = 1,
		Field = 2,
		/// <summary>内部（嵌套）类型</summary>
		Type = 3,
		/// <summary>扩展方法</summary>
		ExtensionMethod = 4,
	}

	/// <summary>
	/// 反射得到的成员信息
	/// </summary>
	public sealed class MemberInfoEntry
	{
		public string Name { get; private set; }
		public Type Type { get; private set; }
		public MemberInfoEntryKind Kind { get; private set; }
		public string Description { get; private set; }

		/// <summary>注释（来自 XML 文档），没有注释时为 null</summary>
		public string Summary { get; private set; }

		public MemberInfoEntry(string name, Type type, MemberInfoEntryKind kind, string description, string summary)
		{
			this.Name = name;
			this.Type = type;
			this.Kind = kind;
			this.Description = description;
			this.Summary = summary;
		}
	}
}
