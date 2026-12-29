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
			{ "IQueryable", 1 },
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
				case "keyvaluepair": return typeof(KeyValuePair<,>).MakeGenericType(args);
				case "iqueryable": return typeof(System.Linq.IQueryable<>).MakeGenericType(args);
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

		private static readonly Dictionary<string, ExtensionCacheEntry> _extensionMethodsByNamespace =
			new Dictionary<string, ExtensionCacheEntry>(StringComparer.Ordinal);

		private static readonly object _extensionSync = new object();

		/// <summary>
		/// <para>扩展方法的缓存项</para>
		/// <para>记录缓存时的 CLR 类型数据版本：扫描结果更新之后缓存的内容就过期了</para>
		/// </summary>
		private sealed class ExtensionCacheEntry
		{
			/// <summary>缓存时的 CLR 类型数据版本</summary>
			public int Version;

			/// <summary>缓存的扩展方法</summary>
			public List<MethodInfo> Methods = new List<MethodInfo>();
		}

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
			int version = TemplateProjectInfo.ClrTypesVersion;
			lock (_extensionSync)
			{
				ExtensionCacheEntry entry;
				if (_extensionMethodsByNamespace.TryGetValue(key, out entry) && entry.Version == version)
				{
					return entry.Methods;
				}

				var list = new List<MethodInfo>();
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
				// 空结果不缓存：扫描还没有完成时拿到空结果很常见，
				// 缓存下来就会一直生效，扫描完成之后扩展方法仍然不出现
				if (list.Count > 0)
				{
					_extensionMethodsByNamespace[key] = new ExtensionCacheEntry { Version = version, Methods = list };
				}
				else
				{
					_extensionMethodsByNamespace.Remove(key);
				}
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
					var entry = new MemberInfoEntry(closed.Name, closed.ReturnType, MemberInfoEntryKind.ExtensionMethod,
						DescribeExtensionMethod(method, targetType, elementTypeName), TemplateProjectInfo.GetMemberSummary(closed.DeclaringType, closed));
					// 元素是匿名类型时，返回类型要保留书写的名字（例如 List<'a>）
					entry.TypeName = GetExtensionMethodTypeName(method, targetType, elementTypeName);
					// 第一个参数的类型用来判断扩展方法与目标类型的匹配程度
					entry.ParameterType = closed.GetParameters()[0].ParameterType;
					yield return entry;
				}
			}
		}

		/// <summary>
		/// <para>获取适用于指定类型的扩展方法（方法本身）</para>
		/// <para>用于分析调用语句中参数的类型（例如委托类型的参数）</para>
		/// </summary>
		/// <param name="targetType">扩展的目标类型</param>
		/// <param name="namespaces">命名空间</param>
		public static IEnumerable<MethodInfo> GetApplicableExtensionMethods(Type targetType,
			IEnumerable<string> namespaces)
		{
			if (targetType == null || namespaces == null) yield break;
			foreach (string ns in namespaces)
			{
				foreach (MethodInfo method in GetExtensionMethods(ns))
				{
					ParameterInfo[] parameters = method.GetParameters();
					if (parameters.Length == 0) continue;
					if (!IsApplicable(parameters[0].ParameterType, targetType)) continue;
					// 泛型方法要闭合之后，参数的类型才是具体的类型
					yield return CloseGenericMethod(method, targetType);
				}
			}
		}

		/// <summary>
		/// <para>获取适用于指定类型的扩展方法（方法的定义，泛型参数还没有闭合）</para>
		/// <para>推断泛型方法的类型参数时需要方法的定义：</para>
		/// <para>闭合之后类型参数已经固定（例如 Select 的 TResult 变成了元素类型）</para>
		/// </summary>
		/// <param name="targetType">扩展的目标类型</param>
		/// <param name="namespaces">命名空间</param>
		public static IEnumerable<MethodInfo> GetApplicableExtensionMethodDefinitions(Type targetType,
			IEnumerable<string> namespaces)
		{
			if (targetType == null || namespaces == null) yield break;
			foreach (string ns in namespaces)
			{
				foreach (MethodInfo method in GetExtensionMethods(ns))
				{
					ParameterInfo[] parameters = method.GetParameters();
					if (parameters.Length == 0) continue;
					if (!IsApplicable(parameters[0].ParameterType, targetType)) continue;
					yield return method;
				}
			}
		}

		/// <summary>
		/// <para>按类型名查找适用于该类型的扩展方法</para>
		/// <para>项目自身的类型在 VS 中可能无法加载为程序集（加载失败时没有 CLR 类型），</para>
		/// <para>这时按扩展方法第一个参数的类型来匹配，同样能给出扩展方法：</para>
		/// <para>参数的类型名与目标类型名相同就适用；</para>
		/// <para>参数是集合类型（IEnumerable&lt;T&gt; 等）时，只要目标是集合类型就适用</para>
		/// </summary>
		/// <param name="typeName">脚本中书写的类型名（例如 Order、List&lt;Order&gt;）</param>
		/// <param name="elementTypeName">元素类型名（例如 List&lt;Order&gt; 中的 Order）</param>
		/// <param name="namespaces">可见的命名空间</param>
		public static IEnumerable<MemberInfoEntry> GetExtensionMethodsByTypeName(string typeName,
			string elementTypeName, IEnumerable<string> namespaces)
		{
			if (namespaces == null) yield break;
			string target = GetTypeNameForMatch(elementTypeName ?? typeName);
			if (string.IsNullOrEmpty(target)) yield break;
			bool collection = IsCollectionTypeName(typeName) || IsCollectionTypeName(elementTypeName);

			foreach (string ns in namespaces)
			{
				foreach (MethodInfo method in GetExtensionMethods(ns))
				{
					ParameterInfo[] parameters = method.GetParameters();
					if (parameters.Length == 0) continue;
					Type parameterType = parameters[0].ParameterType;
					if (!IsApplicableByName(parameterType, target, collection)) continue;

					yield return new MemberInfoEntry(method.Name, method.ReturnType, MemberInfoEntryKind.ExtensionMethod,
						DescribeExtensionMethod(method, null, elementTypeName), TemplateProjectInfo.GetMemberSummary(method.DeclaringType, method))
					{
						TypeName = GetExtensionMethodTypeName(method, null, elementTypeName),
					};
				}
			}
		}

		/// <summary>
		/// <para>按类型名判断扩展方法是否适用于目标类型</para>
		/// </summary>
		/// <param name="parameterType">扩展方法第一个参数的类型</param>
		/// <param name="target">目标类型名</param>
		/// <param name="collection">目标是否是集合类型</param>
		private static bool IsApplicableByName(Type parameterType, string target, bool collection)
		{
			if (parameterType == null) return false;

			// 集合类型（IEnumerable<T>、ICollection<T> 等）：目标是集合时适用
			if (parameterType.IsGenericType && IsCollectionDefinition(parameterType.GetGenericTypeDefinition()))
			{
				return collection;
			}

			string parameterName = GetTypeNameForMatch(parameterType);
			if (string.IsNullOrEmpty(parameterName)) return false;
			return string.Equals(parameterName, target, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// <para>是否是集合类型的定义</para>
		/// </summary>
		/// <param name="definition">泛型类型定义</param>
		private static bool IsCollectionDefinition(Type definition)
		{
			if (definition == null) return false;
			if (definition == typeof(IEnumerable<>)) return true;
			if (definition == typeof(ICollection<>)) return true;
			if (definition == typeof(IList<>)) return true;
			if (definition == typeof(IReadOnlyCollection<>)) return true;
			if (definition == typeof(IReadOnlyList<>)) return true;
			if (definition == typeof(List<>)) return true;
			if (definition == typeof(HashSet<>)) return true;
			if (definition == typeof(Dictionary<,>)) return true;
			return false;
		}

		/// <summary>
		/// <para>脚本中书写的类型名是否是集合类型</para>
		/// <para>例如 List&lt;Order&gt;、IEnumerable&lt;Order&gt;、Order[] 都是集合</para>
		/// </summary>
		/// <param name="typeName">脚本中书写的类型名</param>
		private static bool IsCollectionTypeName(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return false;
			string name = typeName.Trim();
			if (name.EndsWith("[]", StringComparison.Ordinal)) return true;
			int index = name.IndexOf('<');
			if (index <= 0) return false;
			string definition = name.Substring(0, index);
			return definition == "List" || definition == "IList" || definition == "ICollection"
				|| definition == "IEnumerable" || definition == "IReadOnlyList" || definition == "IReadOnlyCollection"
				|| definition == "HashSet" || definition == "Dictionary" || definition == "Queue" || definition == "Stack";
		}

		/// <summary>
		/// <para>取得用于匹配的类型名</para>
		/// <para>泛型类型取元素类型（List&lt;Order&gt; 与 IEnumerable&lt;Order&gt; 都得到 Order），</para>
		/// <para>类型名中带泛型参数时取第一个类型参数</para>
		/// </summary>
		/// <param name="type">类型</param>
		private static string GetTypeNameForMatch(Type type)
		{
			if (type == null) return null;
			if (type.IsArray) return GetTypeNameForMatch(type.GetElementType());
			if (type.IsGenericType)
			{
				Type[] arguments = type.GetGenericArguments();
				if (arguments.Length == 1 && !arguments[0].IsGenericParameter)
				{
					return GetTypeNameForMatch(arguments[0]);
				}
			}
			return type.Name;
		}

		/// <summary>
		/// <para>取得用于匹配的类型名（脚本中书写的名字）</para>
		/// <para>例如 List&lt;Order&gt; 得到 Order</para>
		/// </summary>
		/// <param name="typeName">脚本中书写的类型名</param>
		private static string GetTypeNameForMatch(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string name = typeName.Trim();
			int index = name.IndexOf('<');
			if (index > 0)
			{
				string element = name.Substring(index + 1);
				int end = element.IndexOf('>');
				if (end > 0) element = element.Substring(0, end);
				int comma = element.IndexOf(',');
				if (comma > 0) element = element.Substring(0, comma);
				element = element.Trim();
				if (element.Length > 0) name = element;
			}

			// 脚本中写的是 int、string 这样的别名，比较时要用 CLR 中的名字（Int32、String）
			Type simple;
			if (_simpleTypes.TryGetValue(name, out simple)) return simple.Name;
			return name;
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
		/// <para>取类型在脚本中书写的名字</para>
		/// <para>基本类型用脚本中的写法（int、string 等），</para>
		/// <para>泛型类型带上类型参数（例如 List&lt;Order&gt;）</para>
		/// </summary>
		/// <param name="type">类型</param>
		public static string GetWrittenTypeName(Type type)
		{
			if (type == null) return null;
			if (type.IsArray)
			{
				string element = GetWrittenTypeName(type.GetElementType());
				return element == null ? null : element + "[]";
			}

			string alias;
			if (_primitiveAliases.TryGetValue(type, out alias)) return alias;

			if (type.IsGenericType)
			{
				string name = type.Name;
				int tick = name.IndexOf('`');
				if (tick > 0) name = name.Substring(0, tick);
				Type[] arguments = type.GetGenericArguments();
				var parts = new List<string>();
				foreach (Type argument in arguments)
				{
					string part = GetWrittenTypeName(argument);
					parts.Add(part ?? argument.Name);
				}
				return name + "<" + string.Join(", ", parts) + ">";
			}

			return type.Name;
		}

		/// <summary>
		/// <para>取字面量的类型</para>
		/// <para>字符串（单引号与双引号一样表示字符串）、数值、布尔值；</para>
		/// <para>不是字面量时返回 null</para>
		/// </summary>
		/// <param name="text">字面量的文本</param>
		public static Type GetLiteralClrType(string text)
		{
			if (string.IsNullOrEmpty(text)) return null;
			string value = text.Trim();
			if (value.Length == 0) return null;
			if (value == "true" || value == "false") return typeof(bool);
			if (value == "null") return null;
			// 字符串：单引号与双引号一样表示字符串（AScript 中没有字符字面量）
			if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
			{
				return typeof(string);
			}
			return GetNumericLiteralClrType(value);
		}

		/// <summary>
		/// <para>取成员访问中点号前面的字面量的类型</para>
		/// <para>例如 "abc". 中的字符串、10. 中的数字；点号前面不是字面量时返回 null</para>
		/// </summary>
		/// <param name="text">脚本文本</param>
		/// <param name="dot">点号的位置</param>
		/// <param name="limit">文本的起点</param>
		public static Type GetLiteralQualifierType(string text, int dot, int limit)
		{
			if (string.IsNullOrEmpty(text) || dot < 0) return null;
			int i = dot - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit) return null;

			// 字符串常量
			if (text[i] == '"' || text[i] == '\'')
			{
				return FindStringLiteralStart(text, i, limit) < 0 ? null : typeof(string);
			}

			// 数字常量：向前取整个数字（可能带小数点与后缀，例如 10m、1.5f、10L）
			int start = i;
			while (start > limit && IsLiteralChar(text[start - 1])) start--;
			string literal = text.Substring(start, i - start + 1);
			// 数字不能以字母开头（例如 order10 是标识符，不是数字）
			if (!char.IsDigit(literal[0])) return null;
			return GetLiteralClrType(literal);
		}

		/// <summary>
		/// 数字字面量中可能出现的字符（数字、字母、小数点）
		/// </summary>
		private static bool IsLiteralChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '.';
		}

		/// <summary>
		/// <para>找出字符串常量的起始引号的位置</para>
		/// <para>找不到时返回 -1</para>
		/// </summary>
		/// <param name="text">脚本文本</param>
		/// <param name="quotePosition">结束引号的位置</param>
		/// <param name="limit">文本的起点</param>
		private static int FindStringLiteralStart(string text, int quotePosition, int limit)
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
				if (text[i] == quote) return i;
				i--;
			}
			return -1;
		}

		/// <summary>
		/// <para>取数字字面量的类型</para>
		/// <para>5 → int、5L → long、1.5 → double、1.5f → float、5m → decimal</para>
		/// </summary>
		private static Type GetNumericLiteralClrType(string value)
		{
			if (string.IsNullOrEmpty(value)) return null;
			int length = value.Length;

			// 后缀
			Type suffixType = null;
			string body = value;
			char last = value[length - 1];
			if (last == 'm' || last == 'M') { suffixType = typeof(decimal); body = value.Substring(0, length - 1); }
			else if (last == 'f' || last == 'F') { suffixType = typeof(float); body = value.Substring(0, length - 1); }
			else if (last == 'd' || last == 'D') { suffixType = typeof(double); body = value.Substring(0, length - 1); }
			else if (last == 'l' || last == 'L') { suffixType = typeof(long); body = value.Substring(0, length - 1); }

			// 十六进制：0x1F、0x1FL
			if (body.Length > 2 && body[0] == '0' && (body[1] == 'x' || body[1] == 'X'))
			{
				for (int i = 2; i < body.Length; i++)
				{
					if (!Uri.IsHexDigit(body[i])) return null;
				}
				if (suffixType == typeof(long)) return typeof(long);
				if (suffixType != null) return null;
				return typeof(int);
			}

			int index = 0;
			if (body[index] == '-' || body[index] == '+') index++;
			int digits = 0;
			bool hasPoint = false;
			while (index < body.Length && char.IsDigit(body[index])) { index++; digits++; }
			if (index < body.Length && body[index] == '.')
			{
				hasPoint = true;
				index++;
				while (index < body.Length && char.IsDigit(body[index])) { index++; digits++; }
			}
			if (digits == 0) return null;

			// 指数：1e5、1.5E-3
			bool hasExponent = false;
			if (index < body.Length && (body[index] == 'e' || body[index] == 'E'))
			{
				hasExponent = true;
				index++;
				if (index < body.Length && (body[index] == '-' || body[index] == '+')) index++;
				int exponentDigits = 0;
				while (index < body.Length && char.IsDigit(body[index])) { index++; exponentDigits++; }
				if (exponentDigits == 0) return null;
			}
			if (index != body.Length) return null;

			if (suffixType != null) return suffixType;
			if (hasPoint || hasExponent) return typeof(double);
			return typeof(int);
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
		/// <para><b>这里按类型名判断，不用运行时的类型引用判断</b>：</para>
		/// <para>同一个框架程序集在进程里可能有多份（例如项目的编译产物中带着另一份），</para>
		/// <para>它们的类型不是同一个对象，按引用判断会认为「不适用」，扩展方法就消失了。</para>
		/// </summary>
		private static bool IsApplicable(Type parameterType, Type targetType)
		{
			if (parameterType == null || targetType == null) return false;
			if (!parameterType.ContainsGenericParameters) return IsAssignableByName(parameterType, targetType);
			if (targetType.ContainsGenericParameters) return false;
			if (!parameterType.IsGenericType) return false;

			string definitionName = GetGenericDefinitionName(parameterType);
			if (definitionName == "System.Collections.Generic.IEnumerable`1") return ImplementsInterface(targetType, "System.Collections.IEnumerable");
			if (definitionName == "System.Collections.Generic.ICollection`1") return ImplementsInterface(targetType, "System.Collections.ICollection");
			if (definitionName == "System.Collections.Generic.IList`1") return ImplementsInterface(targetType, "System.Collections.IList");
			if (definitionName == "System.Collections.Generic.IReadOnlyCollection`1") return ImplementsInterface(targetType, "System.Collections.IEnumerable");
			if (definitionName == "System.Collections.Generic.IReadOnlyList`1") return ImplementsInterface(targetType, "System.Collections.IEnumerable");
			if (definitionName == "System.Collections.Generic.List`1") return ImplementsInterface(targetType, "System.Collections.IList");
			if (definitionName == "System.Collections.Generic.Dictionary`2") return ImplementsInterface(targetType, "System.Collections.IDictionary");
			if (definitionName == "System.Collections.Generic.HashSet`1") return GetGenericDefinitionName(targetType) == definitionName;
			// 其余的泛型接口（例如 System.Linq.IQueryable`1）：目标类型实现了这个接口就适用
			return ImplementsGenericInterface(targetType, definitionName);
		}

		/// <summary>
		/// <para>目标类型是否实现了指定的泛型接口</para>
		/// <para>例如 IQueryable&lt;int&gt; 实现了 System.Linq.IQueryable`1</para>
		/// </summary>
		/// <param name="type">目标类型</param>
		/// <param name="definitionName">泛型接口定义的完整名称</param>
		private static bool ImplementsGenericInterface(Type type, string definitionName)
		{
			if (type == null || string.IsNullOrEmpty(definitionName)) return false;
			if (string.Equals(GetGenericDefinitionName(type), definitionName, StringComparison.Ordinal)) return true;
			try
			{
				foreach (Type item in type.GetInterfaces())
				{
					string name = GetGenericDefinitionName(item) ?? GetFullName(item);
					if (string.Equals(name, definitionName, StringComparison.Ordinal)) return true;
				}
			}
			catch (Exception)
			{
				// 忽略无法读取的类型
			}
			return false;
		}

		/// <summary>
		/// <para>用于匹配的类型名：泛型类型取泛型定义的完整名称</para>
		/// <para>这样 IQueryable&lt;int&gt; 与 IQueryable&lt;T&gt; 得到同一个名字</para>
		/// </summary>
		/// <param name="type">类型</param>
		private static string GetMatchName(Type type)
		{
			if (type == null) return null;
			string name = GetGenericDefinitionName(type);
			return name ?? GetFullName(type);
		}

		/// <summary>
		/// <para>计算扩展方法的第一个参数与目标类型的匹配程度</para>
		/// <para>数值越小越匹配：</para>
		/// <para>0 当前类型、1 当前类型实现的接口、2 父类型、3 父类型实现的接口；</para>
		/// <para>不匹配时返回 int.MaxValue</para>
		/// </summary>
		/// <param name="parameterType">扩展方法第一个参数的类型</param>
		/// <param name="targetType">目标类型</param>
		public static int GetMatchScore(Type parameterType, Type targetType)
		{
			if (parameterType == null || targetType == null) return int.MaxValue;
			string parameterName = GetMatchName(parameterType);
			string targetName = GetMatchName(targetType);
			if (string.IsNullOrEmpty(parameterName) || string.IsNullOrEmpty(targetName)) return int.MaxValue;

			// 当前类型
			if (string.Equals(parameterName, targetName, StringComparison.Ordinal)) return 0;

			// 当前类型实现的接口
			int score = GetInterfaceScore(targetType, parameterName);
			if (score != int.MaxValue) return score;

			// 父类型、父类型实现的接口
			Type baseType = targetType.BaseType;
			while (baseType != null)
			{
				if (string.Equals(GetMatchName(baseType), parameterName, StringComparison.Ordinal)) return 200;
				int baseScore = GetInterfaceScore(baseType, parameterName);
				if (baseScore != int.MaxValue) return 300 + (baseScore - 100);
				baseType = baseType.BaseType;
			}
			return int.MaxValue;
		}

		/// <summary>
		/// <para>目标类型实现的接口与参数类型的匹配程度</para>
		/// <para>越具体的接口越优先（例如 ICollection&lt;T&gt; 比 IEnumerable&lt;T&gt; 具体）</para>
		/// </summary>
		/// <param name="type">目标类型</param>
		/// <param name="interfaceName">接口的匹配名</param>
		private static int GetInterfaceScore(Type type, string interfaceName)
		{
			if (type == null) return int.MaxValue;
			try
			{
				foreach (Type item in type.GetInterfaces())
				{
					if (!string.Equals(GetMatchName(item), interfaceName, StringComparison.Ordinal)) continue;
					return 100 + (10 - CountInterfaces(item));
				}
			}
			catch (Exception)
			{
				// 忽略无法读取的类型
			}
			return int.MaxValue;
		}

		/// <summary>
		/// 接口继承的接口的个数（用来判断哪个接口更具体）
		/// </summary>
		/// <param name="type">接口的类型</param>
		private static int CountInterfaces(Type type)
		{
			try
			{
				return type.GetInterfaces().Length;
			}
			catch (Exception)
			{
				return 0;
			}
		}

		/// <summary>
		/// <para>在扩展方法中查找与目标类型最匹配的方法</para>
		/// <para>匹配顺序：当前类型 → 当前类型实现的接口 → 父类型 → 父类型实现的接口</para>
		/// </summary>
		/// <param name="methods">候选的扩展方法</param>
		/// <param name="methodName">方法名</param>
		/// <param name="targetType">目标类型</param>
		public static MethodInfo FindExtensionMethod(IEnumerable<MethodInfo> methods, string methodName,
			Type targetType)
		{
			if (methods == null || string.IsNullOrEmpty(methodName)) return null;
			MethodInfo best = null;
			int bestScore = int.MaxValue;
			foreach (MethodInfo method in methods)
			{
				if (method == null) continue;
				if (!string.Equals(method.Name, methodName, StringComparison.Ordinal)) continue;
				int score = GetMethodMatchScore(method, targetType);
				if (best != null && score >= bestScore) continue;
				best = method;
				bestScore = score;
			}
			return best;
		}

		/// <summary>
		/// <para>在扩展方法中查找与目标类型最匹配的方法</para>
		/// <para>匹配顺序：当前类型 → 当前类型实现的接口 → 父类型 → 父类型实现的接口</para>
		/// </summary>
		/// <param name="members">候选的扩展方法</param>
		/// <param name="methodName">方法名</param>
		/// <param name="targetType">目标类型</param>
		public static MemberInfoEntry FindExtensionMethod(IEnumerable<MemberInfoEntry> members, string methodName,
			Type targetType)
		{
			if (members == null || string.IsNullOrEmpty(methodName)) return null;
			MemberInfoEntry best = null;
			int bestScore = int.MaxValue;
			foreach (MemberInfoEntry member in members)
			{
				if (member == null) continue;
				if (!string.Equals(member.Name, methodName, StringComparison.Ordinal)) continue;
				int score = member.ParameterType == null
					? int.MaxValue
					: GetMatchScore(member.ParameterType, targetType);
				if (best != null && score >= bestScore) continue;
				best = member;
				bestScore = score;
			}
			return best;
		}

		/// <summary>
		/// <para>取扩展方法与目标类型的匹配程度</para>
		/// <para>比较的是第一个参数的类型（扩展的目标类型）</para>
		/// </summary>
		/// <param name="method">扩展方法</param>
		/// <param name="targetType">目标类型</param>
		public static int GetMethodMatchScore(MethodInfo method, Type targetType)
		{
			if (method == null) return int.MaxValue;
			ParameterInfo[] parameters = method.GetParameters();
			if (parameters.Length == 0) return int.MaxValue;
			return GetMatchScore(parameters[0].ParameterType, targetType);
		}

		/// <summary>
		/// <para>类型是不是可查询的（IQueryable）</para>
		/// <para>查询表达式的结果类型与数据源有关：数据源是 IQueryable 时结果也是 IQueryable</para>
		/// </summary>
		/// <param name="type">类型</param>
		public static bool IsQueryable(Type type)
		{
			if (type == null) return false;
			if (string.Equals(GetGenericDefinitionName(type), "System.Linq.IQueryable`1", StringComparison.Ordinal)) return true;
			return ImplementsInterface(type, "System.Linq.IQueryable");
		}

		/// <summary>
		/// 泛型类型定义的完整名称（例如 System.Collections.Generic.IEnumerable`1）
		/// </summary>
		private static string GetGenericDefinitionName(Type type)
		{
			if (type == null || !type.IsGenericType) return null;
			try
			{
				return type.GetGenericTypeDefinition().FullName;
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// <para>按类型名判断目标类型是否实现了参数类型</para>
		/// <para>类型来自不同程序集副本时，运行时判断会失效，这里按名字判断</para>
		/// </summary>
		private static bool IsAssignableByName(Type parameterType, Type targetType)
		{
			string parameterName = GetFullName(parameterType);
			string targetName = GetFullName(targetType);
			if (string.IsNullOrEmpty(parameterName) || string.IsNullOrEmpty(targetName)) return false;
			if (string.Equals(parameterName, targetName, StringComparison.Ordinal)) return true;
			return ImplementsInterface(targetType, parameterName);
		}

		/// <summary>
		/// <para>类型是否实现了指定名字的接口</para>
		/// <para>接口按完整名称比较（System.Collections.IEnumerable 等）</para>
		/// </summary>
		private static bool ImplementsInterface(Type type, string interfaceName)
		{
			if (type == null || string.IsNullOrEmpty(interfaceName)) return false;
			try
			{
				foreach (Type item in type.GetInterfaces())
				{
					string name = GetFullName(item);
					if (string.Equals(name, interfaceName, StringComparison.Ordinal)) return true;
				}
			}
			catch (Exception)
			{
				// 忽略无法读取的类型
			}
			return false;
		}

		/// <summary>
		/// 类型的完整名称
		/// </summary>
		private static string GetFullName(Type type)
		{
			if (type == null) return null;
			try
			{
				return type.FullName;
			}
			catch (Exception)
			{
				return null;
			}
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
		/// <para>写成「返回类型 第一个参数的类型.方法名(其余参数)」，</para>
		/// <para>只把能够推断出来的泛型参数（例如元素类型）替换为具体类型，其余保留原名</para>
		/// </summary>
		private static string DescribeExtensionMethod(MethodInfo method, Type targetType, string elementTypeName)
		{
			return DescribeExtensionMethod(method, BuildGenericMap(method, targetType, elementTypeName));
		}

		/// <summary>
		/// <para>描述扩展方法的签名</para>
		/// <para>写成「返回类型 第一个参数的类型.方法名(其余参数)」，</para>
		/// <para>泛型参数按替换表中的类型显示</para>
		/// </summary>
		/// <param name="method">扩展方法</param>
		/// <param name="map">泛型参数的替换表</param>
		public static string DescribeExtensionMethod(MethodInfo method, Dictionary<string, string> map)
		{
			if (method == null) return null;

			ParameterInfo[] parameters = method.GetParameters();
			// 扩展方法的「方法类型」是第一个参数的类型，
			// 因此签名写成「类型.方法名(其余参数)」，第一个参数不再重复写出来
			string methodType = parameters.Length > 0 ? FormatType(parameters[0].ParameterType, map) : "?";
			var pars = parameters.Skip(1).Select(p => FormatType(p.ParameterType, map) + " " + p.Name);
			string returnType = FormatType(method.ReturnType, map);
			return returnType + " " + methodType + "." + method.Name + "(" + string.Join(", ", pars) + ")";
		}

		/// <summary>
		/// <para>建立泛型参数的替换表</para>
		/// <para>第一个泛型参数是元素类型，用脚本中书写的元素类型名替换</para>
		/// <para>（例如 'a、Order），这样写出来的签名与脚本中一致</para>
		/// </summary>
		private static Dictionary<string, string> BuildGenericMap(MethodInfo method, Type targetType, string elementTypeName)
		{
			var map = new Dictionary<string, string>();
			Type[] openArguments = method.GetGenericArguments();
			if (openArguments.Length == 0) return map;

			string element = elementTypeName;
			if (string.IsNullOrEmpty(element))
			{
				Type elementType = GetElementType(targetType);
				if (elementType != null) element = GetShortTypeName(elementType);
			}
			if (!string.IsNullOrEmpty(element)) map[openArguments[0].Name] = element;
			return map;
		}

		/// <summary>
		/// <para>取扩展方法的返回类型在脚本中书写的名字</para>
		/// <para>泛型参数用元素类型名替换，因此元素是匿名类型时是 List&lt;'a&gt;</para>
		/// </summary>
		private static string GetExtensionMethodTypeName(MethodInfo method, Type targetType, string elementTypeName)
		{
			if (method == null) return null;
			return FormatType(method.ReturnType, BuildGenericMap(method, targetType, elementTypeName));
		}

		/// <summary>
		/// <para>格式化类型，泛型参数可以用 map 中的实际类型替换</para>
		/// <para>无法替换的泛型参数保留原名，例如 Func&lt;Order, TKey&gt;</para>
		/// </summary>
		public static string FormatType(Type type, Dictionary<string, string> map)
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

		/// <summary>
		/// <para>成员的类型在脚本中书写的名字</para>
		/// <para>例如扩展方法的返回类型 List&lt;'a&gt;：元素是匿名类型时保留书写的名字</para>
		/// </summary>
		public string TypeName { get; set; }

		/// <summary>
		/// <para>扩展方法的第一个参数的类型（扩展的目标类型）</para>
		/// <para>用来比较扩展方法与目标类型的匹配程度</para>
		/// </summary>
		public Type ParameterType { get; set; }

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
