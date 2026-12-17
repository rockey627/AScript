using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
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

		#region 扫描结果

		/// <summary>源文件扫描得到的命名空间</summary>
		private static List<string> _sourceNamespaces = new List<string>();

		/// <summary>源文件扫描得到的「命名空间 → 类型名」</summary>
		private static Dictionary<string, List<string>> _sourceTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

		/// <summary>程序集扫描得到的命名空间</summary>
		private static List<string> _assemblyNamespaces = new List<string>();

		/// <summary>程序集扫描得到的「命名空间 → 类型名」</summary>
		private static Dictionary<string, List<string>> _assemblyTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

		/// <summary>程序集扫描得到的「类型全名 → 类型」</summary>
		private static Dictionary<string, Type> _assemblyTypesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);

		/// <summary>程序集扫描得到的「类型名 → 类型」</summary>
		private static Dictionary<string, Type> _assemblyTypesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

		/// <summary>扫描过的程序集路径（用于索引 XML 文档注释）</summary>
		private static List<string> _assemblyPaths = new List<string>();

		/// <summary>扫描过的程序集的文件特征（用于判断项目是否重新编译过）</summary>
		private static string _assemblySignature;

		/// <summary>各项目自身的编译产物路径（重新编译后这些文件会变化）</summary>
		private static List<string> _assemblyOutputPaths = new List<string>();

		/// <summary>进程内已加载程序集扫描得到的命名空间</summary>
		private static List<string> _runtimeNamespaces = new List<string>();

		/// <summary>进程内已加载程序集扫描得到的「命名空间 → 类型名」</summary>
		private static Dictionary<string, List<string>> _runtimeTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

		/// <summary>进程内已加载程序集扫描得到的「类型全名 → 类型」</summary>
		private static Dictionary<string, Type> _runtimeTypesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);

		/// <summary>进程内已加载程序集扫描得到的「类型名 → 类型」</summary>
		private static Dictionary<string, Type> _runtimeTypesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

		private static bool _runtimeScanning;
		private static DateTime _runtimeScanTime = DateTime.MinValue;

		/// <summary>核心程序集（框架基础库）扫描得到的命名空间</summary>
		private static List<string> _coreNamespaces = new List<string>();

		/// <summary>核心程序集扫描得到的「命名空间 → 类型名」</summary>
		private static Dictionary<string, List<string>> _coreTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

		/// <summary>核心程序集扫描得到的「类型全名 → 类型」</summary>
		private static Dictionary<string, Type> _coreTypesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);

		/// <summary>核心程序集扫描得到的「类型名 → 类型」</summary>
		private static Dictionary<string, Type> _coreTypesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

		private static bool _coreScanned;

		/// <summary>
		/// 需要同步扫描的核心程序集（进程内已加载的框架基础库）
		/// </summary>
		private static readonly string[] _coreAssemblyNames = new[]
		{
			"mscorlib", "System", "System.Core", "System.Runtime", "netstandard",
			"System.Data", "System.Xml", "System.Xml.Linq", "System.Numerics",
		};

		/// <summary>
		/// <para>常用的框架命名空间</para>
		/// <para>扫描程序集需要时间，先用这份常用清单兜底，保证「System.」之类的点号补全立刻可用</para>
		/// </summary>
		private static readonly string[] _wellKnownNamespaces = new[]
		{
			"System", "System.Collections", "System.Collections.Concurrent", "System.Collections.Generic",
			"System.Collections.ObjectModel", "System.Collections.Specialized", "System.ComponentModel",
			"System.Diagnostics", "System.Globalization", "System.IO", "System.Linq",
			"System.Linq.Expressions", "System.Net", "System.Net.Http", "System.Reflection",
			"System.Resources", "System.Runtime", "System.Runtime.InteropServices", "System.Security",
			"System.Text", "System.Text.RegularExpressions", "System.Threading",
			"System.Threading.Tasks", "System.Xml", "System.Xml.Linq",
		};

		/// <summary>合并后的命名空间</summary>
		private static List<string> _namespaces = new List<string>();

		/// <summary>合并后的「命名空间 → 类型名」</summary>
		private static Dictionary<string, List<string>> _typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

		/// <summary>合并后的类型名</summary>
		private static List<string> _typeNames = new List<string>();

		/// <summary>合并后的类型全名（命名空间.类型名）</summary>
		private static List<string> _typeFullNames = new List<string>();

		/// <summary>「类型名 → 类型全名」</summary>
		private static Dictionary<string, string> _typeFullNameBySimpleName = new Dictionary<string, string>(StringComparer.Ordinal);

		/// <summary>合并后的「命名空间 → CLR 类型」（用于查找扩展方法）</summary>
		private static Dictionary<string, List<Type>> _clrTypesByNamespace = new Dictionary<string, List<Type>>(StringComparer.Ordinal);

		/// <summary>当前项目的命名空间</summary>
		private static string _currentNamespace;

		/// <summary>类型的注释（XML 文档）</summary>
		private static readonly Dictionary<string, string> _typeSummaries = new Dictionary<string, string>(StringComparer.Ordinal);

		/// <summary>成员的注释（XML 文档）</summary>
		private static readonly Dictionary<string, string> _memberSummaries = new Dictionary<string, string>(StringComparer.Ordinal);

		#endregion

		/// <summary>
		/// 初始化时先合并一次结果，保证常用命名空间立即可用
		/// </summary>
		static TemplateProjectInfo()
		{
			MergeResults();
		}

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
				MergeResults();
			}
		}

		/// <summary>
		/// <para>预先触发扫描，让首次补全时数据已经就绪</para>
		/// <para>文档打开时调用即可，扫描本身在后台线程中进行</para>
		/// </summary>
		public static void WarmUp()
		{
			EnsureScanned();
		}

		#region 查询

		/// <summary>
		/// 当前项目中的命名空间（完整名称）
		/// </summary>
		public static IReadOnlyList<string> Namespaces
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					return _namespaces;
				}
			}
		}

		/// <summary>
		/// 当前项目中的类型名（不含命名空间）
		/// </summary>
		public static IReadOnlyList<string> TypeNames
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					return _typeNames;
				}
			}
		}

		/// <summary>
		/// 当前项目中的类型全名（命名空间.类型名）
		/// </summary>
		public static IReadOnlyList<string> TypeFullNames
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					return _typeFullNames;
				}
			}
		}

		/// <summary>
		/// <para>获取某个命名空间的直接子命名空间名</para>
		/// <para>例如 "System" 对应 "System.Collections"、"System.Text"，返回 "Collections"、"Text"</para>
		/// </summary>
		/// <param name="prefix">命名空间前缀</param>
		public static IReadOnlyList<string> GetChildNamespaceNames(string prefix)
		{
			var result = new List<string>();
			if (prefix == null) return result;
			EnsureScanned();
			lock (_sync)
			{
				string start = prefix.Length == 0 ? string.Empty : prefix + ".";
				var seen = new HashSet<string>(StringComparer.Ordinal);
				foreach (string ns in _namespaces)
				{
					if (ns.Length <= start.Length) continue;
					if (!ns.StartsWith(start, StringComparison.Ordinal)) continue;
					string rest = ns.Substring(start.Length);
					int dot = rest.IndexOf('.');
					string segment = dot < 0 ? rest : rest.Substring(0, dot);
					if (segment.Length == 0) continue;
					if (seen.Add(segment)) result.Add(segment);
				}
			}
			return result;
		}

		/// <summary>
		/// 获取某个命名空间中的类型名
		/// </summary>
		/// <param name="ns">命名空间</param>
		public static IReadOnlyList<string> GetTypesInNamespace(string ns)
		{
			EnsureScanned();
			lock (_sync)
			{
				List<string> list;
				if (ns != null && _typesByNamespace.TryGetValue(ns, out list))
				{
					return list.ToArray();
				}
				return new string[0];
			}
		}

		/// <summary>
		/// 是否是命名空间（或命名空间的前缀）
		/// </summary>
		/// <param name="prefix">名称</param>
		public static bool IsNamespacePrefix(string prefix)
		{
			if (string.IsNullOrEmpty(prefix)) return true;
			EnsureScanned();
			lock (_sync)
			{
				string start = prefix + ".";
				foreach (string ns in _namespaces)
				{
					if (string.Equals(ns, prefix, StringComparison.Ordinal)) return true;
					if (ns.StartsWith(start, StringComparison.Ordinal)) return true;
				}
			}
			return false;
		}

		/// <summary>
		/// <para>当前项目的命名空间</para>
		/// <para>取自项目文件中的 RootNamespace，没有时使用项目源文件中最常见的命名空间</para>
		/// </summary>
		public static string CurrentNamespace
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					return _currentNamespace;
				}
			}
		}

		/// <summary>
		/// 当前项目源文件中的命名空间
		/// </summary>
		public static IReadOnlyList<string> SourceNamespaces
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					return _sourceNamespaces;
				}
			}
		}

		/// <summary>
		/// <para>获取某个命名空间中的 CLR 类型</para>
		/// <para>用于查找命名空间中的扩展方法</para>
		/// </summary>
		/// <param name="ns">命名空间</param>
		public static IReadOnlyList<Type> GetClrTypesInNamespace(string ns)
		{
			var result = new List<Type>();
			if (string.IsNullOrEmpty(ns)) return result;
			EnsureScanned();
			lock (_sync)
			{
				List<Type> list;
				if (_clrTypesByNamespace.TryGetValue(ns, out list)) result.AddRange(list);
			}
			return result;
		}

		/// <summary>
		/// <para>获取类型的完整名称（命名空间.类型名）</para>
		/// <para>只查已经扫描好的结果，不做同步的磁盘与反射操作，</para>
		/// <para>避免悬停提示时卡住界面</para>
		/// </summary>
		/// <param name="simpleName">类型名</param>
		public static string GetTypeFullName(string simpleName)
		{
			if (string.IsNullOrEmpty(simpleName)) return null;
			EnsureScanned();
			lock (_sync)
			{
				string full;
				if (_typeFullNameBySimpleName.TryGetValue(simpleName, out full)) return full;
			}
			return null;
		}

		/// <summary>
		/// <para>按名称查找类型</para>
		/// <para>支持简单名（List、StringBuilder）与完整名（System.Text.StringBuilder）</para>
		/// <para>检索顺序与单文件生成器完全一致：当前项目优先</para>
		/// </summary>
		/// <param name="name">类型名</param>
		public static Type ResolveType(string name)
		{
			return ResolveType(name, null);
		}

		/// <summary>
		/// <para>按名称查找类型（智能提示入口）</para>
		/// <para>与单文件生成器共用同一套检索规则（当前项目优先），</para>
		/// <para>但只查「当前项目自己的产物 + 已有的扫描结果」，</para>
		/// <para>不会同步遍历整个项目范围，避免界面卡住</para>
		/// </summary>
		/// <param name="name">类型名</param>
		/// <param name="preferredNamespaces">优先匹配的命名空间（为空时按当前文档统一计算）</param>
		public static Type ResolveType(string name, ICollection<string> preferredNamespaces)
		{
			if (string.IsNullOrEmpty(name)) return null;
			string key = name.Trim();
			if (key.Length == 0) return null;
			EnsureScanned();

			string documentPath;
			lock (_sync)
			{
				documentPath = _documentPath;
			}

			string fullName = null;
			string simpleName = key;
			int dot = key.LastIndexOf('.');
			if (dot > 0 && dot < key.Length - 1)
			{
				fullName = key;
				simpleName = key.Substring(dot + 1);
			}
			ICollection<string> preferred = GetPreferredNamespaces(documentPath, preferredNamespaces);

			// 1、当前项目自己的编译产物（与单文件生成器同样的优先级）
			Type found = ResolveTypeInCurrentProject(fullName, simpleName, documentPath, preferred);
			if (found != null) return found;

			// 2、后台扫描的结果
			lock (_sync)
			{
				Type type;
				if (_assemblyTypesByFullName.TryGetValue(key, out type)) return type;
				if (_assemblyTypesBySimpleName.TryGetValue(key, out type)) return type;
				if (_runtimeTypesByFullName.TryGetValue(key, out type)) return type;
				if (_runtimeTypesBySimpleName.TryGetValue(key, out type)) return type;
				if (_coreTypesByFullName.TryGetValue(key, out type)) return type;
				if (_coreTypesBySimpleName.TryGetValue(key, out type)) return type;
			}

			// 3、进程内已加载的程序集里直接查找，扫描尚未完成时也能立即得到结果
			return FindLoadedType(key);
		}

		/// <summary>
		/// <para>在当前项目自己的编译产物中查找类型</para>
		/// <para>范围最小（只有当前项目的产物），在界面线程上执行也不会卡住，</para>
		/// <para>查找结果与单文件生成器一致（当前项目优先）</para>
		/// </summary>
		private static Type ResolveTypeInCurrentProject(string fullName, string simpleName, string documentPath,
			ICollection<string> preferredNamespaces)
		{
			if (string.IsNullOrEmpty(documentPath)) return null;
			string project = FindNearestProject(documentPath);
			if (string.IsNullOrEmpty(project)) return null;

			List<string> outputs;
			try
			{
				outputs = new List<string>(ResolveProjectOutputs(project));
			}
			catch (Exception)
			{
				return null;
			}
			if (outputs.Count == 0) return null;

			// 同一个项目的多个产物内容相同，只看兼容度最高的那一批，
			// 避免把 net45、netstandard2.0、net10.0 的产物全部加载一遍
			int best = int.MinValue;
			foreach (string path in outputs)
			{
				int score = GetFrameworkScore(path);
				if (score > best) best = score;
			}

			foreach (string path in outputs)
			{
				if (GetFrameworkScore(path) != best) continue;
				// 先按「命名空间可见、非嵌套」找，找不到再放宽条件
				Type type = FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, true, false);
				if (type != null) return type;
			}
			foreach (string path in outputs)
			{
				if (GetFrameworkScore(path) != best) continue;
				Type type = FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, false, true);
				if (type != null) return type;
			}
			return null;
		}

		/// <summary>
		/// 在进程内已加载的程序集中查找类型
		/// </summary>
		private static Type FindLoadedType(string fullName)
		{
			try
			{
				foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
				{
					Type type;
					try
					{
						type = assembly.GetType(fullName, false);
					}
					catch (Exception)
					{
						continue;
					}
					if (type != null) return type;
				}
			}
			catch (Exception)
			{
				// 忽略查找过程中的异常
			}
			return null;
		}

		/// <summary>
		/// 获取类型的注释（来自 XML 文档）
		/// </summary>
		/// <param name="type">类型</param>
		public static string GetTypeSummary(Type type)
		{
			if (type == null) return null;
			string key = "T:" + GetDocName(type);
			lock (_sync)
			{
				string summary;
				return _typeSummaries.TryGetValue(key, out summary) ? summary : null;
			}
		}

		/// <summary>
		/// 获取成员的注释（来自 XML 文档）
		/// </summary>
		/// <param name="declaringType">声明该成员的类型</param>
		/// <param name="member">成员</param>
		public static string GetMemberSummary(Type declaringType, MemberInfo member)
		{
			if (declaringType == null || member == null) return null;
			string prefix = GetMemberPrefix(member);
			if (prefix == null) return null;
			string key = prefix + ":" + GetDocName(declaringType) + "." + member.Name;
			lock (_sync)
			{
				string summary;
				if (_memberSummaries.TryGetValue(key, out summary)) return summary;
			}
			return null;
		}

		/// <summary>
		/// XML 文档中成员 ID 的前缀（T:、M:、P:、F:、E:）
		/// </summary>
		private static string GetMemberPrefix(MemberInfo member)
		{
			if (member is MethodInfo) return "M";
			if (member is PropertyInfo) return "P";
			if (member is FieldInfo) return "F";
			if (member is EventInfo) return "E";
			if (member is TypeInfo) return "T";
			return null;
		}

		/// <summary>
		/// XML 文档中类型的名称（嵌套类型用 . 分隔）
		/// </summary>
		private static string GetDocName(Type type)
		{
			string full = type.FullName ?? type.Name;
			return full.Replace('+', '.');
		}

		#endregion

		#region 项目范围与类型解析（智能提示与单文件生成器共用）

		/// <summary>项目范围内程序集路径的缓存有效期（秒）</summary>
		private const int ScopeCacheSeconds = 60;

		/// <summary>文档路径 -> 项目范围内的程序集路径（按优先级排序）</summary>
		private static readonly Dictionary<string, ScopePathCache> _scopePaths =
			new Dictionary<string, ScopePathCache>(StringComparer.OrdinalIgnoreCase);

		/// <summary>程序集路径 -> 类型简单名索引</summary>
		private static readonly Dictionary<string, ScopeNameIndex> _scopeNameIndexes =
			new Dictionary<string, ScopeNameIndex>(StringComparer.OrdinalIgnoreCase);

		/// <summary>进程内已加载程序集的类型简单名索引</summary>
		private static readonly Dictionary<string, Dictionary<string, List<Type>>> _loadedNameIndexes =
			new Dictionary<string, Dictionary<string, List<Type>>>(StringComparer.Ordinal);

		/// <summary>文档路径 -> 当前文档中可见的命名空间</summary>
		private static readonly Dictionary<string, NamespaceCache> _preferredNamespaces =
			new Dictionary<string, NamespaceCache>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// <para>按「当前项目优先」的顺序解析类型</para>
		/// <para>智能提示与单文件生成器共用这一套逻辑，保证两边得到的类型一致</para>
		/// </summary>
		/// <param name="name">类型名，支持简单名与命名空间全名</param>
		/// <param name="documentPath">模板文件路径，用于确定所在项目</param>
		/// <param name="preferredNamespaces">优先匹配的命名空间（为空时按当前文档统一计算）</param>
		internal static Type ResolveTypeByName(string name, string documentPath, ICollection<string> preferredNamespaces)
		{
			if (string.IsNullOrEmpty(name)) return null;
			string key = name.Trim();
			if (key.Length == 0) return null;

			string fullName = null;
			string simpleName = key;
			int dot = key.LastIndexOf('.');
			if (dot > 0 && dot < key.Length - 1)
			{
				fullName = key;
				simpleName = key.Substring(dot + 1);
			}

			// 优先匹配的命名空间：两边按同一份规则计算（见 GetSharedPreferredNamespaces），
			// 调用方额外给出的命名空间再追加进来
			ICollection<string> preferred = GetPreferredNamespaces(documentPath, preferredNamespaces);

			// 1、当前项目及其引用的项目、程序集
			Type type = ResolveTypeInScope(fullName, simpleName, documentPath, preferred);
			if (type != null) return type;

			// 2、进程内已经加载的程序集
			type = FindTypeInLoadedAssemblies(fullName, simpleName, preferred);
			if (type != null) return type;

			// 3、目标框架的引用程序集
			return ResolveTypeInFramework(fullName, simpleName, documentPath, preferred);
		}

		/// <summary>
		/// <para>取得优先匹配的命名空间</para>
		/// <para>默认按「当前文档的可见命名空间」计算，智能提示与单文件生成器得到同一份，</para>
		/// <para>因此遇到同名类型时两边挑中的是同一个</para>
		/// </summary>
		/// <param name="documentPath">模板文件路径</param>
		/// <param name="extraNamespaces">调用方额外给出的命名空间</param>
		private static ICollection<string> GetPreferredNamespaces(string documentPath,
			ICollection<string> extraNamespaces)
		{
			List<string> result = GetSharedPreferredNamespaces(documentPath);
			if (extraNamespaces != null)
			{
				var seen = new HashSet<string>(result, StringComparer.Ordinal);
				foreach (string ns in extraNamespaces)
				{
					if (string.IsNullOrEmpty(ns)) continue;
					if (seen.Add(ns)) result.Add(ns);
				}
			}
			return result;
		}

		/// <summary>
		/// <para>当前文档中可见的命名空间（类型同名时的挑选依据）</para>
		/// <para>与 C# 的规则一致：默认引入的命名空间 + 当前项目的命名空间 + 模板中 @using 声明的命名空间</para>
		/// <para>智能提示与单文件生成器都用这一份，保证两边选出同一个类型</para>
		/// </summary>
		/// <param name="documentPath">模板文件路径</param>
		internal static List<string> GetSharedPreferredNamespaces(string documentPath)
		{
			if (string.IsNullOrEmpty(documentPath)) return new List<string>();

			// 模板文件改动后要重新计算（每次解析类型都会用到，不能每次都读文件）
			DateTime writeTime = GetFileWriteTime(documentPath);
			lock (_sync)
			{
				NamespaceCache cached;
				if (_preferredNamespaces.TryGetValue(documentPath, out cached)
					&& cached.WriteTime == writeTime
					&& (DateTime.Now - cached.Time).TotalSeconds < ScopeCacheSeconds)
				{
					return cached.Namespaces;
				}
			}

			var result = new List<string>();
			var seen = new HashSet<string>(StringComparer.Ordinal);

			// 1、默认引入的命名空间
			foreach (string ns in TemplateUsingResolver.DefaultNamespaces)
			{
				AddNamespace(result, seen, ns);
			}

			// 2、当前项目的命名空间及其上级命名空间
			string project = FindNearestProject(documentPath);
			if (!string.IsNullOrEmpty(project))
			{
				XDocument document = LoadProject(project);
				if (document != null)
				{
					string ns = GetProjectProperty(document, "RootNamespace");
					if (string.IsNullOrEmpty(ns)) ns = GetProjectProperty(document, "AssemblyName");
					foreach (string item in TemplateUsingResolver.GetNamespaceWithAncestors(ns))
					{
						AddNamespace(result, seen, item);
					}
				}
			}

			// 3、模板中 @using 声明的命名空间
			foreach (string ns in GetTemplateDeclaredNamespaces(documentPath))
			{
				AddNamespace(result, seen, ns);
			}

			lock (_sync)
			{
				_preferredNamespaces[documentPath] = new NamespaceCache
				{
					Time = DateTime.Now,
					WriteTime = writeTime,
					Namespaces = result,
				};
			}
			return result;
		}

		/// <summary>
		/// 读取模板文件中 @using 声明的命名空间
		/// </summary>
		private static List<string> GetTemplateDeclaredNamespaces(string documentPath)
		{
			var result = new List<string>();
			if (string.IsNullOrEmpty(documentPath)) return result;

			string text;
			try
			{
				text = File.ReadAllText(documentPath);
			}
			catch (Exception)
			{
				// 模板文件不存在或不可读时按没有 using 处理
				return result;
			}

			try
			{
				TemplateDocument document = TemplateDocument.Parse(text);
				result.AddRange(TemplateUsingResolver.GetDeclaredNamespaces(document));
			}
			catch (Exception)
			{
				// 模板解析失败时忽略
			}
			return result;
		}

		/// <summary>
		/// 追加命名空间（去重）
		/// </summary>
		private static void AddNamespace(List<string> result, HashSet<string> seen, string ns)
		{
			if (string.IsNullOrEmpty(ns)) return;
			if (!seen.Add(ns)) return;
			result.Add(ns);
		}

		/// <summary>
		/// 在「当前项目及其引用的项目、程序集」中查找类型
		/// </summary>
		private static Type ResolveTypeInScope(string fullName, string simpleName, string documentPath,
			ICollection<string> preferredNamespaces)
		{
			List<string> paths = BuildScopeAssemblyPaths(documentPath);

			// 第一轮：命名空间可见、非嵌套的类型。
			// 与 C# 一致，简单名只能访问 using 过的命名空间中的类型，
			// 否则第三方程序集里的同名类型（例如 Razor 的嵌套 List<T>）会遮蔽框架类型
			foreach (string path in paths)
			{
				Type type = FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, true, false);
				if (type != null) return type;
			}

			// 第二轮：命名空间可见的嵌套类型
			foreach (string path in paths)
			{
				Type type = FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, true, true);
				if (type != null) return type;
			}

			// 第三轮：当前项目自己的产物放宽条件（用户自己的代码优先）
			foreach (string path in GetCurrentProjectOutputs(documentPath))
			{
				Type type = FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, false, true);
				if (type != null) return type;
			}
			return null;
		}

		/// <summary>
		/// 当前项目自己的编译产物路径
		/// </summary>
		private static List<string> GetCurrentProjectOutputs(string documentPath)
		{
			var result = new List<string>();
			if (string.IsNullOrEmpty(documentPath)) return result;
			string project = FindNearestProject(documentPath);
			if (string.IsNullOrEmpty(project)) return result;
			try
			{
				result.AddRange(ResolveProjectOutputs(project));
			}
			catch (Exception)
			{
				// 项目文件解析失败时按没有产物处理
			}
			return result;
		}

		/// <summary>
		/// 在指定的程序集文件中查找类型
		/// </summary>
		internal static Type FindTypeInAssembly(string path, string fullName, string simpleName,
			ICollection<string> preferredNamespaces)
		{
			return FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, false, true);
		}

		/// <summary>
		/// 在指定的程序集文件中查找类型
		/// </summary>
		/// <param name="requireVisible">
		/// 是否要求类型的命名空间在当前文档中可见（与 C# 的 using 规则一致）
		/// </param>
		/// <param name="allowNested">是否接受嵌套类型</param>
		internal static Type FindTypeInAssembly(string path, string fullName, string simpleName,
			ICollection<string> preferredNamespaces, bool requireVisible, bool allowNested)
		{
			// 从内存中加载：不占用 dll 文件（否则编译输出无法覆盖）
			Assembly assembly = AssemblyMemoryLoader.Load(path);
			if (assembly == null)
			{
				// net5.0 以上的程序集无法在 .NET Framework 中加载，
				// 改用元数据（反射加载）合成一个同名的类型，
				// 这样当前项目自己的类型在两边都能检索到
				if (!IsFrameworkCompatible(path))
				{
					return MetadataTypeFactory.ResolveType(path, fullName, simpleName, preferredNamespaces,
						requireVisible, allowNested);
				}
				return null;
			}

			if (!string.IsNullOrEmpty(fullName))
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
			return SelectType(GetScopeNameIndex(path, assembly), simpleName, preferredNamespaces,
				requireVisible, allowNested);
		}

		/// <summary>
		/// 在进程内已经加载的程序集中查找类型
		/// </summary>
		private static Type FindTypeInLoadedAssemblies(string fullName, string simpleName,
			ICollection<string> preferredNamespaces)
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
				if (string.IsNullOrEmpty(fullName)) continue;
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

			// 先找命名空间可见、非嵌套的类型（与 C# 的 using 规则一致）
			foreach (Assembly assembly in assemblies)
			{
				if (assembly == null || assembly.IsDynamic) continue;
				Type type = SelectType(GetLoadedNameIndex(assembly), simpleName, preferredNamespaces, true, false);
				if (type != null) return type;
			}
			foreach (Assembly assembly in assemblies)
			{
				if (assembly == null || assembly.IsDynamic) continue;
				Type type = SelectType(GetLoadedNameIndex(assembly), simpleName, preferredNamespaces, true, true);
				if (type != null) return type;
			}
			return null;
		}

		/// <summary>
		/// 在目标框架的引用程序集中查找类型
		/// </summary>
		private static Type ResolveTypeInFramework(string fullName, string simpleName, string documentPath,
			ICollection<string> preferredNamespaces)
		{
			foreach (string project in GetProjectScope(documentPath))
			{
				foreach (string path in ResolveFrameworkAssemblies(project))
				{
					Type type = FindTypeInAssembly(path, fullName, simpleName, preferredNamespaces, true, false);
					if (type != null) return type;
				}
			}
			return null;
		}

		/// <summary>
		/// <para>取得「当前项目及其引用的项目、程序集」的程序集路径</para>
		/// <para>顺序即优先级：</para>
		/// <para>1、当前项目自身的编译产物；</para>
		/// <para>2、它引用的其他项目的编译产物（直接引用的排在前面）；</para>
		/// <para>3、当前项目直接引用的程序集；</para>
		/// <para>4、被引用项目引用的程序集；</para>
		/// <para>5、目标框架的引用程序集。</para>
		/// </summary>
		internal static List<string> BuildScopeAssemblyPaths(string documentPath)
		{
			if (string.IsNullOrEmpty(documentPath)) return new List<string>();

			lock (_sync)
			{
				ScopePathCache cache;
				if (_scopePaths.TryGetValue(documentPath, out cache)
					&& (DateTime.Now - cache.Time).TotalSeconds < ScopeCacheSeconds)
				{
					return cache.Paths;
				}
			}

			List<string> paths = BuildScopeAssemblyPathsCore(documentPath);

			lock (_sync)
			{
				_scopePaths[documentPath] = new ScopePathCache { Time = DateTime.Now, Paths = paths };
			}
			return paths;
		}

		/// <summary>
		/// 组装项目范围内的程序集路径
		/// </summary>
		private static List<string> BuildScopeAssemblyPathsCore(string documentPath)
		{
			var paths = new List<string>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			List<string> projects = GetProjectScope(documentPath);
			if (projects.Count == 0) return paths;

			// 模板所在目录下的项目是「当前项目」
			string currentDirectory = GetDirectoryName(projects[0]);
			var currentProjects = new List<string>();
			foreach (string project in projects)
			{
				if (string.Equals(GetDirectoryName(project), currentDirectory, StringComparison.OrdinalIgnoreCase))
				{
					currentProjects.Add(project);
				}
			}
			// 被引用的项目：直接引用的排在前面，再往下一层（间接引用）
			List<string> referencedProjects = GetReferencedProjects(currentProjects);

			AppendScopePaths(paths, seen, GetProjectOutputs(currentProjects));
			AppendScopePaths(paths, seen, GetProjectOutputs(referencedProjects));
			AppendScopePaths(paths, seen, GetProjectReferences(currentProjects));
			AppendScopePaths(paths, seen, GetProjectReferences(referencedProjects));
			AppendScopePaths(paths, seen, GetFrameworkReferences(projects));

			// 登记候选程序集：从内存加载的程序集没有上下文，
			// 运行时解析依赖时需要按简单名找到对应 dll
			AssemblyMemoryLoader.RegisterCandidates(paths);
			// 反射加载（net5.0 以上的程序集）同样需要按简单名找到依赖
			MetadataTypeFactory.RegisterCandidates(paths);
			return paths;
		}

		/// <summary>
		/// 追加一批程序集路径，同一批内部按目标框架兼容度排序
		/// </summary>
		private static void AppendScopePaths(List<string> paths, HashSet<string> seen, List<string> tier)
		{
			foreach (string path in SortByFramework(tier))
			{
				if (seen.Add(path)) paths.Add(path);
			}
		}

		/// <summary>
		/// 按引用深度收集被引用的项目（直接引用的排在前面）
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
					foreach (string reference in GetDirectProjectReferences(project))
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
		private static List<string> GetProjectOutputs(List<string> projects)
		{
			var result = new List<string>();
			foreach (string project in projects)
			{
				try
				{
					result.AddRange(ResolveProjectOutputs(project));
				}
				catch (Exception)
				{
					// 单个项目的解析失败不影响其它项目
				}
			}
			return result;
		}

		/// <summary>
		/// 项目引用的程序集（不含目标框架的引用程序集）
		/// </summary>
		private static List<string> GetProjectReferences(List<string> projects)
		{
			var result = new List<string>();
			foreach (string project in projects)
			{
				try
				{
					result.AddRange(ResolveAssemblies(project));
				}
				catch (Exception)
				{
					// 单个项目的解析失败不影响其它项目
				}
			}
			return result;
		}

		/// <summary>
		/// 目标框架的引用程序集
		/// </summary>
		private static List<string> GetFrameworkReferences(List<string> projects)
		{
			var result = new List<string>();
			foreach (string project in projects)
			{
				try
				{
					result.AddRange(ResolveFrameworkAssemblies(project));
				}
				catch (Exception)
				{
					// 单个项目的解析失败不影响其它项目
				}
			}
			return result;
		}

		/// <summary>
		/// 程序集的类型简单名索引
		/// </summary>
		private static Dictionary<string, List<Type>> GetScopeNameIndex(string path, Assembly assembly)
		{
			lock (_sync)
			{
				ScopeNameIndex cached;
				// 程序集重新加载后（项目重新编译）索引要一起重建
				if (_scopeNameIndexes.TryGetValue(path, out cached) && ReferenceEquals(cached.Assembly, assembly))
				{
					return cached.Index;
				}
			}

			Dictionary<string, List<Type>> index = BuildNameIndex(assembly);

			lock (_sync)
			{
				_scopeNameIndexes[path] = new ScopeNameIndex { Assembly = assembly, Index = index };
			}
			return index;
		}

		/// <summary>
		/// 进程内已加载程序集的类型简单名索引
		/// </summary>
		private static Dictionary<string, List<Type>> GetLoadedNameIndex(Assembly assembly)
		{
			string key = assembly.FullName ?? assembly.GetName().Name;
			lock (_sync)
			{
				Dictionary<string, List<Type>> cached;
				if (_loadedNameIndexes.TryGetValue(key, out cached)) return cached;
			}

			Dictionary<string, List<Type>> index = BuildNameIndex(assembly);

			lock (_sync)
			{
				_loadedNameIndexes[key] = index;
			}
			return index;
		}

		/// <summary>
		/// 建立「类型简单名 -> 类型列表」的索引，公开类型排在前面
		/// </summary>
		private static Dictionary<string, List<Type>> BuildNameIndex(Assembly assembly)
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
			if (types == null)
			{
				// 缺少依赖时 GetTypes 会整体失败，退回到只取导出类型
				try
				{
					types = assembly.GetExportedTypes();
				}
				catch (Exception)
				{
					types = null;
				}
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
		/// <param name="requireVisible">
		/// 是否要求类型的命名空间在当前文档中可见（与 C# 的 using 规则一致）
		/// </param>
		/// <param name="allowNested">
		/// 是否接受嵌套类型。嵌套类型（例如 Razor 的 SpecializedCollections+Empty+List&lt;T&gt;）
		/// 很容易遮蔽同名的常规类型，默认不接受
		/// </param>
		private static Type SelectType(Dictionary<string, List<Type>> index, string simpleName,
			ICollection<string> preferredNamespaces, bool requireVisible, bool allowNested)
		{
			if (index == null) return null;

			List<Type> candidates;
			if (!index.TryGetValue(simpleName, out candidates) || candidates.Count == 0) return null;

			if (requireVisible)
			{
				List<Type> visible = new List<Type>();
				foreach (Type type in candidates)
				{
					if (!IsNamespaceVisible(type, preferredNamespaces)) continue;
					visible.Add(type);
				}
				if (visible.Count == 0) return null;
				candidates = visible;
			}

			if (!allowNested)
			{
				List<Type> topLevel = new List<Type>();
				foreach (Type type in candidates)
				{
					if (IsNestedType(type)) continue;
					topLevel.Add(type);
				}
				if (topLevel.Count == 0) return null;
				candidates = topLevel;
			}

			if (candidates.Count == 1) return candidates[0];

			if (preferredNamespaces != null)
			{
				foreach (string ns in preferredNamespaces)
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

		/// <summary>
		/// 是否是嵌套类型（FullName 里带 '+'）
		/// </summary>
		private static bool IsNestedType(Type type)
		{
			string full = type?.FullName;
			return full != null && full.IndexOf('+') >= 0;
		}

		/// <summary>
		/// <para>类型的命名空间在当前文档中是否可见</para>
		/// <para>与 C# 的规则一致：只有 using 过的命名空间中的类型才能用简单名访问</para>
		/// </summary>
		private static bool IsNamespaceVisible(Type type, ICollection<string> preferredNamespaces)
		{
			if (type == null) return false;
			if (preferredNamespaces == null || preferredNamespaces.Count == 0) return true;
			string ns = type.Namespace;
			if (string.IsNullOrEmpty(ns)) return true;
			foreach (string preferred in preferredNamespaces)
			{
				if (string.IsNullOrEmpty(preferred)) continue;
				if (string.Equals(ns, preferred, StringComparison.Ordinal)) return true;
				if (ns.StartsWith(preferred + ".", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 目录名（出错时返回空串）
		/// </summary>
		private static string GetDirectoryName(string path)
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
		/// 项目范围内程序集路径的缓存
		/// </summary>
		private sealed class ScopePathCache
		{
			public DateTime Time { get; set; }
			public List<string> Paths { get; set; }
		}

		/// <summary>
		/// 类型简单名索引的缓存
		/// </summary>
		private sealed class ScopeNameIndex
		{
			/// <summary>索引对应的程序集（重新加载后索引要重建）</summary>
			public Assembly Assembly { get; set; }

			/// <summary>类型简单名 -> 类型列表</summary>
			public Dictionary<string, List<Type>> Index { get; set; }
		}

		/// <summary>
		/// 当前文档中可见的命名空间的缓存
		/// </summary>
		private sealed class NamespaceCache
		{
			/// <summary>计算时间</summary>
			public DateTime Time { get; set; }

			/// <summary>模板文件的修改时间（改动后要重新计算）</summary>
			public DateTime WriteTime { get; set; }

			/// <summary>可见的命名空间</summary>
			public List<string> Namespaces { get; set; }
		}

		#endregion

		#region 扫描

		/// <summary>
		/// <para>缓存过期时重新扫描</para>
		/// <para>源文件扫描很快，直接执行；程序集扫描较慢，放到后台线程，避免卡住补全</para>
		/// </summary>
		private static void EnsureScanned()
		{
			// 核心程序集扫描很快，先同步完成，保证点号补全立即可用
			ScanCoreFramework();

			string documentPath;
			bool needSource = false;
			bool needAssembly = false;
			bool needRuntime = false;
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
					&& (_assemblyScanTime == DateTime.MinValue
						|| (DateTime.Now - _assemblyScanTime).TotalSeconds >= AssemblyCacheSeconds
						|| IsAssemblyChanged()))
				{
					_assemblyScanning = true;
					needAssembly = true;
				}
				if (!_runtimeScanning
					&& (_runtimeScanTime == DateTime.MinValue || (DateTime.Now - _runtimeScanTime).TotalSeconds >= AssemblyCacheSeconds))
				{
					_runtimeScanning = true;
					needRuntime = true;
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
						MergeResults();
					}
				}
			}

			if (needRuntime)
			{
				// 进程内已加载的程序集：不需要读磁盘，结果马上就能用
				_ = System.Threading.Tasks.Task.Run(() =>
				{
					try
					{
						ScanRuntimeAssemblies();
					}
					catch (Exception)
					{
						// 忽略后台扫描的异常
					}
					finally
					{
						lock (_sync)
						{
							_runtimeScanTime = DateTime.Now;
							_runtimeScanning = false;
							MergeResults();
						}
					}
				});
			}

			if (needAssembly)
			{
				_ = System.Threading.Tasks.Task.Run(() =>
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
							MergeResults();
						}
					}

					// XML 文档注释单独后台索引，不影响类型扫描的完成时间
					_ = System.Threading.Tasks.Task.Run(() => IndexAssemblyDocs());
				});
			}
		}

		/// <summary>
		/// 找到当前项目的所有项目文件（当前项目 + 它引用的项目）
		/// </summary>
		internal static List<string> GetProjectScope(string documentPath)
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
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);

			// 当前项目（文档所在的项目）单独记录，用于确定「当前命名空间」
			string currentProject = FindNearestProject(documentPath);
			var currentProjectNamespaces = new List<string>();

			foreach (string project in GetProjectScope(documentPath))
			{
				List<string> own = string.Equals(project, currentProject, StringComparison.OrdinalIgnoreCase)
					? currentProjectNamespaces
					: null;
				ScanProjectSource(project, namespaces, namespaceSet, typesByNamespace, typeSet, own);
			}

			string currentNamespace = ResolveCurrentNamespace(currentProject, currentProjectNamespaces);

			lock (_sync)
			{
				_sourceNamespaces = namespaces;
				_sourceTypesByNamespace = typesByNamespace;
				_currentNamespace = currentNamespace;
			}
		}

		/// <summary>
		/// 从文档所在目录向上查找当前项目的项目文件
		/// </summary>
		private static string FindNearestProject(string documentPath)
		{
			string directory;
			try
			{
				directory = Path.GetDirectoryName(documentPath);
			}
			catch (Exception)
			{
				return null;
			}
			if (string.IsNullOrEmpty(directory)) return null;

			string current = directory;
			for (int i = 0; i < 10 && !string.IsNullOrEmpty(current); i++)
			{
				try
				{
					string[] files = Directory.GetFiles(current, "*.csproj");
					if (files.Length > 0)
					{
						Array.Sort(files, StringComparer.OrdinalIgnoreCase);
						return Path.GetFullPath(files[0]);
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
			return null;
		}

		/// <summary>
		/// <para>确定当前项目的命名空间</para>
		/// <para>优先使用项目文件中的 RootNamespace，其次使用 AssemblyName，</para>
		/// <para>最后使用项目源文件中最常见的命名空间</para>
		/// </summary>
		private static string ResolveCurrentNamespace(string projectFile, List<string> projectNamespaces)
		{
			if (!string.IsNullOrEmpty(projectFile))
			{
				XDocument document = LoadProject(projectFile);
				if (document != null)
				{
					string root = GetProjectProperty(document, "RootNamespace");
					if (!string.IsNullOrEmpty(root)) return root;
					string assembly = GetProjectProperty(document, "AssemblyName");
					if (!string.IsNullOrEmpty(assembly)) return assembly;
				}
			}
			if (projectNamespaces == null || projectNamespaces.Count == 0) return null;

			// 取最常见的命名空间
			var counts = new Dictionary<string, int>(StringComparer.Ordinal);
			string best = null;
			int bestCount = 0;
			foreach (string ns in projectNamespaces)
			{
				if (string.IsNullOrEmpty(ns)) continue;
				int count;
				counts.TryGetValue(ns, out count);
				count++;
				counts[ns] = count;
				if (count > bestCount)
				{
					bestCount = count;
					best = ns;
				}
			}
			return best;
		}

		/// <summary>
		/// 扫描引用程序集中的命名空间与导出类型
		/// </summary>
		private static void ScanAssemblies(string documentPath)
		{
			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);
			var typesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);
			var paths = new List<string>();
			var outputs = new List<string>();

			// 与单文件生成器共用同一套「项目范围」：当前项目的产物排在最前面
			paths.AddRange(BuildScopeAssemblyPaths(documentPath));

			foreach (string project in GetProjectScope(documentPath))
			{
				try
				{
					// 项目自己编译出来的程序集：其中的类型可以补全成员
					outputs.AddRange(ResolveProjectOutputs(project));
				}
				catch (Exception)
				{
					// 单个项目的引用解析失败不影响其它项目
				}
			}

			foreach (string path in paths)
			{
				try
				{
					ScanAssembly(path, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
				}
				catch (Exception)
				{
					// 单个程序集加载失败（例如缺少依赖）不能影响其它程序集，
					// 否则当前项目自己的类型也会一起丢失
				}
			}

			lock (_sync)
			{
				_assemblyNamespaces = namespaces;
				_assemblyTypesByNamespace = typesByNamespace;
				_assemblyTypesByFullName = typesByFullName;
				_assemblyTypesBySimpleName = typesBySimpleName;
				_assemblyPaths = paths;
				_assemblyOutputPaths = new List<string>(outputs);
				_assemblySignature = ComputeAssemblySignature(_assemblyOutputPaths);
			}
		}

		/// <summary>
		/// 计算程序集文件的特征（路径 + 修改时间 + 大小）
		/// </summary>
		private static string ComputeAssemblySignature(List<string> paths)
		{
			if (paths == null || paths.Count == 0) return string.Empty;
			var builder = new StringBuilder();
			foreach (string path in paths)
			{
				builder.Append(path);
				try
				{
					var info = new FileInfo(path);
					builder.Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('|').Append(info.Length);
				}
				catch (Exception)
				{
					builder.Append("|missing");
				}
				builder.Append(';');
			}
			return builder.ToString();
		}

		/// <summary>
		/// 扫描过的程序集是否已经变化（项目重新编译过）
		/// </summary>
		/// <remarks>调用方需要持有 _sync 锁</remarks>
		private static bool IsAssemblyChanged()
		{
			return !string.Equals(ComputeAssemblySignature(_assemblyOutputPaths), _assemblySignature, StringComparison.Ordinal);
		}

		/// <summary>
		/// <para>扫描进程内已经加载的核心程序集（框架基础库）</para>
		/// <para>这些程序集包含 System.Text、System.Collections 等常用命名空间与类型，</para>
		/// <para>扫描很快，在第一次补全之前同步完成，保证点号补全立刻可用</para>
		/// </summary>
		private static void ScanCoreFramework()
		{
			lock (_sync)
			{
				if (_coreScanned) return;
				_coreScanned = true;
			}

			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);
			var typesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

			Assembly[] assemblies;
			try
			{
				assemblies = AppDomain.CurrentDomain.GetAssemblies();
			}
			catch (Exception)
			{
				return;
			}
			foreach (Assembly assembly in assemblies)
			{
				if (assembly == null || assembly.IsDynamic) continue;
				string simpleName;
				try
				{
					simpleName = assembly.GetName().Name;
				}
				catch (Exception)
				{
					continue;
				}
				if (string.IsNullOrEmpty(simpleName)) continue;
				if (Array.IndexOf(_coreAssemblyNames, simpleName) < 0) continue;
				CollectTypes(assembly, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
			}

			lock (_sync)
			{
				_coreNamespaces = namespaces;
				_coreTypesByNamespace = typesByNamespace;
				_coreTypesByFullName = typesByFullName;
				_coreTypesBySimpleName = typesBySimpleName;
				MergeResults();
			}
		}

		/// <summary>
		/// <para>扫描进程内已经加载的程序集</para>
		/// <para>这些程序集不需要读磁盘，可以很快得到 System 等常用命名空间与类型</para>
		/// </summary>
		private static void ScanRuntimeAssemblies()
		{
			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);
			var typesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

			Assembly[] assemblies;
			try
			{
				assemblies = AppDomain.CurrentDomain.GetAssemblies();
			}
			catch (Exception)
			{
				return;
			}
			foreach (Assembly assembly in assemblies)
			{
				if (assembly == null || assembly.IsDynamic) continue;
				CollectTypes(assembly, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
			}

			lock (_sync)
			{
				_runtimeNamespaces = namespaces;
				_runtimeTypesByNamespace = typesByNamespace;
				_runtimeTypesByFullName = typesByFullName;
				_runtimeTypesBySimpleName = typesBySimpleName;
			}
		}

		/// <summary>
		/// 收集程序集中导出的命名空间与类型
		/// </summary>
		private static void CollectTypes(Assembly assembly, List<string> namespaces, HashSet<string> namespaceSet,
			Dictionary<string, List<string>> typesByNamespace, HashSet<string> typeSet,
			Dictionary<string, Type> typesByFullName, Dictionary<string, Type> typesBySimpleName)
		{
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
				// 缺少依赖时 GetExportedTypes 会整体失败，
				// 退回到 GetTypes()，至少把还能加载的类型收集起来
				exported = GetPartialTypes(assembly);
				if (exported.Length == 0) return;
			}

			foreach (Type type in exported)
			{
				if (type == null) continue;
				string ns = type.Namespace ?? string.Empty;
				if (ns.Length > 0 && namespaceSet.Add(ns)) namespaces.Add(ns);

				string name = type.Name;
				int index = name.IndexOf('`');
				if (index > 0) name = name.Substring(0, index);
				if (name.Length == 0) continue;

				typeSet.Add(name);
				AddType(typesByNamespace, ns, name);

				string full = ns.Length > 0 ? ns + "." + name : name;
				if (!typesByFullName.ContainsKey(full)) typesByFullName[full] = type;
				if (!typesBySimpleName.ContainsKey(name)) typesBySimpleName[name] = type;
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
		/// 项目直接引用的项目（ProjectReference）
		/// </summary>
		internal static List<string> GetDirectProjectReferences(string projectFile)
		{
			var result = new List<string>();
			XDocument document = LoadProject(projectFile);
			if (document == null) return result;
			string directory = Path.GetDirectoryName(projectFile);
			if (string.IsNullOrEmpty(directory)) return result;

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
				if (!result.Contains(path)) result.Add(path);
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
			Dictionary<string, List<string>> typesByNamespace, HashSet<string> typeSet,
			List<string> projectNamespaces)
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

				// 命名空间声明及其位置（用于判断类型属于哪个命名空间）
				var namespacePositions = new List<KeyValuePair<int, string>>();
				foreach (Match match in _namespaceRegex.Matches(code))
				{
					string name = match.Groups[1].Value.TrimEnd('.');
					if (name.Length == 0) continue;
					if (namespaceSet.Add(name)) namespaces.Add(name);
					if (projectNamespaces != null) projectNamespaces.Add(name);
					namespacePositions.Add(new KeyValuePair<int, string>(match.Index, name));
				}

				foreach (Match match in _typeRegex.Matches(code))
				{
					string name = match.Groups[1].Value;
					if (typeSet.Add(name))
					{
						AddType(typesByNamespace, FindNamespaceAt(namespacePositions, match.Index), name);
					}
				}
			}
		}

		/// <summary>
		/// 查找指定位置所属的命名空间（取该位置之前最后一个命名空间声明）
		/// </summary>
		private static string FindNamespaceAt(List<KeyValuePair<int, string>> namespacePositions, int index)
		{
			string result = null;
			foreach (var pair in namespacePositions)
			{
				if (pair.Key > index) break;
				result = pair.Value;
			}
			return result;
		}

		/// <summary>
		/// <para>扫描程序集中的命名空间与导出类型</para>
		/// <para>与 C# 智能提示一致：项目引用了哪些程序集，就能看到哪些命名空间与类型</para>
		/// </summary>
		private static void ScanAssembly(string path, List<string> namespaces, HashSet<string> namespaceSet,
			Dictionary<string, List<string>> typesByNamespace, HashSet<string> typeSet,
			Dictionary<string, Type> typesByFullName, Dictionary<string, Type> typesBySimpleName)
		{
			// 从内存中加载：不占用 dll 文件（否则编译输出无法覆盖）
			Assembly assembly = AssemblyMemoryLoader.Load(path);
			if (assembly == null) return;

			CollectTypes(assembly, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
		}

		/// <summary>
		/// 取得程序集中能成功加载的类型（部分加载失败时取已加载的部分）
		/// </summary>
		private static Type[] GetPartialTypes(Assembly assembly)
		{
			try
			{
				return assembly.GetTypes();
			}
			catch (ReflectionTypeLoadException ex)
			{
				return new List<Type>(ex.Types ?? new Type[0]).FindAll(t => t != null).ToArray();
			}
			catch (Exception)
			{
				return new Type[0];
			}
		}

		/// <summary>
		/// 把类型登记到命名空间中
		/// </summary>
		private static void AddType(Dictionary<string, List<string>> typesByNamespace, string ns, string name)
		{
			if (ns == null) ns = string.Empty;
			List<string> list;
			if (!typesByNamespace.TryGetValue(ns, out list))
			{
				list = new List<string>();
				typesByNamespace[ns] = list;
			}
			if (!list.Contains(name)) list.Add(name);
		}

		/// <summary>
		/// 合并源文件与程序集两批扫描结果
		/// </summary>
		private static void MergeResults()
		{
			lock (_sync)
			{
				MergeResultsCore();
			}
		}

		/// <summary>
		/// 合并源文件与程序集两批扫描结果（调用方需要持有 _sync 锁）
		/// </summary>
		private static void MergeResultsCore()
		{
			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			foreach (string ns in _sourceNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}
			foreach (string ns in _assemblyNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}
			foreach (string ns in _runtimeNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}
			foreach (string ns in _coreNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}
			// 常用命名空间兜底，保证点号补全立即可用
			foreach (string ns in _wellKnownNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}

			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			MergeTypes(typesByNamespace, _sourceTypesByNamespace);
			MergeTypes(typesByNamespace, _assemblyTypesByNamespace);
			MergeTypes(typesByNamespace, _runtimeTypesByNamespace);
			MergeTypes(typesByNamespace, _coreTypesByNamespace);

			var typeNames = new List<string>();
			var typeFullNames = new List<string>();
			var fullNameBySimpleName = new Dictionary<string, string>(StringComparer.Ordinal);
			var seenNames = new HashSet<string>(StringComparer.Ordinal);
			var seenFullNames = new HashSet<string>(StringComparer.Ordinal);
			foreach (var pair in typesByNamespace)
			{
				foreach (string name in pair.Value)
				{
					if (seenNames.Add(name)) typeNames.Add(name);
					string full = pair.Key.Length == 0 ? name : pair.Key + "." + name;
					if (seenFullNames.Add(full)) typeFullNames.Add(full);
					if (!fullNameBySimpleName.ContainsKey(name)) fullNameBySimpleName[name] = full;
				}
			}

			_namespaces = namespaces;
			_typesByNamespace = typesByNamespace;
			_typeNames = typeNames;
			_typeFullNames = typeFullNames;
			_typeFullNameBySimpleName = fullNameBySimpleName;

			// 「命名空间 → CLR 类型」：用于查找扩展方法
			var clrTypesByNamespace = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
			MergeClrTypes(clrTypesByNamespace, _coreTypesByFullName);
			MergeClrTypes(clrTypesByNamespace, _assemblyTypesByFullName);
			MergeClrTypes(clrTypesByNamespace, _runtimeTypesByFullName);
			_clrTypesByNamespace = clrTypesByNamespace;
		}

		/// <summary>
		/// 合并「类型全名 → 类型」到「命名空间 → 类型」
		/// </summary>
		private static void MergeClrTypes(Dictionary<string, List<Type>> target, Dictionary<string, Type> source)
		{
			var seen = new Dictionary<string, HashSet<Type>>(StringComparer.Ordinal);
			foreach (var pair in source)
			{
				Type type = pair.Value;
				if (type == null) continue;
				string ns = type.Namespace ?? string.Empty;
				HashSet<Type> set;
				if (!seen.TryGetValue(ns, out set))
				{
					set = new HashSet<Type>();
					seen[ns] = set;
					target[ns] = new List<Type>();
				}
				if (!set.Add(type)) continue;
				target[ns].Add(type);
			}
		}

		/// <summary>
		/// 合并两组「命名空间 → 类型名」
		/// </summary>
		private static void MergeTypes(Dictionary<string, List<string>> target, Dictionary<string, List<string>> source)
		{
			foreach (var pair in source)
			{
				foreach (string name in pair.Value)
				{
					AddType(target, pair.Key, name);
				}
			}
		}

		#endregion

		#region 文档注释

		/// <summary>
		/// <para>索引程序集旁边的 XML 文档文件，得到类型与成员的注释</para>
		/// <para>没有 XML 文档的程序集不会产生注释</para>
		/// </summary>
		private static void IndexAssemblyDocs()
		{
			List<string> paths;
			lock (_sync)
			{
				paths = new List<string>(_assemblyPaths);
			}
			foreach (string path in paths)
			{
				IndexAssemblyDoc(path);
			}
		}

		private static void IndexAssemblyDoc(string assemblyPath)
		{
			string xmlPath;
			try
			{
				xmlPath = Path.ChangeExtension(assemblyPath, ".xml");
			}
			catch (Exception)
			{
				return;
			}
			if (!File.Exists(xmlPath)) return;

			var typeSummaries = new Dictionary<string, string>(StringComparer.Ordinal);
			var memberSummaries = new Dictionary<string, string>(StringComparer.Ordinal);
			try
			{
				// 先读入内存再解析，避免长时间占用 xml 文件
				string xml = File.ReadAllText(xmlPath);
				using (XmlReader reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
				{
					DtdProcessing = DtdProcessing.Prohibit,
					IgnoreWhitespace = true,
					XmlResolver = null,
				}))
				{
					string id = null;
					StringBuilder text = null;
					bool inSummary = false;
					while (reader.Read())
					{
						if (reader.NodeType == XmlNodeType.Element)
						{
							if (reader.Name == "member")
							{
								id = reader.GetAttribute("name");
								text = new StringBuilder();
								inSummary = false;
							}
							else if (reader.Name == "summary" && text != null)
							{
								inSummary = true;
							}
						}
						else if (reader.NodeType == XmlNodeType.Text || reader.NodeType == XmlNodeType.CDATA)
						{
							if (inSummary && text != null) text.Append(reader.Value);
						}
						else if (reader.NodeType == XmlNodeType.EndElement)
						{
							if (reader.Name == "summary")
							{
								inSummary = false;
							}
							else if (reader.Name == "member")
							{
								if (id != null && text != null && text.Length > 0)
								{
									string summary = Normalize(text.ToString());
									if (summary.Length > 0)
									{
										if (id.StartsWith("T:", StringComparison.Ordinal))
										{
											if (!typeSummaries.ContainsKey(id)) typeSummaries[id] = summary;
										}
										else
										{
											if (!memberSummaries.ContainsKey(id)) memberSummaries[id] = summary;
											// 重载的方法带有参数列表，另外保存一个不带参数的键
											int paren = id.IndexOf('(');
											if (paren > 0)
											{
												string loose = id.Substring(0, paren);
												if (!memberSummaries.ContainsKey(loose)) memberSummaries[loose] = summary;
											}
										}
									}
								}
								id = null;
								text = null;
								inSummary = false;
							}
						}
					}
				}
			}
			catch (Exception)
			{
				return;
			}

			lock (_sync)
			{
				foreach (var pair in typeSummaries)
				{
					if (!_typeSummaries.ContainsKey(pair.Key)) _typeSummaries[pair.Key] = pair.Value;
				}
				foreach (var pair in memberSummaries)
				{
					if (!_memberSummaries.ContainsKey(pair.Key)) _memberSummaries[pair.Key] = pair.Value;
				}
			}
		}

		/// <summary>
		/// 规整注释中的空白
		/// </summary>
		private static string Normalize(string text)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			var builder = new StringBuilder(text.Length);
			bool lastSpace = false;
			foreach (char c in text)
			{
				if (char.IsWhiteSpace(c))
				{
					if (!lastSpace && builder.Length > 0) builder.Append(' ');
					lastSpace = true;
					continue;
				}
				builder.Append(c);
				lastSpace = false;
			}
			return builder.ToString().Trim();
		}

		#endregion

		#region 目标框架兼容性

		/// <summary>
		/// <para>取程序集所在的目标框架目录名</para>
		/// <para>例如 bin\Debug\net45\X.dll -> net45，packages\X\lib\netstandard2.0\X.dll -> netstandard2.0</para>
		/// <para>不是目标框架目录时返回 null（传统的 .NET Framework 项目）</para>
		/// </summary>
		internal static string GetTargetFramework(string path)
		{
			string directory = null;
			try
			{
				directory = Path.GetFileName(Path.GetDirectoryName(path));
			}
			catch (Exception)
			{
				return null;
			}
			if (string.IsNullOrEmpty(directory)) return null;
			string name = directory.ToLowerInvariant();
			if (!name.StartsWith("net", StringComparison.Ordinal)) return null;
			return name;
		}

		/// <summary>
		/// <para>该程序集能否在当前进程（.NET Framework）中加载</para>
		/// <para>net5.0 以上、netcoreapp、netstandard2.1 以上都无法在 .NET Framework 中加载</para>
		/// <para>关键点：同一个程序集标识（名称+版本）在进程内只能加载一份，</para>
		/// <para>先加载了 net8.0 的那份之后，net45 的那份就再也加载不进来了，</para>
		/// <para>因此这类程序集必须提前排除掉</para>
		/// </summary>
		internal static bool IsFrameworkCompatible(string path)
		{
			string tfm = GetTargetFramework(path);
			if (string.IsNullOrEmpty(tfm)) return true;   // 传统的 .NET Framework 项目

			if (tfm.StartsWith("netstandard", StringComparison.Ordinal))
			{
				// .NET Framework 4.7.2 只兼容到 netstandard2.0
				return string.CompareOrdinal(tfm, "netstandard2.0") <= 0;
			}
			if (tfm.StartsWith("netcoreapp", StringComparison.Ordinal)) return false;

			string version = tfm.Substring(3);
			if (version.IndexOf('.') < 0)
			{
				// net45 / net472 / net48：.NET Framework
				return true;
			}
			int major;
			int dot = version.IndexOf('.');
			if (!int.TryParse(version.Substring(0, dot), out major)) return true;
			return major < 5;
		}

		/// <summary>
		/// 程序集的兼容度评分：越高越适合当前进程
		/// </summary>
		internal static int GetFrameworkScore(string path)
		{
			string tfm = GetTargetFramework(path);
			if (string.IsNullOrEmpty(tfm)) return 4;   // 传统的 .NET Framework 项目
			if (tfm.StartsWith("netstandard", StringComparison.Ordinal))
			{
				return string.CompareOrdinal(tfm, "netstandard2.0") <= 0 ? 3 : 1;
			}
			if (tfm.StartsWith("netcoreapp", StringComparison.Ordinal)) return 0;

			string version = tfm.Substring(3);
			if (version.IndexOf('.') < 0) return 4;   // net45 / net472 / net48
			int major;
			int dot = version.IndexOf('.');
			if (!int.TryParse(version.Substring(0, dot), out major)) return 4;
			return major < 5 ? 4 : 0;
		}

		/// <summary>
		/// 按兼容度对程序集路径排序（稳定的插入排序，兼容度高的在前）
		/// </summary>
		internal static List<string> SortByFramework(IEnumerable<string> paths)
		{
			var sorted = new List<string>();
			if (paths == null) return sorted;
			foreach (string path in paths)
			{
				int score = GetFrameworkScore(path);
				int index = sorted.Count;
				while (index > 0 && GetFrameworkScore(sorted[index - 1]) < score) index--;
				sorted.Insert(index, path);
			}
			return sorted;
		}

		#endregion

		#region 引用解析

		/// <summary>
		/// <para>解析项目自身编译出来的程序集</para>
		/// <para>项目中的类型只有拿到编译结果才能反射出成员，因此在 bin、obj 目录下查找</para>
		/// <para>排序：先按目标框架的兼容度（net45、netstandard2.0 优先），</para>
		/// <para>再按修改时间（新的在前），这样当前正在编译的那份排在最前面</para>
		/// </summary>
		internal static IEnumerable<string> ResolveProjectOutputs(string projectFile)
		{
			XDocument document = LoadProject(projectFile);
			if (document == null) yield break;
			string directory = Path.GetDirectoryName(projectFile);
			if (string.IsNullOrEmpty(directory)) yield break;

			string assemblyName = GetProjectProperty(document, "AssemblyName");
			if (string.IsNullOrEmpty(assemblyName))
			{
				assemblyName = Path.GetFileNameWithoutExtension(projectFile);
			}

			var candidates = new List<string>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string binDirectory = Path.Combine(directory, "bin");
			string objDirectory = Path.Combine(directory, "obj");

			foreach (string config in new[] { "Debug", "Release" })
			{
				// obj\<配置>\[<目标框架>\]<程序集名>.dll
				// 编译中间产物：单文件生成器是在编译过程中运行的，
				// 这时 bin 下的可能还是上一次的版本，中间产物才是最新的
				string objConfigDirectory = Path.Combine(objDirectory, config);
				if (Directory.Exists(objConfigDirectory))
				{
					string objDirect = Path.Combine(objConfigDirectory, assemblyName + ".dll");
					if (File.Exists(objDirect) && seen.Add(objDirect)) candidates.Add(objDirect);

					string[] objTargets;
					try
					{
						objTargets = Directory.GetDirectories(objConfigDirectory);
					}
					catch (Exception)
					{
						objTargets = new string[0];
					}
					foreach (string target in objTargets)
					{
						string candidate = Path.Combine(target, assemblyName + ".dll");
						if (!File.Exists(candidate)) continue;
						// net5.0 以上的产物虽然无法在 .NET Framework 中加载，
						// 但仍然是当前项目自己的类型，排在兼容产物的后面
						if (seen.Add(candidate)) candidates.Add(candidate);
					}
				}

				string configDirectory = Path.Combine(binDirectory, config);
				if (!Directory.Exists(configDirectory)) continue;

				// bin\<配置>\<程序集名>.dll
				string direct = Path.Combine(configDirectory, assemblyName + ".dll");
				if (File.Exists(direct) && seen.Add(direct)) candidates.Add(direct);

				// bin\<配置>\<目标框架>\<程序集名>.dll
				string[] targets;
				try
				{
					targets = Directory.GetDirectories(configDirectory);
				}
				catch (Exception)
				{
					continue;
				}
				foreach (string target in targets)
				{
					string candidate = Path.Combine(target, assemblyName + ".dll");
					if (!File.Exists(candidate)) continue;
					// net5.0 以上的产物无法在 .NET Framework 中加载，
					// 但它们仍然是当前项目自己的类型（用元数据合成），
					// 排在兼容产物的后面
					if (seen.Add(candidate)) candidates.Add(candidate);
				}
			}

			foreach (string candidate in SortByFrameworkAndTime(candidates))
			{
				yield return candidate;
			}
		}

		/// <summary>
		/// <para>按「目标框架兼容度、修改时间」排序</para>
		/// <para>兼容度高的排前面（net45 优先于 netstandard2.0），</para>
		/// <para>兼容度相同时修改时间新的排前面（当前正在编译的那份）</para>
		/// </summary>
		private static List<string> SortByFrameworkAndTime(IEnumerable<string> paths)
		{
			var result = new List<string>();
			if (paths == null) return result;

			foreach (string path in paths)
			{
				int score = GetFrameworkScore(path);
				DateTime time = GetFileWriteTime(path);
				int index = result.Count;
				while (index > 0)
				{
					string previous = result[index - 1];
					int previousScore = GetFrameworkScore(previous);
					if (previousScore > score) break;
					if (previousScore == score && GetFileWriteTime(previous) >= time) break;
					index--;
				}
				result.Insert(index, path);
			}
			return result;
		}

		/// <summary>
		/// 文件的修改时间（取不到时返回最小值）
		/// </summary>
		private static DateTime GetFileWriteTime(string path)
		{
			try
			{
				return File.GetLastWriteTimeUtc(path);
			}
			catch (Exception)
			{
				return DateTime.MinValue;
			}
		}

		/// <summary>
		/// 读取项目文件中的属性值（例如 AssemblyName）
		/// </summary>
		private static string GetProjectProperty(XDocument document, string name)
		{
			foreach (XElement element in document.Descendants())
			{
				if (!string.Equals(element.Name.LocalName, name, StringComparison.OrdinalIgnoreCase)) continue;
				string value = element.Value;
				if (string.IsNullOrEmpty(value)) continue;
				if (value.Contains("$(")) continue;
				return value.Trim();
			}
			return null;
		}

		/// <summary>
		/// 解析项目引用的程序集（不含目标框架的引用程序集）
		/// </summary>
		internal static IEnumerable<string> ResolveAssemblies(string projectFile)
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
				if (path == null || !File.Exists(path)) continue;
				// 排除无法在当前进程加载的目标框架
				if (!IsFrameworkCompatible(path)) continue;
				yield return path;
			}

			// NuGet 包
			foreach (string path in ResolveNuGetAssemblies(directory)) yield return path;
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
						// 排除 net5.0 以上的程序集：无法在 .NET Framework 中加载，
						// 而且会占用程序集标识，导致兼容的那份再也加载不进来
						if (!IsFrameworkCompatible(full)) continue;
						if (!result.Contains(full)) result.Add(full);
						break;
					}
				}
			}
			return SortByFramework(result);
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
					// 跳过无法在当前进程加载的目标框架
					if (!IsFrameworkCompatible(path.Replace('/', Path.DirectorySeparatorChar))) continue;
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
		internal static IEnumerable<string> ResolveFrameworkAssemblies(string projectFile)
		{
			XDocument document = LoadProject(projectFile);
			if (document == null) yield break;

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
			var builder = new StringBuilder(content.Length);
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
