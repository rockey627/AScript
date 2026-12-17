using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit
{
	/// <summary>
	/// <para>在「模板文件所在项目及其引用的程序集」中查找类型</para>
	/// <para>单文件生成器需要把模板中书写的类型名（例如 Order、List&lt;Order&gt;）解析为真正的 Type，</para>
	/// <para>这样生成出来的代码才能正确地访问类型的成员</para>
	/// </summary>
	internal static class A3TypeResolver
	{
		/// <summary>项目程序集列表的缓存时间（秒）</summary>
		private const int ScopeCacheSeconds = 60;

		private static readonly object _sync = new object();

		/// <summary>程序集路径 -> 已加载的程序集（加载失败时为 null）</summary>
		private static readonly Dictionary<string, Assembly> _assemblies = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

		/// <summary>程序集路径 -> 类型简单名索引</summary>
		private static readonly Dictionary<string, Dictionary<string, List<Type>>> _simpleNames =
			new Dictionary<string, Dictionary<string, List<Type>>>(StringComparer.OrdinalIgnoreCase);

		/// <summary>程序集名 -> 类型简单名索引（进程内已经加载的程序集）</summary>
		private static readonly Dictionary<string, Dictionary<string, List<Type>>> _loadedSimpleNames =
			new Dictionary<string, Dictionary<string, List<Type>>>(StringComparer.Ordinal);

		/// <summary>模板文件路径 -> 该文件所在项目及其引用项目的程序集路径</summary>
		private static readonly Dictionary<string, ScopeCache> _scopes = new Dictionary<string, ScopeCache>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// <para>查找类型</para>
		/// <para>查找顺序：所在项目及其引用程序集 -> 进程内已加载的程序集 -> 目标框架的引用程序集</para>
		/// </summary>
		/// <param name="typeName">类型名，支持简单名、命名空间全名以及泛型（例如 List&lt;Order&gt;）</param>
		/// <param name="filePath">模板文件路径，用于定位所在项目</param>
		/// <param name="usings">模板中 using 的命名空间，查找简单名时优先匹配这些命名空间中的类型</param>
		public static Type Resolve(string typeName, string filePath, IEnumerable<string> usings)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string name = typeName.Trim();
			if (name.Length == 0) return null;

			// 泛型：List<Order>、Dictionary<string,int>
			int lt = name.IndexOf('<');
			if (lt > 0 && name.EndsWith(">", StringComparison.Ordinal))
			{
				string bare = name.Substring(0, lt).Trim();
				string[] arguments = SplitGenericArguments(name.Substring(lt + 1, name.Length - lt - 2));
				if (arguments.Length == 0) return null;

				Type definition = Resolve(bare, filePath, usings);
				if (definition == null || !definition.IsGenericTypeDefinition) return null;

				var resolved = new Type[arguments.Length];
				for (int i = 0; i < arguments.Length; i++)
				{
					resolved[i] = Resolve(arguments[i], filePath, usings) ?? typeof(object);
				}
				try
				{
					return definition.MakeGenericType(resolved);
				}
				catch (Exception)
				{
					return null;
				}
			}
			if (name.IndexOf('<') >= 0) return null;

			// 程序集限定名：Namespace.Type, Assembly
			if (name.IndexOf(',') > 0)
			{
				try
				{
					Type type = Type.GetType(name, false);
					if (type != null) return type;
				}
				catch (Exception)
				{
					// 忽略无法解析的程序集限定名
				}
			}

			string fullName = null;
			string simpleName = name;
			int dot = name.LastIndexOf('.');
			if (dot > 0 && dot < name.Length - 1)
			{
				fullName = name;
				simpleName = name.Substring(dot + 1);
			}

			// 1、所在项目及其引用程序集
			Type found = FindInScope(fullName, simpleName, filePath, usings);
			if (found != null) return found;

			// 2、进程内已经加载的程序集
			found = FindInLoadedAssemblies(fullName, simpleName, usings);
			if (found != null) return found;

			// 3、目标框架的引用程序集
			return FindInFrameworkAssemblies(fullName, simpleName, filePath, usings);
		}

		#region 项目范围

		/// <summary>
		/// 在「所在项目及其引用项目的程序集」中查找类型
		/// </summary>
		private static Type FindInScope(string fullName, string simpleName, string filePath, IEnumerable<string> usings)
		{
			foreach (string path in GetScopeAssemblyPaths(filePath))
			{
				Type type = FindInAssembly(path, fullName, simpleName, usings);
				if (type != null) return type;
			}
			return null;
		}

		/// <summary>
		/// <para>获取「所在项目 + 它引用的项目 + 它们引用的程序集」的程序集路径</para>
		/// <para>顺序（严格按优先级，前面的优先级更高）：</para>
		/// <para>1、模板所在项目自身的编译产物；</para>
		/// <para>2、它引用的其他项目（解决方案内）的编译产物；</para>
		/// <para>3、模板所在项目直接引用的程序集；</para>
		/// <para>4、被引用项目引用的程序集。</para>
		/// </summary>
		private static List<string> GetScopeAssemblyPaths(string filePath)
		{
			lock (_sync)
			{
				ScopeCache cache;
				if (_scopes.TryGetValue(filePath, out cache)
					&& (DateTime.Now - cache.Time).TotalSeconds < ScopeCacheSeconds)
				{
					return cache.Paths;
				}
			}

			List<string> projects = GetProjectScope(filePath);
			if (projects.Count == 0) return new List<string>();

			// 模板所在目录下的项目是「当前项目」，其余都是被当前项目引用的项目
			string currentDirectory = GetDirectory(projects[0]);
			var currentProjects = new List<string>();
			foreach (string project in projects)
			{
				if (string.Equals(GetDirectory(project), currentDirectory, StringComparison.OrdinalIgnoreCase))
				{
					currentProjects.Add(project);
				}
			}

			// 被引用的项目：直接引用的排在前面，再往下一层（间接引用）
			List<string> referencedProjects = GetReferencedProjects(currentProjects);

			var paths = new List<string>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			// 1、当前项目自身的编译产物（其中的类型才是最新的）
			AppendPaths(paths, seen, GetOutputs(currentProjects));
			// 2、当前项目引用的其他项目的编译产物
			AppendPaths(paths, seen, GetOutputs(referencedProjects));
			// 3、当前项目直接引用的程序集
			AppendPaths(paths, seen, GetReferences(currentProjects));
			// 4、被引用项目引用的程序集
			AppendPaths(paths, seen, GetReferences(referencedProjects));

			// 登记候选程序集，便于从内存加载的程序集解析依赖
			AssemblyMemoryLoader.RegisterCandidates(paths);

			lock (_sync)
			{
				_scopes[filePath] = new ScopeCache { Time = DateTime.Now, Paths = paths };
			}
			return paths;
		}

		/// <summary>
		/// <para>按引用深度收集被引用的项目</para>
		/// <para>直接引用的项目排在前面，间接引用的排在其后</para>
		/// </summary>
		private static List<string> GetReferencedProjects(List<string> currentProjects)
		{
			var result = new List<string>();
			var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var level = new List<string>(currentProjects);
			while (level.Count > 0)
			{
				var next = new List<string>();
				foreach (string project in level)
				{
					foreach (string reference in TemplateProjectInfo.GetDirectProjectReferences(project))
					{
						if (!visited.Add(reference)) continue;
						result.Add(reference);
						next.Add(reference);
					}
				}
				level = next;
			}
			return result;
		}

		/// <summary>
		/// 项目自身编译出来的程序集
		/// </summary>
		private static List<string> GetOutputs(List<string> projects)
		{
			var result = new List<string>();
			foreach (string project in projects)
			{
				foreach (string output in TemplateProjectInfo.ResolveProjectOutputs(project))
				{
					result.Add(output);
				}
			}
			return result;
		}

		/// <summary>
		/// 项目引用的程序集（不含目标框架的引用程序集）
		/// </summary>
		private static List<string> GetReferences(List<string> projects)
		{
			var result = new List<string>();
			foreach (string project in projects)
			{
				foreach (string reference in TemplateProjectInfo.ResolveAssemblies(project))
				{
					result.Add(reference);
				}
			}
			return result;
		}

		/// <summary>
		/// 追加一批程序集路径，同一批内部按目标框架兼容度排序
		/// </summary>
		private static void AppendPaths(List<string> paths, HashSet<string> seen, List<string> tier)
		{
			foreach (string path in SortByFramework(tier))
			{
				if (seen.Add(path)) paths.Add(path);
			}
		}

		/// <summary>
		/// 目录名（出错时返回空串）
		/// </summary>
		private static string GetDirectory(string path)
		{
			try
			{
				return Path.GetDirectoryName(path) ?? string.Empty;
			}
			catch (Exception)
			{
				return string.Empty;
			}
		}

		/// <summary>
		/// 模板文件所在的项目（以及它引用的项目）
		/// </summary>
		private static List<string> GetProjectScope(string filePath)
		{
			if (string.IsNullOrEmpty(filePath)) return new List<string>();
			try
			{
				return TemplateProjectInfo.GetProjectScope(filePath);
			}
			catch (Exception)
			{
				return new List<string>();
			}
		}

		/// <summary>
		/// <para>按「与当前运行时的兼容程度」给程序集路径排序</para>
		/// <para>同一个程序集在 bin 下可能有多个目标框架的输出（net45 / net8.0 ...），</para>
		/// <para>而程序集一旦被加载，同一标识的程序集就不会再换一份，</para>
		/// <para>因此必须优先使用 .NET Framework（net4x）或 netstandard2.0 的那份</para>
		/// </summary>
		private static List<string> SortByFramework(List<string> paths)
		{
			var sorted = new List<string>(paths.Count);
			foreach (string path in paths)
			{
				int score = GetFrameworkScore(path);
				int index = sorted.Count;
				while (index > 0 && GetFrameworkScore(sorted[index - 1]) < score) index--;
				sorted.Insert(index, path);
			}
			return sorted;
		}

		/// <summary>
		/// 程序集路径的兼容度评分：越高越适合当前运行时
		/// </summary>
		private static int GetFrameworkScore(string path)
		{
			string directory = null;
			try
			{
				directory = Path.GetFileName(Path.GetDirectoryName(path));
			}
			catch (Exception)
			{
				// 忽略异常路径
			}
			if (string.IsNullOrEmpty(directory)) return 1;

			string name = directory.ToLowerInvariant();
			if (name.StartsWith("net4", StringComparison.Ordinal)) return 4;   // net45 / net472 / net48
			if (name.StartsWith("netstandard2.0", StringComparison.Ordinal)) return 3;
			if (name.StartsWith("netstandard", StringComparison.Ordinal)) return 1;
			if (name.StartsWith("net", StringComparison.Ordinal)) return 0;   // net5.0 以上
			return 4;   // 传统 .NET Framework 项目（没有目标框架目录）
		}

		#endregion

		#region 程序集查找

		/// <summary>
		/// 在指定程序集文件中查找类型
		/// </summary>
		private static Type FindInAssembly(string path, string fullName, string simpleName, IEnumerable<string> usings)
		{
			Assembly assembly = LoadAssembly(path);
			if (assembly == null) return null;

			if (fullName != null)
			{
				try
				{
					Type type = assembly.GetType(fullName, false);
					if (type != null) return type;
				}
				catch (Exception)
				{
					// 忽略无法读取的程序集
				}
			}
			return SelectType(GetSimpleNameIndex(path, assembly), simpleName, usings);
		}

		/// <summary>
		/// 在进程内已经加载的程序集中查找类型
		/// </summary>
		private static Type FindInLoadedAssemblies(string fullName, string simpleName, IEnumerable<string> usings)
		{
			Assembly[] assemblies;
			try
			{
				assemblies = AppDomain.CurrentDomain.GetAssemblies();
			}
			catch (Exception)
			{
				return null;
			}

			foreach (Assembly assembly in assemblies)
			{
				if (assembly == null || assembly.IsDynamic) continue;
				if (fullName != null)
				{
					try
					{
						Type type = assembly.GetType(fullName, false);
						if (type != null) return type;
					}
					catch (Exception)
					{
						// 忽略无法读取的程序集
					}
				}
			}

			foreach (Assembly assembly in assemblies)
			{
				if (assembly == null || assembly.IsDynamic) continue;
				Type type = SelectType(GetLoadedSimpleNameIndex(assembly), simpleName, usings);
				if (type != null) return type;
			}
			return null;
		}

		/// <summary>
		/// 在目标框架的引用程序集中查找类型
		/// </summary>
		private static Type FindInFrameworkAssemblies(string fullName, string simpleName, string filePath, IEnumerable<string> usings)
		{
			List<string> projects = GetProjectScope(filePath);
			if (projects.Count == 0) return null;

			foreach (string project in projects)
			{
				foreach (string path in TemplateProjectInfo.ResolveFrameworkAssemblies(project))
				{
					Type type = FindInAssembly(path, fullName, simpleName, usings);
					if (type != null) return type;
				}
			}
			return null;
		}

		/// <summary>
		/// 加载程序集（从内存中加载，同一个路径只加载一次）
		/// </summary>
		private static Assembly LoadAssembly(string path)
		{
			lock (_sync)
			{
				Assembly cached;
				if (_assemblies.TryGetValue(path, out cached)) return cached;
			}

			// 从内存中加载：不占用 dll 文件（否则编译输出无法覆盖）
			Assembly assembly = AssemblyMemoryLoader.Load(path);

			lock (_sync)
			{
				_assemblies[path] = assembly;
			}
			return assembly;
		}

		/// <summary>
		/// 程序集的类型简单名索引
		/// </summary>
		private static Dictionary<string, List<Type>> GetSimpleNameIndex(string path, Assembly assembly)
		{
			lock (_sync)
			{
				Dictionary<string, List<Type>> cached;
				if (_simpleNames.TryGetValue(path, out cached)) return cached;
			}

			Dictionary<string, List<Type>> index = BuildSimpleNameIndex(assembly);

			lock (_sync)
			{
				_simpleNames[path] = index;
			}
			return index;
		}

		/// <summary>
		/// 进程内已加载程序集的类型简单名索引
		/// </summary>
		private static Dictionary<string, List<Type>> GetLoadedSimpleNameIndex(Assembly assembly)
		{
			string key = assembly.FullName ?? assembly.GetName().Name;
			lock (_sync)
			{
				Dictionary<string, List<Type>> cached;
				if (_loadedSimpleNames.TryGetValue(key, out cached)) return cached;
			}

			Dictionary<string, List<Type>> index = BuildSimpleNameIndex(assembly);

			lock (_sync)
			{
				_loadedSimpleNames[key] = index;
			}
			return index;
		}

		/// <summary>
		/// 建立「类型简单名 -> 类型列表」的索引，公开类型排在前面
		/// </summary>
		private static Dictionary<string, List<Type>> BuildSimpleNameIndex(Assembly assembly)
		{
			var index = new Dictionary<string, List<Type>>(StringComparer.Ordinal);

			Type[] types;
			try
			{
				types = assembly.GetTypes();
			}
			catch (ReflectionTypeLoadException ex)
			{
				types = ex.Types;
			}
			catch (Exception)
			{
				types = null;
			}
			if (types == null) return index;

			// 公开类型优先
			for (int pass = 0; pass < 2; pass++)
			{
				foreach (Type type in types)
				{
					if (type == null) continue;
					bool isPublic = type.IsPublic || type.IsNestedPublic;
					if ((pass == 0) != isPublic) continue;
					// 泛型类型的名字带 `1 之类的后缀，不作为简单名
					int tick = type.Name.IndexOf('`');
					string name = tick > 0 ? type.Name.Substring(0, tick) : type.Name;
					if (name.Length == 0) continue;

					List<Type> list;
					if (!index.TryGetValue(name, out list))
					{
						list = new List<Type>();
						index[name] = list;
					}
					list.Add(type);
				}
			}
			return index;
		}

		/// <summary>
		/// 从简单名索引中挑选类型，优先选择模板 using 过的命名空间中的类型
		/// </summary>
		private static Type SelectType(Dictionary<string, List<Type>> index, string simpleName, IEnumerable<string> usings)
		{
			if (index == null) return null;

			List<Type> candidates;
			if (!index.TryGetValue(simpleName, out candidates) || candidates.Count == 0) return null;
			if (candidates.Count == 1) return candidates[0];

			if (usings != null)
			{
				foreach (string ns in usings)
				{
					if (string.IsNullOrEmpty(ns)) continue;
					foreach (Type type in candidates)
					{
						string typeNamespace = type.Namespace;
						if (typeNamespace == null) continue;
						if (string.Equals(typeNamespace, ns, StringComparison.Ordinal)
							|| typeNamespace.StartsWith(ns + ".", StringComparison.Ordinal))
						{
							return type;
						}
					}
				}
			}
			return candidates[0];
		}

		#endregion

		/// <summary>
		/// 拆分泛型参数：string,int -> [string, int]
		/// </summary>
		private static string[] SplitGenericArguments(string text)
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
					result.Add(text.Substring(start, i - start).Trim());
					start = i + 1;
				}
			}
			string last = text.Substring(start).Trim();
			if (last.Length > 0) result.Add(last);
			return result.ToArray();
		}

		/// <summary>
		/// 项目程序集列表的缓存
		/// </summary>
		private sealed class ScopeCache
		{
			public DateTime Time { get; set; }
			public List<string> Paths { get; set; }
		}
	}
}
