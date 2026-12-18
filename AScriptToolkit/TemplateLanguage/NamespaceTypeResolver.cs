using System;
using System.Collections.Generic;
using System.Reflection;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>按命名空间查找类型</para>
	/// <para>只在指定的（已经 using 的）命名空间中查找类型，不做项目范围的检索</para>
	/// <para>命名空间限定名（如 System.Text.StringBuilder）按完整名称查找</para>
	/// </summary>
	internal static class NamespaceTypeResolver
	{
		private static readonly object _sync = new object();

		/// <summary>命名空间 -> 类型名 -> 类型</summary>
		private static Dictionary<string, Dictionary<string, Type>> _index;

		/// <summary>建立索引时用到的程序集</summary>
		private static Assembly[] _assemblies;

		/// <summary>
		/// <para>查找类型</para>
		/// <para>typeName 不带命名空间时，按 namespaces 的先后顺序在对应命名空间中查找；</para>
		/// <para>typeName 带命名空间时，按完整名称查找</para>
		/// </summary>
		/// <param name="typeName">类型名</param>
		/// <param name="namespaces">可见的命名空间</param>
		public static Type Resolve(string typeName, IEnumerable<string> namespaces)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			typeName = typeName.Trim();
			if (typeName.Length == 0) return null;

			// 带命名空间的完整名称
			if (typeName.IndexOf('.') > 0)
			{
				Type type = Type.GetType(typeName);
				if (type != null) return type;
				return FindByFullName(typeName);
			}

			if (namespaces == null) return null;
			Dictionary<string, Dictionary<string, Type>> index = GetIndex();
			foreach (string ns in namespaces)
			{
				if (string.IsNullOrEmpty(ns)) continue;
				if (!index.TryGetValue(ns, out var types)) continue;
				Type type = Find(types, typeName);
				if (type != null) return type;
			}
			return null;
		}

		/// <summary>
		/// 按完整名称查找类型
		/// </summary>
		private static Type FindByFullName(string fullName)
		{
			Dictionary<string, Dictionary<string, Type>> index = GetIndex();
			int dot = fullName.LastIndexOf('.');
			if (dot <= 0) return null;
			string ns = fullName.Substring(0, dot);
			string name = fullName.Substring(dot + 1);
			if (!index.TryGetValue(ns, out var types)) return null;
			return Find(types, name);
		}

		/// <summary>
		/// 在命名空间中查找类型（泛型类型按名称前缀匹配）
		/// </summary>
		private static Type Find(Dictionary<string, Type> types, string name)
		{
			if (types.TryGetValue(name, out var type)) return type;
			// 泛型类型的名称带有 "反引号+参数个数"，例如 List`1
			foreach (var pair in types)
			{
				if (pair.Key.Length > name.Length && pair.Key[name.Length] == '`' &&
					pair.Key.StartsWith(name, StringComparison.Ordinal))
				{
					return pair.Value;
				}
			}
			return null;
		}

		/// <summary>
		/// <para>取得类型索引</para>
		/// <para>程序集发生变化时重新建立索引</para>
		/// </summary>
		private static Dictionary<string, Dictionary<string, Type>> GetIndex()
		{
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			lock (_sync)
			{
				if (_index != null && IsSameAssemblies(_assemblies, assemblies)) return _index;

				var index = new Dictionary<string, Dictionary<string, Type>>(StringComparer.Ordinal);
				foreach (Assembly assembly in assemblies)
				{
					foreach (Type type in GetTypes(assembly))
					{
						if (type == null) continue;
						try
						{
							// 有些类型的依赖程序集加载不了，读取属性时会抛异常，跳过即可
							if (type.IsNested) continue;
							if (!type.IsPublic && !type.IsNestedPublic) continue;
							string ns = type.Namespace;
							if (string.IsNullOrEmpty(ns)) continue;
							if (!index.TryGetValue(ns, out var types))
							{
								types = new Dictionary<string, Type>(StringComparer.Ordinal);
								index[ns] = types;
							}
							if (!types.ContainsKey(type.Name)) types[type.Name] = type;
						}
						catch
						{
							// 忽略无法读取的类型
						}
					}
				}
				_index = index;
				_assemblies = assemblies;
				return _index;
			}
		}

		/// <summary>
		/// 取程序集中的类型（部分程序集加载失败时忽略）
		/// </summary>
		private static IEnumerable<Type> GetTypes(Assembly assembly)
		{
			if (assembly == null || assembly.IsDynamic) return null;
			try
			{
				return assembly.GetTypes();
			}
			catch (ReflectionTypeLoadException ex)
			{
				var result = new List<Type>();
				foreach (Type type in ex.Types)
				{
					if (type != null) result.Add(type);
				}
				return result;
			}
			catch
			{
				return null;
			}
		}

		/// <summary>
		/// 判断程序集集合是否没有变化
		/// </summary>
		private static bool IsSameAssemblies(Assembly[] left, Assembly[] right)
		{
			if (left == null || right == null) return false;
			if (left.Length != right.Length) return false;
			for (int i = 0; i < left.Length; i++)
			{
				if (!ReferenceEquals(left[i], right[i])) return false;
			}
			return true;
		}
	}
}
