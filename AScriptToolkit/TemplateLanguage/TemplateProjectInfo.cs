using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>当前项目的命名空间与类型信息</para>
	/// <para>与 C# 代码的智能提示保持一致：只收集「当前项目」以及它引用的项目、程序集里的命名空间与类型，</para>
	/// <para>不会把解决方案中未被引用的项目也计算进来</para>
	/// <para>扫描结果有缓存，不会每次按键都重新读取磁盘</para>
	/// </summary>
	public static class TemplateProjectInfo
	{
		private static readonly object _sync = new object();

		/// <summary>源文件扫描结果的缓存有效期（秒）</summary>
		private const int CacheSeconds = 120;

		/// <summary>程序集扫描结果的缓存有效期（秒）</summary>
		private const int AssemblyCacheSeconds = 1800;

		/// <summary>最多扫描的源文件数量</summary>
		private const int MaxFileCount = 4000;

		private static readonly Regex _namespaceRegex = new Regex(
			@"^\s*namespace\s+([A-Za-z_][A-Za-z0-9_\.]*)",
			RegexOptions.Multiline | RegexOptions.Compiled);

		private static readonly Regex _typeRegex = new Regex(
			@"\b(?:class|struct|interface|enum|record|delegate)\s+([A-Za-z_][A-Za-z0-9_]*)",
			RegexOptions.Compiled);

		private static readonly string[] _excludedDirectories = new[]
		{
			"bin", "obj", ".git", ".vs", "packages", "node_modules", "TestResults",
		};

		private static string _documentPath;
		private static DateTime _sourceScanTime = DateTime.MinValue;
		private static DateTime _assemblyScanTime = DateTime.MinValue;
		private static bool _sourceScanning;
		private static bool _assemblyScanning;
		private static IReadOnlyList<string> _sourceNamespaces = new string[0];
		private static IReadOnlyList<string> _sourceTypes = new string[0];
		private static IReadOnlyList<string> _assemblyNamespaces = new string[0];
		private static IReadOnlyList<string> _assemblyTypes = new string[0];
		private static IReadOnlyList<string> _mergedNamespaces;
		private static IReadOnlyList<string> _mergedTypes;

		/// <summary>
		/// <para>根据当前文档的路径设置扫描目标</para>
		/// <para>从文档所在目录向上查找包含 .csproj 的目录，把它当作当前项目</para>
		/// </summary>
		/// <param name="filePath">当前文档的路径</param>
		public static void SetDocumentPath(string filePath)
		{
			if (string.IsNullOrEmpty(filePath)) return;
			lock (_sync)
			{
				if (string.Equals(_documentPath, filePath, StringComparison.OrdinalIgnoreCase)) return;
				_documentPath = filePath;
				_sourceScanTime = DateTime.MinValue;
				_assemblyScanTime = DateTime.MinValue;
				_mergedNamespaces = null;
				_mergedTypes = null;
			}
		}

		/// <summary>
		/// 当前项目中的命名空间
		/// </summary>
		public static IReadOnlyList<string> Namespaces
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					if (_mergedNamespaces == null) _mergedNamespaces = Merge(_sourceNamespaces, _assemblyNamespaces);
					return _mergedNamespaces;
				}
			}
		}

		/// <summary>
		/// 当前项目中的类型名
		/// </summary>
		public static IReadOnlyList<string> TypeNames
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					if (_mergedTypes == null) _mergedTypes = Merge(_sourceTypes, _assemblyTypes);
					return _mergedTypes;
				}
			}
		}

		/// <summary>
		/// 合并两组结果并去掉重复
		/// </summary>
		private static IReadOnlyList<string> Merge(IReadOnlyList<string> first, IReadOnlyList<string> second)
		{
			if (second.Count == 0) return first;
			if (first.Count == 0) return second;
			var result = new List<string>(first.Count + second.Count);
			var set = new HashSet<string>(StringComparer.Ordinal);
			foreach (string item in first)
			{
				if (set.Add(item)) result.Add(item);
			}
			foreach (string item in second)
			{
				if (set.Add(item)) result.Add(item);
			}
			return result;
		}

		#region 扫描

		/// <summary>
		/// <para>缓存过期时重新扫描</para>
		/// <para>源文件扫描很快，直接执行；程序集扫描较慢，放到后台线程，避免卡住补全</para>
		/// </summary>
		private static void EnsureScanned()
		{
			string documentPath;
			bool needSource = false;
			bool needAssembly = false;
			lock (_sync)
			{
				documentPath = _documentPath;
				if (documentPath == null) return;
				if (!_sourceScanning
					&& (_sourceScanTime == DateTime.MinValue || (DateTime.Now - _sourceScanTime).TotalSeconds >= CacheSeconds))
				{
					_sourceScanning = true;
					needSource = true;
				}
				if (!_assemblyScanning
					&& (_assemblyScanTime == DateTime.MinValue || (DateTime.Now - _assemblyScanTime).TotalSeconds >= AssemblyCacheSeconds))
				{
					_assemblyScanning = true;
					needAssembly = true;
				}
			}

			if (needSource)
			{
				try
				{
					ScanSources(documentPath);
				}
				finally
				{
					lock (_sync)
					{
						_sourceScanTime = DateTime.Now;
						_sourceScanning = false;
					}
				}
			}

			if (needAssembly)
			{
				System.Threading.Tasks.Task.Run(() =>
				{
					try
					{
						ScanAssemblies(documentPath);
					}
					catch (Exception)
					{
						// 忽略后台扫描的异常
					}
					finally
					{
						lock (_sync)
						{
							_assemblyScanTime = DateTime.Now;
							_assemblyScanning = false;
						}
					}
				});
			}
		}

		/// <summary>
		/// 找到当前项目的所有项目文件（当前项目 + 它引用的项目）
		/// </summary>
		private static List<string> GetProjectScope(string documentPath)
		{
			string directory;
			try
			{
				directory = Path.GetDirectoryName(documentPath);
			}
			catch (Exception)
			{
				return new List<string>();
			}
			if (string.IsNullOrEmpty(directory)) return new List<string>();

			List<string> projects = FindProjectFiles(directory);
			var scope = new List<string>();
			var visitedProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string project in projects)
			{
				ExpandProject(project, scope, visitedProjects);
			}
			return scope;
		}

		/// <summary>
		/// 扫描项目源文件中的命名空间与类型
		/// </summary>
		private static void ScanSources(string documentPath)
		{
			var namespaces = new List<string>();
			var types = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);

			foreach (string project in GetProjectScope(documentPath))
			{
				ScanProjectSource(project, namespaces, namespaceSet, types, typeSet);
			}

			lock (_sync)
			{
				_sourceNamespaces = namespaces;
				_sourceTypes = types;
				_mergedNamespaces = null;
				_mergedTypes = null;
			}
		}

		/// <summary>
		/// 扫描引用程序集中的命名空间与类型
		/// </summary>
		private static void ScanAssemblies(string documentPath)
		{
			var namespaces = new List<string>();
			var types = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);

			foreach (string project in GetProjectScope(documentPath))
			{
				foreach (string assembly in ResolveAssemblies(project))
				{
					ScanAssembly(assembly, namespaces, namespaceSet, types, typeSet);
				}
			}

			lock (_sync)
			{
				_assemblyNamespaces = namespaces;
				_assemblyTypes = types;
				_mergedNamespaces = null;
				_mergedTypes = null;
			}
		}

		/// <summary>
		/// 向上查找包含 .csproj 的目录，返回该目录下的所有项目文件
		/// </summary>
		private static List<string> FindProjectFiles(string directory)
		{
			var result = new List<string>();
			string current = directory;
			for (int i = 0; i < 10 && !string.IsNullOrEmpty(current); i++)
			{
				try
				{
					string[] files = Directory.GetFiles(current, "*.csproj");
					if (files.Length > 0)
					{
						Array.Sort(files, StringComparer.OrdinalIgnoreCase);
						result.AddRange(files);
						return result;
					}
				}
				catch (Exception)
				{
					// 忽略无权限的目录
				}
				DirectoryInfo parent = Directory.GetParent(current);
				if (parent == null) break;
				current = parent.FullName;
			}
			return result;
		}

		/// <summary>
		/// 收集项目本身以及它通过 ProjectReference 引用的项目
		/// </summary>
		private static void ExpandProject(string projectFile, List<string> result, HashSet<string> visited)
		{
			string full;
			try
			{
				full = Path.GetFullPath(projectFile);
			}
			catch (Exception)
			{
				return;
			}
			if (!visited.Add(full)) return;
			result.Add(full);

			XDocument document = LoadProject(full);
			if (document == null) return;
			string directory = Path.GetDirectoryName(full);

			foreach (XElement element in document.Descendants())
			{
				if (element.Name.LocalName != "ProjectReference") continue;
				string include = GetAttribute(element, "Include");
				if (string.IsNullOrEmpty(include) || include.Contains("$(")) continue;
				string path;
				try
				{
					path = Path.GetFullPath(Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar)));
				}
				catch (Exception)
				{
					continue;
				}
				if (!path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) continue;
				if (!File.Exists(path)) continue;
				ExpandProject(path, result, visited);
			}
		}

		/// <summary>
		/// 扫描项目中的源文件，收集命名空间与类型
		/// </summary>
		private static void ScanProjectSource(string projectFile, List<string> namespaces, HashSet<string> namespaceSet,
			List<string> types, HashSet<string> typeSet)
		{
			string directory = Path.GetDirectoryName(projectFile);
			if (string.IsNullOrEmpty(directory)) return;

			int count = 0;
			foreach (string file in EnumerateSourceFiles(directory))
			{
				if (count++ > MaxFileCount) break;
				string content;
				try
				{
					content = File.ReadAllText(file);
				}
				catch (Exception)
				{
					continue;
				}
				string code = StripCommentsAndStrings(content);
				foreach (Match match in _namespaceRegex.Matches(code))
				{
					string name = match.Groups[1].Value.TrimEnd('.');
					if (name.Length == 0) continue;
					if (namespaceSet.Add(name)) namespaces.Add(name);
				}
				foreach (Match match in _typeRegex.Matches(code))
				{
					string name = match.Groups[1].Value;
					if (typeSet.Add(name)) types.Add(name);
				}
			}
		}

		/// <summary>
		/// <para>扫描程序集中的命名空间与导出类型</para>
		/// <para>与 C# 智能提示一致：项目引用了哪些程序集，就能看到哪些命名空间与类型</para>
		/// </summary>
		private static void ScanAssembly(string path, List<string> namespaces, HashSet<string> namespaceSet,
			List<string> types, HashSet<string> typeSet)
		{
			Assembly assembly;
			try
			{
				assembly = Assembly.LoadFrom(path);
			}
			catch (Exception)
			{
				return;
			}
			if (assembly == null) return;

			Type[] exported;
			try
			{
				exported = assembly.GetExportedTypes();
			}
			catch (ReflectionTypeLoadException ex)
			{
				exported = new List<Type>(ex.Types ?? new Type[0]).FindAll(t => t != null).ToArray();
			}
			catch (Exception)
			{
				return;
			}

			foreach (Type type in exported)
			{
				if (type == null) continue;
				string ns = type.Namespace;
				if (!string.IsNullOrEmpty(ns) && namespaceSet.Add(ns)) namespaces.Add(ns);
				string name = type.Name;
				int index = name.IndexOf('`');
				if (index > 0) name = name.Substring(0, index);
				if (name.Length == 0) continue;
				if (typeSet.Add(name)) types.Add(name);
			}
		}

		#endregion

		#region 引用解析

		/// <summary>
		/// 解析项目引用的程序集
		/// </summary>
		private static IEnumerable<string> ResolveAssemblies(string projectFile)
		{
			XDocument document = LoadProject(projectFile);
			if (document == null) yield break;
			string directory = Path.GetDirectoryName(projectFile);

			// <Reference Include="X"><HintPath>...</HintPath></Reference>
			foreach (XElement element in document.Descendants())
			{
				if (element.Name.LocalName != "Reference") continue;
				string hint = null;
				foreach (XElement child in element.Elements())
				{
					if (child.Name.LocalName == "HintPath")
					{
						hint = child.Value;
						break;
					}
				}
				if (string.IsNullOrEmpty(hint)) continue;
				string path = CombinePath(directory, hint);
				if (path != null && File.Exists(path)) yield return path;
			}

			// NuGet 包
			foreach (string path in ResolveNuGetAssemblies(directory)) yield return path;

			// 目标框架的引用程序集
			foreach (string path in ResolveFrameworkAssemblies(document)) yield return path;
		}

		/// <summary>
		/// 从 obj/project.assets.json 中解析 NuGet 包对应的程序集
		/// </summary>
		private static IEnumerable<string> ResolveNuGetAssemblies(string directory)
		{
			var result = new List<string>();
			string assetsPath = CombinePath(directory, Path.Combine("obj", "project.assets.json"));
			if (assetsPath == null || !File.Exists(assetsPath)) return result;

			string json;
			try
			{
				json = File.ReadAllText(assetsPath);
			}
			catch (Exception)
			{
				return result;
			}

			object root;
			try
			{
				root = MiniJson.Parse(json);
			}
			catch (Exception)
			{
				return result;
			}
			var rootMap = root as Dictionary<string, object>;
			if (rootMap == null) return result;

			// 包所在的文件夹
			var packageFolders = new List<string>();
			var folders = rootMap.TryGetValue("packageFolders", out object foldersValue) ? foldersValue as Dictionary<string, object> : null;
			if (folders != null)
			{
				foreach (string key in folders.Keys) packageFolders.Add(key);
			}

			// 每个包的安装路径
			var libraryPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var libraries = rootMap.TryGetValue("libraries", out object librariesValue) ? librariesValue as Dictionary<string, object> : null;
			if (libraries != null)
			{
				foreach (var pair in libraries)
				{
					var map = pair.Value as Dictionary<string, object>;
					if (map == null) continue;
					string path = map.TryGetValue("path", out object pathValue) ? pathValue as string : null;
					if (string.IsNullOrEmpty(path)) continue;
					libraryPaths[pair.Key] = path;
				}
			}

			var targets = rootMap.TryGetValue("targets", out object targetsValue) ? targetsValue as Dictionary<string, object> : null;
			if (targets == null) return result;

			foreach (var targetPair in targets)
			{
				var librariesOfTarget = targetPair.Value as Dictionary<string, object>;
				if (librariesOfTarget == null) continue;
				foreach (var libraryPair in librariesOfTarget)
				{
					var map = libraryPair.Value as Dictionary<string, object>;
					if (map == null) continue;
					string type = map.TryGetValue("type", out object typeValue) ? typeValue as string : null;
					if (!string.Equals(type, "package", StringComparison.OrdinalIgnoreCase)) continue;

					string relative = SelectAssemblyPath(map);
					if (string.IsNullOrEmpty(relative)) continue;
					string libraryPath;
					if (!libraryPaths.TryGetValue(libraryPair.Key, out libraryPath)) continue;

					foreach (string folder in packageFolders)
					{
						string full = CombinePath(folder, Path.Combine(libraryPath, relative.Replace('/', Path.DirectorySeparatorChar)));
						if (full == null || !File.Exists(full)) continue;
						if (!result.Contains(full)) result.Add(full);
						break;
					}
				}
			}
			return result;
		}

		/// <summary>
		/// 从包信息中挑选一个程序集（优先编译用的，其次运行时的）
		/// </summary>
		private static string SelectAssemblyPath(Dictionary<string, object> map)
		{
			foreach (string key in new[] { "compile", "runtime" })
			{
				var entries = map.TryGetValue(key, out object value) ? value as Dictionary<string, object> : null;
				if (entries == null) continue;
				string best = null;
				foreach (string path in entries.Keys)
				{
					if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
					if (best == null) best = path;
					// 优先 net4x / netstandard 之类的通用程序集
					if (path.IndexOf("net4", StringComparison.OrdinalIgnoreCase) >= 0
						|| path.IndexOf("netstandard", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return path;
					}
				}
				if (best != null) return best;
			}
			return null;
		}

		/// <summary>
		/// 目标框架（.NET Framework）的引用程序集目录
		/// </summary>
		private static IEnumerable<string> ResolveFrameworkAssemblies(XDocument document)
		{
			string version = null;
			foreach (XElement element in document.Descendants())
			{
				string name = element.Name.LocalName;
				if (name == "TargetFrameworkVersion")
				{
					version = element.Value;
					break;
				}
				if (name == "TargetFramework")
				{
					version = ToFrameworkVersion(element.Value);
					break;
				}
				if (name == "TargetFrameworks")
				{
					string first = element.Value.Split(';')[0];
					version = ToFrameworkVersion(first);
					break;
				}
			}
			if (string.IsNullOrEmpty(version)) yield break;
			if (!version.StartsWith("v4", StringComparison.OrdinalIgnoreCase)) yield break;

			string root = Path.Combine(
				Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Reference Assemblies"),
				Path.Combine("Microsoft", Path.Combine("Framework", Path.Combine(".NETFramework", version))));
			if (!Directory.Exists(root)) yield break;

			string[] files;
			try
			{
				files = Directory.GetFiles(root, "*.dll");
			}
			catch (Exception)
			{
				yield break;
			}
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);
			foreach (string file in files) yield return file;
		}

		/// <summary>
		/// net472 之类的目标框架转换为 v4.7.2 这样的版本号
		/// </summary>
		private static string ToFrameworkVersion(string targetFramework)
		{
			if (string.IsNullOrEmpty(targetFramework)) return null;
			string value = targetFramework.Trim();
			if (!value.StartsWith("net", StringComparison.OrdinalIgnoreCase)) return null;
			string digits = value.Substring(3);
			if (digits.Length < 3) return null;
			if (!digits.All(c => c >= '0' && c <= '9')) return null;
			if (digits.Length == 3) return "v4." + digits.Substring(0, 2) + "." + digits.Substring(2);
			return "v" + digits.Substring(0, digits.Length - 2) + "." + digits.Substring(digits.Length - 2);
		}

		#endregion

		#region 辅助方法

		private static XDocument LoadProject(string path)
		{
			try
			{
				return XDocument.Load(path);
			}
			catch (Exception)
			{
				return null;
			}
		}

		private static string GetAttribute(XElement element, string name)
		{
			foreach (XAttribute attribute in element.Attributes())
			{
				if (string.Equals(attribute.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))
				{
					return attribute.Value;
				}
			}
			return null;
		}

		private static string CombinePath(string directory, string relative)
		{
			if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(relative)) return null;
			try
			{
				return Path.GetFullPath(Path.Combine(directory, relative.Replace('\\', Path.DirectorySeparatorChar)));
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// <para>去掉注释与字符串字面量，避免把注释中的 class 等关键字误判为类型声明</para>
		/// </summary>
		private static string StripCommentsAndStrings(string content)
		{
			var builder = new System.Text.StringBuilder(content.Length);
			int i = 0;
			while (i < content.Length)
			{
				char c = content[i];
				if (c == '/' && i + 1 < content.Length && content[i + 1] == '/')
				{
					while (i < content.Length && content[i] != '\r' && content[i] != '\n') i++;
					continue;
				}
				if (c == '/' && i + 1 < content.Length && content[i + 1] == '*')
				{
					i += 2;
					while (i + 1 < content.Length && !(content[i] == '*' && content[i + 1] == '/')) i++;
					i = Math.Min(content.Length, i + 2);
					builder.Append(' ');
					continue;
				}
				if (c == '"' || c == '\'')
				{
					char quote = c;
					i++;
					while (i < content.Length)
					{
						if (content[i] == '\\')
						{
							i += 2;
							continue;
						}
						if (content[i] == quote)
						{
							i++;
							break;
						}
						i++;
					}
					builder.Append(' ');
					continue;
				}
				builder.Append(c);
				i++;
			}
			return builder.ToString();
		}

		/// <summary>
		/// 枚举项目中的 C# 源文件（跳过编译输出目录）
		/// </summary>
		private static IEnumerable<string> EnumerateSourceFiles(string root)
		{
			var stack = new Stack<string>();
			stack.Push(root);
			while (stack.Count > 0)
			{
				string directory = stack.Pop();
				string[] files;
				try
				{
					files = Directory.GetFiles(directory, "*.cs");
				}
				catch (Exception)
				{
					continue;
				}
				foreach (string file in files) yield return file;

				string[] subDirectories;
				try
				{
					subDirectories = Directory.GetDirectories(directory);
				}
				catch (Exception)
				{
					continue;
				}
				foreach (string sub in subDirectories)
				{
					string name = Path.GetFileName(sub);
					bool excluded = false;
					foreach (string item in _excludedDirectories)
					{
						if (string.Equals(name, item, StringComparison.OrdinalIgnoreCase))
						{
							excluded = true;
							break;
						}
					}
					if (!excluded) stack.Push(sub);
				}
			}
		}

		#endregion
	}
}
