using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>把脚本中书写的类型名解析为 CLR 类型，用于成员补全</para>
	/// <para>只解析常见的内置类型和泛型容器，用户自定义类型不做解析</para>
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
			return null;
		}

		/// <summary>
		/// 是否是已知的类型名（用于区分变量与类型）
		/// </summary>
		public static bool IsKnownTypeName(string typeName)
		{
			return Resolve(typeName) != null;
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
		/// <param name="type"></param>
		/// <returns></returns>
		public static IEnumerable<MemberInfoEntry> GetMembers(Type type)
		{
			if (type == null) yield break;

			const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
			foreach (var method in type.GetMethods(flags))
			{
				if (method.IsSpecialName) continue;
				if (method.DeclaringType == typeof(object) && method.Name.StartsWith("get_", StringComparison.Ordinal)) continue;
				yield return new MemberInfoEntry(method.Name, method.ReturnType, MemberInfoEntryKind.Method, Describe(method));
			}
			foreach (var property in type.GetProperties(flags))
			{
				yield return new MemberInfoEntry(property.Name, property.PropertyType, MemberInfoEntryKind.Property, property.PropertyType.Name);
			}
			foreach (var field in type.GetFields(flags))
			{
				if (field.IsSpecialName) continue;
				yield return new MemberInfoEntry(field.Name, field.FieldType, MemberInfoEntryKind.Property, field.FieldType.Name);
			}
		}

		private static string Describe(System.Reflection.MethodInfo method)
		{
			var pars = method.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name);
			return method.ReturnType.Name + " " + method.Name + "(" + string.Join(", ", pars) + ")";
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

		public MemberInfoEntry(string name, Type type, MemberInfoEntryKind kind, string description)
		{
			this.Name = name;
			this.Type = type;
			this.Kind = kind;
			this.Description = description;
		}
	}
}
