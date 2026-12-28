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

		/// <summary>一次扫描最多加载的程序集数量</summary>
		/// <remarks>
		/// 程序集是加载到 VS 进程中的，加载得越多越容易拖慢 VS（程序集加载锁会影响界面响应），
		/// 因此限制一次扫描加载的数量
		/// </remarks>
		private const int MaxAssemblyScanCount = 60;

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

		/// <summary>
		/// <para>监视各个项目目录中的源文件</para>
		/// <para>源文件保存之后立即让扫描结果失效，智能提示与补全列表马上反映文件的变化</para>
		/// </summary>
		private static readonly Dictionary<string, FileSystemWatcher> _watchers =
			new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// <para>各个项目范围的扫描结果</para>
		/// <para>按「项目所在目录」区分：同一个项目里的多个模板文件共享一份结果，</para>
		/// <para>不同项目（例如两个测试项目里都有 Order 类型）各自一份，互不干扰</para>
		/// </summary>
		private static readonly Dictionary<string, ScopeData> _scopes =
			new Dictionary<string, ScopeData>(StringComparer.OrdinalIgnoreCase);

		/// <summary>最近一次激活的项目范围</summary>
		private static ScopeData _currentScope;

		/// <summary>
		/// <para>CLR 类型数据的版本号</para>
		/// <para>每次重新合并扫描结果（源文件、程序集、进程内程序集扫描完成）后递增</para>
		/// <para>按此版本缓存扩展方法：扫描完成之前缓存到的空结果不会一直生效</para>
		/// </summary>
		private static int _clrTypesVersion;

		/// <summary>
		/// <para>当前线程激活的项目范围</para>
		/// <para>同时打开多个模板文件时，各文件的补全可能运行在不同的线程上，</para>
		/// <para>用线程级的范围避免互相串扰</para>
		/// </summary>
		[ThreadStatic]
		private static ScopeData _ambientScope;

		/// <summary>
		/// <para>当前线程正在编辑的文档路径</para>
		/// <para>同一个项目里的多个模板文件共享一份扫描结果，但它们所在的目录可能不同，</para>
		/// <para>因此「当前文件所在目录的命名空间」要按当前文档来算</para>
		/// </summary>
		[ThreadStatic]
		private static string _ambientDocumentPath;

		/// <summary>
		/// <para>编译产物（bin / obj 下的 dll）→ 所属项目范围</para>
		/// <para>运行时扫描时据此排除其它项目的产物，避免同名类型互相串扰</para>
		/// </summary>
		private static readonly Dictionary<string, string> _outputOwners =
			new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		#region 扫描结果

		/// <summary>核心程序集（框架基础库）扫描得到的命名空间</summary>
		private static List<string> _coreNamespaces = new List<string>();

		/// <summary>
		/// <para>核心程序集扫描得到的命名空间前缀</para>
		/// <para>包含各段前缀：System.Text.RegularExpressions 的前缀有 System、System.Text、System.Text.RegularExpressions</para>
		/// </summary>
		private static HashSet<string> _coreNamespacePrefixes = new HashSet<string>(StringComparer.Ordinal);

		/// <summary>核心程序集扫描得到的命名空间（名称与命名空间完全相同）</summary>
		private static HashSet<string> _coreNamespaceSet = new HashSet<string>(StringComparer.Ordinal);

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

		/// <summary>类型的注释（XML 文档）</summary>
		private static readonly Dictionary<string, string> _typeSummaries = new Dictionary<string, string>(StringComparer.Ordinal);

		/// <summary>成员的注释（XML 文档）</summary>
		private static readonly Dictionary<string, string> _memberSummaries = new Dictionary<string, string>(StringComparer.Ordinal);

		#endregion

		/// <summary>
		/// <para>一个项目范围的扫描结果</para>
		/// <para>不同项目各自一份，避免同名类型（例如两个项目里都有 Order）互相串扰</para>
		/// </summary>
		private sealed class ScopeData
		{
			/// <summary>范围标识（项目所在目录）</summary>
			public string Key;

			/// <summary>代表文档路径（用于确定项目范围）</summary>
			public string DocumentPath;

			/// <summary>参与扫描的项目文件</summary>
			public List<string> Projects = new List<string>();

			/// <summary>源文件扫描时间</summary>
			public DateTime SourceScanTime = DateTime.MinValue;

			/// <summary>
			/// <para>源文件是否已经失效（项目中的源文件发生了变化）</para>
			/// <para>失效后不等待缓存过期，下一次查询立即重新扫描</para>
			/// </summary>
			public bool SourceInvalidated;

			/// <summary>程序集扫描时间</summary>
			public DateTime AssemblyScanTime = DateTime.MinValue;

			/// <summary>进程内程序集扫描时间</summary>
			public DateTime RuntimeScanTime = DateTime.MinValue;

			public bool SourceScanning;
			public bool AssemblyScanning;
			public bool RuntimeScanning;

			/// <summary>源文件扫描得到的命名空间</summary>
			public List<string> SourceNamespaces = new List<string>();

			/// <summary>
			/// <para>合并后的命名空间前缀</para>
			/// <para>包含各段前缀，用来快速判断某个名称是不是命名空间</para>
			/// </summary>
			public HashSet<string> NamespacePrefixes = new HashSet<string>(StringComparer.Ordinal);

			/// <summary>
			/// <para>合并后的命名空间（名称与命名空间完全相同）</para>
			/// <para>用来判断某个名称本身是不是命名空间</para>
			/// </summary>
			public HashSet<string> NamespaceSet = new HashSet<string>(StringComparer.Ordinal);

			/// <summary>源文件扫描得到的「命名空间 → 类型名」</summary>
			public Dictionary<string, List<string>> SourceTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

			/// <summary>源文件扫描得到的「类型名 → 类型全名」</summary>
			public Dictionary<string, string> TypeFullNameBySimpleName = new Dictionary<string, string>(StringComparer.Ordinal);

			/// <summary>源文件中扫描到的成员（按「命名空间.类型名」保存）</summary>
			public Dictionary<string, List<SourceMemberInfo>> SourceMembersByFullName =
				new Dictionary<string, List<SourceMemberInfo>>(StringComparer.Ordinal);

			/// <summary>源文件中扫描到的成员（按类型名保存）</summary>
			public Dictionary<string, List<SourceMemberInfo>> SourceMembersBySimpleName =
				new Dictionary<string, List<SourceMemberInfo>>(StringComparer.Ordinal);

			/// <summary>源文件中类型的文档注释（按「命名空间.类型名」保存）</summary>
			public Dictionary<string, string> SourceTypeSummariesByFullName =
				new Dictionary<string, string>(StringComparer.Ordinal);

			/// <summary>源文件中类型的文档注释（按类型名保存）</summary>
			public Dictionary<string, string> SourceTypeSummariesBySimpleName =
				new Dictionary<string, string>(StringComparer.Ordinal);

			/// <summary>当前项目的命名空间</summary>
			public string CurrentNamespace;

			/// <summary>程序集扫描得到的命名空间</summary>
			public List<string> AssemblyNamespaces = new List<string>();

			/// <summary>程序集扫描得到的「命名空间 → 类型名」</summary>
			public Dictionary<string, List<string>> AssemblyTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

			/// <summary>程序集扫描得到的「类型全名 → 类型」</summary>
			public Dictionary<string, Type> AssemblyTypesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);

			/// <summary>程序集扫描得到的「类型名 → 类型」</summary>
			public Dictionary<string, Type> AssemblyTypesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

			/// <summary>扫描过的程序集路径（用于索引 XML 文档注释）</summary>
			public List<string> AssemblyPaths = new List<string>();

			/// <summary>本项目自己的编译产物（完整路径）</summary>
			public HashSet<string> OutputPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			/// <summary>进程内已加载程序集扫描得到的命名空间</summary>
			public List<string> RuntimeNamespaces = new List<string>();

			/// <summary>进程内已加载程序集扫描得到的「命名空间 → 类型名」</summary>
			public Dictionary<string, List<string>> RuntimeTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

			/// <summary>进程内已加载程序集扫描得到的「类型全名 → 类型」</summary>
			public Dictionary<string, Type> RuntimeTypesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);

			/// <summary>进程内已加载程序集扫描得到的「类型名 → 类型」</summary>
			public Dictionary<string, Type> RuntimeTypesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);

			/// <summary>合并后的命名空间</summary>
			public List<string> Namespaces = new List<string>();

			/// <summary>合并后的「命名空间 → 类型名」</summary>
			public Dictionary<string, List<string>> TypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);

			/// <summary>合并后的类型名</summary>
			public List<string> TypeNames = new List<string>();

			/// <summary>合并后的类型全名（命名空间.类型名）</summary>
			public List<string> TypeFullNames = new List<string>();

			/// <summary>合并后的「命名空间 → CLR 类型」（用于查找扩展方法）</summary>
			public Dictionary<string, List<Type>> ClrTypesByNamespace = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
		}

		/// <summary>
		/// 初始化时先合并一次结果，保证常用命名空间立即可用
		/// </summary>
		static TemplateProjectInfo()
		{
			ScanCoreFramework();
		}

		/// <summary>
		/// <para>根据当前文档的路径设置扫描目标，并激活它所属的项目范围</para>
		/// <para>从文档所在目录向上查找包含 .csproj 的目录，把它当作当前项目</para>
		/// <para>不同项目的数据各自保存，切换文档不会互相影响</para>
		/// <para>同时打开多个模板文件时，每个文件的操作都要调用一次，</para>
		/// <para>避免「后打开的项目覆盖先打开的项目」造成同名类型串扰</para>
		/// </summary>
		/// <param name="filePath">当前文档的路径</param>
		public static void SetDocumentPath(string filePath)
		{
			if (string.IsNullOrEmpty(filePath)) return;
			lock (_sync)
			{
				ScopeData scope = GetOrCreateScope(filePath);
				_currentScope = scope;
				// 线程级的范围：补全可能在其它线程上执行，用它保证同一份文档的操作看到同一份数据
				_ambientScope = scope;
				// 线程级的文档路径：同一个项目里的文件目录可能不同
				_ambientDocumentPath = filePath;

				// 监视项目目录中的源文件：文件保存之后立即让扫描结果失效
				EnsureWatcher(scope.Key);
			}
		}

		/// <summary>
		/// <para>源文件发生变化时让扫描结果失效</para>
		/// <para>项目中的源文件保存之后，该文件里的类型与成员要立即反映到智能提示中，</para>
		/// <para>因此这里把相关项目范围的源文件扫描标记为失效，</para>
		/// <para>下一次查询（补全、悬停提示）立即重新扫描，不必等待缓存过期</para>
		/// </summary>
		/// <param name="filePath">发生变化的文件路径（只有 .cs 文件才需要重新扫描）</param>
		public static void InvalidateSourceFile(string filePath)
		{
			if (string.IsNullOrEmpty(filePath)) return;
			if (!IsProjectSourceFile(filePath)) return;

			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(filePath);
			}
			catch (Exception)
			{
				fullPath = filePath;
			}
			string fileDirectory = Path.GetDirectoryName(fullPath);
			if (string.IsNullOrEmpty(fileDirectory)) return;

			// 文件所属的项目（源文件可能还没有加入任何项目）
			string fileProject = FindProjectDirectory(fullPath);

			List<ScopeData> scopes;
			lock (_sync)
			{
				scopes = new List<ScopeData>(_scopes.Values);
			}

			foreach (ScopeData scope in scopes)
			{
				if (scope == null) continue;
				if (!IsScopeAffected(scope, fullPath, fileProject)) continue;
				lock (_sync)
				{
					scope.SourceInvalidated = true;
				}
			}
		}

		/// <summary>
		/// <para>判断源文件的变化是否影响到某个项目范围</para>
		/// <para>文件在项目目录中，或者文件属于该项目引用的其它项目时，都会影响到它</para>
		/// </summary>
		/// <param name="scope">项目范围</param>
		/// <param name="fullPath">变化的文件路径</param>
		/// <param name="fileProject">文件所属的项目目录（不在任何项目中时为 null）</param>
		private static bool IsScopeAffected(ScopeData scope, string fullPath, string fileProject)
		{
			// 文件就在这个项目的目录中
			if (IsPathUnderDirectory(scope.Key, fullPath)) return true;
			if (string.IsNullOrEmpty(fileProject)) return false;

			// 文件可能属于这个项目引用的其它项目
			List<string> projects;
			try
			{
				projects = GetProjectScope(scope.DocumentPath);
			}
			catch (Exception)
			{
				return false;
			}
			if (projects == null) return false;
			foreach (string project in projects)
			{
				string directory = Path.GetDirectoryName(project);
				if (string.IsNullOrEmpty(directory)) continue;
				if (IsSamePath(directory, fileProject)) return true;
			}
			return false;
		}

		/// <summary>
		/// 查找文件所属的项目目录（向上查找包含 .csproj 的目录）
		/// </summary>
		/// <param name="filePath">文件路径</param>
		private static string FindProjectDirectory(string filePath)
		{
			string directory;
			try
			{
				directory = Path.GetDirectoryName(filePath);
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
					if (Directory.GetFiles(current, "*.csproj").Length > 0)
					{
						return Path.GetFullPath(current);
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
		/// 判断文件是否在指定的目录下
		/// </summary>
		/// <param name="directory">目录</param>
		/// <param name="filePath">文件路径</param>
		private static bool IsPathUnderDirectory(string directory, string filePath)
		{
			if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(filePath)) return false;
			string root = directory.TrimEnd('\\', '/');
			string path = filePath.TrimEnd('\\', '/');
			if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
			if (path.Length == root.Length) return true;
			char next = path[root.Length];
			return next == '\\' || next == '/';
		}

		/// <summary>
		/// 判断两个路径是否指向同一个位置
		/// </summary>
		/// <param name="left">路径一</param>
		/// <param name="right">路径二</param>
		private static bool IsSamePath(string left, string right)
		{
			if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
			string a = left.TrimEnd('\\', '/');
			string b = right.TrimEnd('\\', '/');
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// <para>监视项目目录中的源文件</para>
		/// <para>同一个目录只监视一次：多个模板文件可能属于同一个项目</para>
		/// </summary>
		/// <param name="directory">项目目录</param>
		private static void EnsureWatcher(string directory)
		{
			if (string.IsNullOrEmpty(directory)) return;
			lock (_sync)
			{
				if (_watchers.ContainsKey(directory)) return;
				try
				{
					if (!Directory.Exists(directory)) return;
					var watcher = new FileSystemWatcher(directory);
					watcher.IncludeSubdirectories = true;
					watcher.Filter = "*.cs";
					watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
					watcher.Changed += OnSourceFileChanged;
					watcher.Created += OnSourceFileChanged;
					watcher.Deleted += OnSourceFileChanged;
					watcher.Renamed += OnSourceFileRenamed;
					watcher.Error += OnWatcherError;
					watcher.EnableRaisingEvents = true;
					_watchers[directory] = watcher;
				}
				catch (Exception)
				{
					// 目录不存在或没有权限时忽略（没有监视只是要等缓存过期才更新）
				}
			}
		}

		/// <summary>
		/// 源文件发生变化：让受影响的范围立即重新扫描
		/// </summary>
		/// <param name="sender">监视器</param>
		/// <param name="e">变化的信息</param>
		private static void OnSourceFileChanged(object sender, FileSystemEventArgs e)
		{
			try
			{
				InvalidateSourceFile(e.FullPath);
			}
			catch (Exception)
			{
				// 监视的回调中不能抛出异常
			}
		}

		/// <summary>
		/// 源文件被重命名：让受影响的范围立即重新扫描
		/// </summary>
		/// <param name="sender">监视器</param>
		/// <param name="e">变化的信息</param>
		private static void OnSourceFileRenamed(object sender, RenamedEventArgs e)
		{
			try
			{
				InvalidateSourceFile(e.FullPath);
			}
			catch (Exception)
			{
				// 监视的回调中不能抛出异常
			}
		}

		/// <summary>
		/// 监视出错时重新建立监视（目录被删除、缓冲区溢出等）
		/// </summary>
		/// <param name="sender">监视器</param>
		/// <param name="e">错误的信息</param>
		private static void OnWatcherError(object sender, ErrorEventArgs e)
		{
			try
			{
				var watcher = sender as FileSystemWatcher;
				if (watcher == null) return;
				string directory = watcher.Path;
				lock (_sync)
				{
					_watchers.Remove(directory);
					try
					{
						watcher.EnableRaisingEvents = false;
						watcher.Dispose();
					}
					catch (Exception)
					{
						// 忽略释放时的异常
					}
				}
				EnsureWatcher(directory);
			}
			catch (Exception)
			{
				// 监视的回调中不能抛出异常
			}
		}

		/// <summary>
		/// <para>判断是不是项目中的源文件</para>
		/// <para>只有 .cs 文件才算，并且不在 bin、obj 等被排除的目录中</para>
		/// </summary>
		/// <param name="path">文件路径</param>
		private static bool IsProjectSourceFile(string path)
		{
			if (string.IsNullOrEmpty(path)) return false;
			if (!string.Equals(Path.GetExtension(path), ".cs", StringComparison.OrdinalIgnoreCase)) return false;
			string directory;
			try
			{
				directory = Path.GetDirectoryName(path);
			}
			catch (Exception)
			{
				return false;
			}
			if (string.IsNullOrEmpty(directory)) return false;
			string[] parts = directory.Split('\\', '/');
			foreach (string part in parts)
			{
				foreach (string item in _excludedDirectories)
				{
					if (string.Equals(part, item, StringComparison.OrdinalIgnoreCase)) return false;
				}
			}
			return true;
		}

		/// <summary>
		/// 取得（必要时创建）文档所属的项目范围
		/// </summary>
		private static ScopeData GetOrCreateScope(string filePath)
		{
			string key = GetScopeKey(filePath);
			if (string.IsNullOrEmpty(key)) key = filePath;

			ScopeData scope;
			if (_scopes.TryGetValue(key, out scope)) return scope;

			scope = new ScopeData { Key = key, DocumentPath = filePath };
			_scopes[key] = scope;
			return scope;
		}

		/// <summary>
		/// <para>项目范围的标识：文档所在的项目目录</para>
		/// <para>同一个项目里的所有文件共享一个范围，不同项目互相隔离</para>
		/// </summary>
		private static string GetScopeKey(string filePath)
		{
			string directory;
			try
			{
				directory = Path.GetDirectoryName(filePath);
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
						return Path.GetFullPath(current);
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
		/// 当前生效的项目范围（优先使用线程级的范围）
		/// </summary>
		private static ScopeData ActiveScope
		{
			get
			{
				ScopeData scope = _ambientScope;
				if (scope != null) return scope;
				return _currentScope;
			}
		}

		/// <summary>
		/// <para>当前生效的项目范围标识</para>
		/// <para>用于按项目范围缓存数据（例如扩展方法），避免不同项目之间串扰</para>
		/// </summary>
		internal static string CurrentScopeKey
		{
			get
			{
				lock (_sync)
				{
					ScopeData scope = ActiveScope;
					return scope == null ? string.Empty : scope.Key;
				}
			}
		}

		/// <summary>
		/// <para>CLR 类型数据的版本号</para>
		/// <para>扫描结果重新合并之后递增，调用方据此判断缓存的数据是否已经过期</para>
		/// </summary>
		internal static int ClrTypesVersion
		{
			get
			{
				lock (_sync)
				{
					return _clrTypesVersion;
				}
			}
		}

		/// <summary>
		/// <para>清除当前激活的项目范围</para>
		/// <para>单元测试用它恢复全局状态，避免影响其它测试</para>
		/// </summary>
		internal static void ClearCurrentScope()
		{
			lock (_sync)
			{
				_currentScope = null;
				_ambientScope = null;
				_ambientDocumentPath = null;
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

		/// <summary>
		/// <para>只扫描项目的源文件，不碰磁盘上的程序集</para>
		/// <para>悬停提示只需要源文件中的类型与成员，</para>
		/// <para>不触发程序集扫描可以避免在 VS 进程里加载外部 dll（容易引起界面卡顿）</para>
		/// </summary>
		public static void WarmUpSource()
		{
			EnsureSourceScanned();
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
					ScopeData scope = ActiveScope;
					return scope == null ? (IReadOnlyList<string>)new string[0] : scope.Namespaces;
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
					ScopeData scope = ActiveScope;
					return scope == null ? (IReadOnlyList<string>)new string[0] : scope.TypeNames;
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
					ScopeData scope = ActiveScope;
					return scope == null ? (IReadOnlyList<string>)new string[0] : scope.TypeFullNames;
				}
			}
		}

		/// <summary>
		/// <para>是否是已知的类型名（框架中的类型、项目中的类型）</para>
		/// <para>只按短名称比较（例如 DateTime、StringBuilder），</para>
		/// <para>用于判断标识符是类型还是变量</para>
		/// </summary>
		/// <param name="name">类型名</param>
		public static bool IsKnownTypeName(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			EnsureScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope != null && scope.TypeFullNameBySimpleName.ContainsKey(name)) return true;
				if (_coreTypesBySimpleName.ContainsKey(name)) return true;
			}
			return false;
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
				ScopeData scope = ActiveScope;
				if (scope == null) return result;
				string start = prefix.Length == 0 ? string.Empty : prefix + ".";
				var seen = new HashSet<string>(StringComparer.Ordinal);
				foreach (string ns in scope.Namespaces)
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
				ScopeData scope = ActiveScope;
				if (scope != null && ns != null)
				{
					List<string> list;
					if (scope.TypesByNamespace.TryGetValue(ns, out list))
					{
						return list.ToArray();
					}
				}
				return new string[0];
			}
		}

		/// <summary>
		/// <para>框架基础库中某个命名空间的直接子命名空间名</para>
		/// <para>与项目范围无关：没有项目信息时也能补全 System.Text 之类的命名空间</para>
		/// </summary>
		/// <param name="prefix">命名空间前缀</param>
		public static IReadOnlyList<string> GetCoreChildNamespaceNames(string prefix)
		{
			if (string.IsNullOrEmpty(prefix)) return new string[0];
			ScanCoreFramework();
			lock (_sync)
			{
				string start = prefix + ".";
				var seen = new HashSet<string>(StringComparer.Ordinal);
				var result = new List<string>();
				foreach (string ns in _coreNamespaces)
				{
					if (ns.Length <= start.Length) continue;
					if (!ns.StartsWith(start, StringComparison.Ordinal)) continue;
					string rest = ns.Substring(start.Length);
					int dot = rest.IndexOf('.');
					string segment = dot < 0 ? rest : rest.Substring(0, dot);
					if (segment.Length == 0) continue;
					if (seen.Add(segment)) result.Add(segment);
				}
				return result;
			}
		}

		/// <summary>
		/// <para>获取核心框架程序集（mscorlib 等）中某个命名空间的类型名</para>
		/// <para>与项目范围无关：没有项目信息时也能补全框架中的类型（例如 System.Console）</para>
		/// </summary>
		/// <param name="ns">命名空间</param>
		public static IReadOnlyList<string> GetCoreTypeNames(string ns)
		{
			if (string.IsNullOrEmpty(ns)) return new string[0];
			ScanCoreFramework();
			lock (_sync)
		 {
				List<string> list;
				if (_coreTypesByNamespace.TryGetValue(ns, out list)) return list.ToArray();
				return new string[0];
			}
		}

		/// <summary>
		/// <para>获取项目源文件中某个命名空间的类型名</para>
		/// <para>程序集还在后台扫描时，用它也能找到项目自身的类型</para>
		/// </summary>
		/// <param name="ns">命名空间</param>
		public static IReadOnlyList<string> GetSourceTypeNames(string ns)
		{
			if (string.IsNullOrEmpty(ns)) return new string[0];
			EnsureSourceScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope == null) return new string[0];
				List<string> list;
				if (scope.SourceTypesByNamespace.TryGetValue(ns, out list)) return list;
				return new string[0];
			}
		}

		/// <summary>
		/// <para>是否是命名空间（或命名空间的前缀）</para>
		/// <para>除了合并后的结果，还检查核心程序集与项目源文件中的命名空间，</para>
		/// <para>这样在后台扫描完成之前也能判断出来</para>
		/// </summary>
		/// <param name="prefix">名称</param>
		public static bool IsNamespacePrefix(string prefix)
		{
			if (string.IsNullOrEmpty(prefix)) return true;
			EnsureScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope != null && scope.NamespacePrefixes.Contains(prefix)) return true;
				// 核心程序集中的命名空间
				if (_coreNamespacePrefixes.Contains(prefix)) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>名称本身是不是命名空间</para>
		/// <para>与 IsNamespacePrefix 不同：这里要求名称与某个命名空间完全相同</para>
		/// </summary>
		/// <param name="name">名称</param>
		public static bool IsNamespace(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			EnsureScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope != null && scope.NamespaceSet.Contains(name)) return true;
				if (_coreNamespaceSet.Contains(name)) return true;
			}
			return false;
		}

		/// <summary>
		/// <para>取限定名中属于命名空间的段数</para>
		/// <para>例如 System.Text.StringBuilder 中有 2 段是命名空间，最后一段是类型；</para>
		/// <para>名称本身就是命名空间时整段都是命名空间，</para>
		/// <para>名称能解析成类型时按类型名处理，否则取最长的、确实是命名空间的前缀</para>
		/// </summary>
		/// <param name="name">限定名</param>
		/// <returns>属于命名空间的段数</returns>
		public static int GetNamespaceSegmentCount(string name)
		{
			if (string.IsNullOrEmpty(name)) return 0;
			string[] parts = name.Split('.');
			if (parts.Length < 2) return 0;

			// 整段都是命名空间（System.Text）
			if (IsNamespace(name)) return parts.Length;

			// 名称本身就是类型时，最后一段是类型，其余都是命名空间
			if (ResolveType(name) != null) return parts.Length - 1;

			// 名称是某个命名空间的前缀（System.Text 是 System.Text.RegularExpressions 的前缀）
			if (IsNamespacePrefix(name)) return parts.Length;

			// 否则取最长的、确实是命名空间的前缀
			for (int k = parts.Length - 1; k >= 1; k--)
			{
				if (IsNamespacePrefix(string.Join(".", parts, 0, k))) return k;
			}
			return 0;
		}

		/// <summary>
		/// <para>名称（可能是命名空间限定的）是不是类型</para>
		/// <para>限定名要求命名空间前缀与类型所在的命名空间一致，</para>
		/// <para>这样 System.Text（命名空间）中的 Text 不会被当成 System.Net.Mime.Text 类型</para>
		/// </summary>
		/// <param name="name">名称</param>
		public static bool IsTypeName(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			if (AScriptSymbols.IsType(name)) return true;
			if (ResolveType(name) != null) return true;

			int dot = name.LastIndexOf('.');
			string simple = dot >= 0 ? name.Substring(dot + 1) : name;
			// 项目源文件中的类型未必能加载成 CLR 类型，这时用扫描到的类型名判断
			string full = GetTypeFullName(simple);
			if (string.IsNullOrEmpty(full)) return false;
			if (dot < 0) return true;

			// 限定名：类型所在的命名空间要与名称的命名空间前缀一致
			string ns = full.Substring(0, full.Length - simple.Length - 1);
			string prefix = name.Substring(0, dot);
			return string.Equals(ns, prefix, StringComparison.Ordinal);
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
					ScopeData scope = ActiveScope;
					return scope == null ? null : scope.CurrentNamespace;
				}
			}
		}

		/// <summary>
		/// <para>当前文件所在目录对应的命名空间</para>
		/// <para>例如文件在「项目目录/Benchmarks/TemplateTest」下，当前命名空间是 "AScript.Test.Consoles" 时，</para>
		/// <para>得到 "AScript.Test.Consoles.Benchmarks.TemplateTest"</para>
		/// <para>该目录中的类型不需要 using 就能直接使用</para>
		/// </summary>
		public static string CurrentDirectoryNamespace
		{
			get
			{
				EnsureScanned();
				lock (_sync)
				{
					ScopeData scope = ActiveScope;
					return scope == null ? null : ResolveDirectoryNamespace(scope);
				}
			}
		}

		/// <summary>
		/// <para>根据当前文件所在目录计算它对应的命名空间</para>
		/// <para>目录在项目目录之下时，在当前命名空间后面追加目录名；</para>
		/// <para>目录名不是合法标识符时只使用当前命名空间</para>
		/// </summary>
		private static string ResolveDirectoryNamespace(ScopeData scope)
		{
			string current = scope.CurrentNamespace;
			if (string.IsNullOrEmpty(current)) return null;
			if (string.IsNullOrEmpty(scope.Key)) return current;

			// 优先用当前线程正在编辑的文档，同一个项目里的文件目录可能不同
			string documentPath = _ambientDocumentPath;
			if (string.IsNullOrEmpty(documentPath)) documentPath = scope.DocumentPath;
			if (string.IsNullOrEmpty(documentPath)) return current;

			string directory;
			try
			{
				directory = Path.GetDirectoryName(documentPath);
			}
			catch (Exception)
			{
				return current;
			}
			if (string.IsNullOrEmpty(directory)) return current;

			string root = scope.Key;
			string prefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
				? root
				: root + Path.DirectorySeparatorChar;
			if (!directory.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return current;

			string relative = directory.Substring(prefix.Length);
			if (relative.Length == 0) return current;

			string[] parts = relative.Split(
				new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
				StringSplitOptions.RemoveEmptyEntries);
			StringBuilder builder = new StringBuilder(current);
			foreach (string part in parts)
			{
				if (!IsIdentifier(part)) return current;
				builder.Append('.').Append(part);
			}
			return builder.ToString();
		}

		/// <summary>
		/// 是否是合法的标识符（目录名要能作为命名空间的一部分）
		/// </summary>
		private static bool IsIdentifier(string text)
		{
			if (string.IsNullOrEmpty(text)) return false;
			if (!char.IsLetter(text[0]) && text[0] != '_') return false;
			for (int i = 1; i < text.Length; i++)
			{
				char c = text[i];
				if (!char.IsLetterOrDigit(c) && c != '_') return false;
			}
			return true;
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
					ScopeData scope = ActiveScope;
					return scope == null ? (IReadOnlyList<string>)new string[0] : scope.SourceNamespaces;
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
				ScopeData scope = ActiveScope;
				if (scope != null)
				{
					List<Type> list;
					if (scope.ClrTypesByNamespace.TryGetValue(ns, out list)) result.AddRange(list);
				}
				// 框架中的类型始终可用：
				// 项目范围中的扫描结果还没有合并时（例如刚打开文件），
				// 只看范围中的结果会一个类型都拿不到，扩展方法也就不会出现
				if (result.Count == 0)
				{
					var coreTypes = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
					MergeClrTypes(coreTypes, _coreTypesByFullName);
					List<Type> core;
					if (coreTypes.TryGetValue(ns, out core)) result.AddRange(core);
				}
			}
			return result;
		}

		/// <summary>
		/// 获取类型的完整名称（命名空间.类型名）
		/// </summary>
		/// <param name="simpleName">类型名</param>
		public static string GetTypeFullName(string simpleName)
		{
			if (string.IsNullOrEmpty(simpleName)) return null;
			EnsureSourceScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope == null) return null;
				string full;
				if (scope.TypeFullNameBySimpleName.TryGetValue(simpleName, out full)) return full;
			}
			return null;
		}

		/// <summary>
		/// <para>获取项目源文件中某个类型的成员</para>
		/// <para>项目程序集在 VS 中无法加载时，用它来给出成员的说明</para>
		/// </summary>
		/// <param name="typeName">类型名，可以是简单名（Order）或完整名（AScript.Test.Consoles.Order）</param>
		public static IReadOnlyList<SourceMemberInfo> GetSourceMembers(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return new SourceMemberInfo[0];
			EnsureSourceScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope == null) return new SourceMemberInfo[0];
				List<SourceMemberInfo> list;
				if (scope.SourceMembersByFullName.TryGetValue(typeName, out list)) return list;
				string simpleName = typeName;
				int dot = simpleName.LastIndexOf('.');
				if (dot > 0 && dot < simpleName.Length - 1) simpleName = simpleName.Substring(dot + 1);
				if (scope.SourceMembersBySimpleName.TryGetValue(simpleName, out list)) return list;
			}
			return new SourceMemberInfo[0];
		}

		/// <summary>
		/// <para>获取项目源文件中某个类型的文档注释（&lt;summary&gt;）</para>
		/// </summary>
		/// <param name="typeName">类型名，可以是简单名（Order）或完整名（AScript.Test.Consoles.Order）</param>
		public static string GetSourceTypeSummary(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			EnsureSourceScanned();
			lock (_sync)
			{
				ScopeData scope = ActiveScope;
				if (scope == null) return null;
				string summary;
				if (scope.SourceTypeSummariesByFullName.TryGetValue(typeName, out summary)) return summary;
				string simpleName = typeName;
				int dot = simpleName.LastIndexOf('.');
				if (dot > 0 && dot < simpleName.Length - 1) simpleName = simpleName.Substring(dot + 1);
				if (scope.SourceTypeSummariesBySimpleName.TryGetValue(simpleName, out summary)) return summary;
			}
			return null;
		}

		/// <summary>
		/// <para>按名称查找类型</para>
		/// <para>支持简单名（List、StringBuilder）与完整名（System.Text.StringBuilder）</para>
		/// </summary>
		/// <param name="name">类型名</param>
		public static Type ResolveType(string name)
		{
			if (string.IsNullOrEmpty(name)) return null;
			string key = name.Trim();
			if (key.Length == 0) return null;
			// 只保证源文件已经扫描完：查找类型本身不需要加载磁盘上的程序集
			EnsureSourceScanned();
			lock (_sync)
			{
				Type type;
				ScopeData scope = ActiveScope;
				if (scope != null)
				{
					// 当前项目的程序集与进程内程序集（已排除其它项目的产物）
					if (scope.AssemblyTypesByFullName.TryGetValue(key, out type)) return type;
					if (scope.AssemblyTypesBySimpleName.TryGetValue(key, out type)) return type;
					if (scope.RuntimeTypesByFullName.TryGetValue(key, out type)) return type;
					if (scope.RuntimeTypesBySimpleName.TryGetValue(key, out type)) return type;
				}
				if (_coreTypesByFullName.TryGetValue(key, out type)) return type;
				if (_coreTypesBySimpleName.TryGetValue(key, out type)) return type;
			}
			// 不再逐个程序集地查找类型：Assembly.GetType 会触发依赖程序的加载，
			// 在 VS 中会占用程序集加载锁，界面容易卡住。
			// 进程内已加载的程序集由后台的运行时扫描统一登记。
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

		#region 扫描

		/// <summary>
		/// <para>缓存过期时重新扫描</para>
		/// <para>源文件扫描很快，直接执行；程序集扫描较慢，放到后台线程，避免卡住补全</para>
		/// </summary>
		private static void EnsureScanned()
		{
			EnsureSourceScanned();
			EnsureAssembliesScanned();
		}

		/// <summary>
		/// <para>只扫描项目的源文件</para>
		/// <para>源文件扫描很快，直接执行；不会加载磁盘上的程序集</para>
		/// </summary>
		private static void EnsureSourceScanned()
		{
			// 核心程序集扫描很快，先同步完成，保证点号补全立即可用
			ScanCoreFramework();

			ScopeData scope;
			bool needSource = false;
			lock (_sync)
			{
				scope = ActiveScope;
				if (scope == null) return;
				if (!scope.SourceScanning
					&& (scope.SourceInvalidated
						|| scope.SourceScanTime == DateTime.MinValue
						|| (DateTime.Now - scope.SourceScanTime).TotalSeconds >= CacheSeconds))
				{
					scope.SourceScanning = true;
					// 扫描期间源文件又发生变化时，失效标记会再次被置上
					scope.SourceInvalidated = false;
					needSource = true;
				}
			}

			if (needSource)
			{
				try
				{
					ScanSources(scope);
				}
				finally
				{
					lock (_sync)
					{
						scope.SourceScanTime = DateTime.Now;
						scope.SourceScanning = false;
						// 扫描期间源文件又发生了变化：这次扫描的结果可能不是最新的，
						// 保持失效状态，下一次查询立即重新扫描
						if (scope.SourceInvalidated) scope.SourceScanTime = DateTime.MinValue;
						MergeResultsCore(scope);
					}
				}
			}
		}

		/// <summary>
		/// <para>扫描磁盘上的程序集与进程中已加载的程序集</para>
		/// <para>耗时较长，放到后台线程，避免卡住调用方（补全、悬停提示）</para>
		/// </summary>
		private static void EnsureAssembliesScanned()
		{
			ScopeData scope;
			bool needAssembly = false;
			bool needRuntime = false;
			lock (_sync)
			{
				scope = ActiveScope;
				if (scope == null) return;
				if (!scope.AssemblyScanning
					&& (scope.AssemblyScanTime == DateTime.MinValue || (DateTime.Now - scope.AssemblyScanTime).TotalSeconds >= AssemblyCacheSeconds))
				{
					scope.AssemblyScanning = true;
					needAssembly = true;
				}
				if (!scope.RuntimeScanning
					&& (scope.RuntimeScanTime == DateTime.MinValue || (DateTime.Now - scope.RuntimeScanTime).TotalSeconds >= AssemblyCacheSeconds))
				{
					scope.RuntimeScanning = true;
					needRuntime = true;
				}
			}

			if (needRuntime)
			{
				// 进程内已加载的程序集：不需要读磁盘，结果马上就能用
				_ = System.Threading.Tasks.Task.Run(() =>
				{
					try
					{
						ScanRuntimeAssemblies(scope);
					}
					catch (Exception)
					{
						// 忽略后台扫描的异常
					}
					finally
					{
						lock (_sync)
						{
							scope.RuntimeScanTime = DateTime.Now;
							scope.RuntimeScanning = false;
							MergeResultsCore(scope);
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
						ScanAssemblies(scope);
					}
					catch (Exception)
					{
						// 忽略后台扫描的异常
					}
					finally
					{
						lock (_sync)
						{
							scope.AssemblyScanTime = DateTime.Now;
							scope.AssemblyScanning = false;
							MergeResultsCore(scope);
						}
					}

					// XML 文档注释单独后台索引，不影响类型扫描的完成时间
					_ = System.Threading.Tasks.Task.Run(() => IndexAssemblyDocs(scope));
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
		private static void ScanSources(ScopeData scope)
		{
			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);
			var membersByFullName = new Dictionary<string, List<SourceMemberInfo>>(StringComparer.Ordinal);
			var membersBySimpleName = new Dictionary<string, List<SourceMemberInfo>>(StringComparer.Ordinal);
			var summariesByFullName = new Dictionary<string, string>(StringComparer.Ordinal);
			var summariesBySimpleName = new Dictionary<string, string>(StringComparer.Ordinal);

			string documentPath = scope.DocumentPath;

			// 当前项目（文档所在的项目）单独记录，用于确定「当前命名空间」
			string currentProject = FindNearestProject(documentPath);
			var currentProjectNamespaces = new List<string>();

			foreach (string project in GetProjectScope(documentPath))
			{
				List<string> own = string.Equals(project, currentProject, StringComparison.OrdinalIgnoreCase)
					? currentProjectNamespaces
					: null;
				// 引用到的项目也要监视：其中的源文件变化时同样要刷新类型信息
				EnsureWatcher(Path.GetDirectoryName(project));
				ScanProjectSource(project, namespaces, namespaceSet, typesByNamespace, typeSet, own,
					membersByFullName, membersBySimpleName, summariesByFullName, summariesBySimpleName);
			}

			string currentNamespace = ResolveCurrentNamespace(currentProject, currentProjectNamespaces);

			lock (_sync)
			{
				scope.SourceNamespaces = namespaces;
				scope.SourceTypesByNamespace = typesByNamespace;
				scope.SourceMembersByFullName = membersByFullName;
				scope.SourceMembersBySimpleName = membersBySimpleName;
				scope.SourceTypeSummariesByFullName = summariesByFullName;
				scope.SourceTypeSummariesBySimpleName = summariesBySimpleName;
				scope.CurrentNamespace = currentNamespace;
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

				// 项目文件里没有写 RootNamespace / AssemblyName 时，默认使用项目名
				// （与 MSBuild 的默认行为一致），但前提是项目中的命名空间确实以它开头
				string name = GetProjectName(projectFile);
				if (!string.IsNullOrEmpty(name) && HasNamespacePrefix(projectNamespaces, name)) return name;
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
		/// 项目名（去掉扩展名），MSBuild 默认用它作为程序集名与根命名空间
		/// </summary>
		private static string GetProjectName(string projectFile)
		{
			try
			{
				return Path.GetFileNameWithoutExtension(projectFile);
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// <para>项目中的命名空间是否以指定命名空间开头</para>
		/// <para>例如项目名是 "AScript.Test.Consoles"，项目中有 "AScript.Test.Consoles.Benchmarks"，返回 true</para>
		/// </summary>
		private static bool HasNamespacePrefix(List<string> namespaces, string prefix)
		{
			if (namespaces == null || string.IsNullOrEmpty(prefix)) return false;
			string start = prefix + ".";
			foreach (string ns in namespaces)
			{
				if (string.IsNullOrEmpty(ns)) continue;
				if (string.Equals(ns, prefix, StringComparison.Ordinal)) return true;
				if (ns.StartsWith(start, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 扫描引用程序集中的命名空间与导出类型
		/// </summary>
		private static void ScanAssemblies(ScopeData scope)
		{
			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);
			var typesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);
			var typesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);
			var paths = new List<string>();
			var outputPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach (string project in GetProjectScope(scope.DocumentPath))
			{
				// 项目自己编译出来的程序集：其中的类型可以补全成员
				foreach (string output in ResolveProjectOutputs(project))
				{
					if (outputPaths.Add(output)) paths.Add(output);
				}
				paths.AddRange(ResolveAssemblies(project));
				// 框架引用程序集不再加载：框架中的类型在进程内本来就已加载，
				// 全部读进来既慢又会影响 VS 自身的程序集加载
			}

			// 登记候选程序集：从内存加载的程序集没有上下文，
			// 运行时解析依赖时需要按简单名找到对应 dll（NuGet 的包各自在独立目录中）
			AssemblyMemoryLoader.RegisterCandidates(paths);

			int count = 0;
			foreach (string path in paths)
			{
				// 加载到 VS 进程中的程序集越多越容易拖慢 VS，限制一次扫描的数量
				if (count >= MaxAssemblyScanCount) break;
				if (!CanLoadInHost(path)) continue;
				count++;
				ScanAssembly(path, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
			}

			lock (_sync)
			{
				scope.AssemblyNamespaces = namespaces;
				scope.AssemblyTypesByNamespace = typesByNamespace;
				scope.AssemblyTypesByFullName = typesByFullName;
				scope.AssemblyTypesBySimpleName = typesBySimpleName;
				scope.AssemblyPaths = paths;
				scope.OutputPaths = outputPaths;

				// 记录编译产物的归属：运行时扫描时据此排除其它项目的产物
				foreach (string output in outputPaths)
				{
					RegisterOutputOwner(output, scope);
				}
			}
		}

		/// <summary>
		/// <para>登记编译产物的归属项目</para>
		/// <para>某个产物归属发生变化时，其它范围的运行时扫描结果需要重新计算，</para>
		/// <para>否则它们仍然能看到别人的类型</para>
		/// </summary>
		private static void RegisterOutputOwner(string path, ScopeData scope)
		{
			string owner;
			if (_outputOwners.TryGetValue(path, out owner) && !string.Equals(owner, scope.Key, StringComparison.OrdinalIgnoreCase))
			{
				// 该产物原来属于别的范围：让那些范围重新扫描运行时程序集
				foreach (ScopeData other in _scopes.Values)
				{
					if (string.Equals(other.Key, scope.Key, StringComparison.OrdinalIgnoreCase)) continue;
					if (other.OutputPaths.Contains(path)) continue;
					other.RuntimeScanTime = DateTime.MinValue;
					other.RuntimeTypesByFullName = new Dictionary<string, Type>(StringComparer.Ordinal);
					other.RuntimeTypesBySimpleName = new Dictionary<string, Type>(StringComparer.Ordinal);
					other.RuntimeTypesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
					other.RuntimeNamespaces = new List<string>();
				}
			}
			_outputOwners[path] = scope.Key;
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

			// 框架基础库有可能还没有被加载，先把它们加载进来，
			// 保证常用命名空间（System.Linq 等）中的类型始终可以补全
			foreach (string name in _coreAssemblyNames)
			{
				EnsureAssemblyLoaded(name);
			}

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
				_coreNamespacePrefixes = BuildNamespacePrefixes(namespaces);
				_coreNamespaceSet = new HashSet<string>(namespaces, StringComparer.Ordinal);
				_coreTypesByNamespace = typesByNamespace;
				_coreTypesByFullName = typesByFullName;
				_coreTypesBySimpleName = typesBySimpleName;
				// 一个类型都没有收到时允许下次重新扫描：
				// 框架程序集有可能在第一次扫描时尚未加载（加载失败时不会抛异常），
				// 这时如果把「已扫描」记下来，框架中的类型就永远拿不到了
				_coreScanned = typesByFullName.Count > 0;
			}
		}

		/// <summary>
		/// <para>确保框架基础库已经被加载</para>
		/// <para>框架基础库在宿主进程中是现成的，加载它们没有额外的代价，</para>
		/// <para>但能保证补全时常用命名空间中的类型总是可用</para>
		/// </summary>
		/// <param name="simpleName">程序集的简单名</param>
		private static void EnsureAssemblyLoaded(string simpleName)
		{
			try
			{
				Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
				foreach (Assembly assembly in assemblies)
				{
					if (assembly == null || assembly.IsDynamic) continue;
					string name;
					try
					{
						name = assembly.GetName().Name;
					}
					catch (Exception)
					{
						continue;
					}
					if (string.Equals(name, simpleName, StringComparison.OrdinalIgnoreCase)) return;
				}
				Assembly.Load(simpleName);
			}
			catch (Exception)
			{
				// 加载不了就算了，这些程序集不是必须的
			}
		}

		/// <summary>
		/// <para>收集命名空间的前缀</para>
		/// <para>命名空间 System.Text.RegularExpressions 的前缀有 System、System.Text、System.Text.RegularExpressions</para>
		/// <para>有了前缀集合，判断某个名称是不是命名空间就不需要逐个比较了</para>
		/// </summary>
		/// <param name="namespaces">命名空间</param>
		private static HashSet<string> BuildNamespacePrefixes(IEnumerable<string> namespaces)
		{
			var result = new HashSet<string>(StringComparer.Ordinal);
			if (namespaces == null) return result;
			foreach (string ns in namespaces)
			{
				if (string.IsNullOrEmpty(ns)) continue;
				result.Add(ns);
				int index = ns.IndexOf('.');
				while (index > 0)
				{
					result.Add(ns.Substring(0, index));
					index = ns.IndexOf('.', index + 1);
				}
			}
			return result;
		}

		/// <summary>
		/// <para>扫描进程内已经加载的程序集</para>
		/// <para>这些程序集不需要读磁盘，可以很快得到 System 等常用命名空间与类型</para>
		/// <para>其它项目的编译产物不在这里出现：它们由各自范围的程序集扫描负责，</para>
		/// <para>否则两个项目里同名的类型（例如 Order）会互相串扰</para>
		/// </summary>
		private static void ScanRuntimeAssemblies(ScopeData scope)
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
				if (!IsVisibleToScope(assembly, scope)) continue;
				CollectTypes(assembly, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
			}

			lock (_sync)
			{
				scope.RuntimeNamespaces = namespaces;
				scope.RuntimeTypesByNamespace = typesByNamespace;
				scope.RuntimeTypesByFullName = typesByFullName;
				scope.RuntimeTypesBySimpleName = typesBySimpleName;
			}
		}

		/// <summary>
		/// <para>判断进程内已加载的程序集是否应该出现在当前范围中</para>
		/// <para>只有与当前项目有关的程序集才参与补全：</para>
		/// <para>项目自身的编译产物，以及位于项目目录下的程序集；</para>
		/// <para>VS 自身、其它扩展、框架程序集与当前项目没有关系，</para>
		/// <para>它们会带来无关的命名空间与类型（例如 VS 编辑器内部的 ITextRange）</para>
		/// </summary>
		private static bool IsVisibleToScope(Assembly assembly, ScopeData scope)
		{
			if (scope == null) return true;

			string location;
			try
			{
				location = assembly.Location;
			}
			catch (Exception)
			{
				location = null;
			}
			if (string.IsNullOrEmpty(location))
			{
				// 从内存加载的程序集没有 Location，用加载时记录的来源路径判断
				location = AssemblyMemoryLoader.GetSourcePath(assembly);
			}
			if (string.IsNullOrEmpty(location)) return false;

			string owner;
			if (_outputOwners.TryGetValue(location, out owner))
			{
				return string.Equals(owner, scope.Key, StringComparison.OrdinalIgnoreCase);
			}
			// 位于项目目录下的程序集（例如项目引用的程序集）属于当前项目
			return IsUnderDirectory(location, scope.Key);
		}

		/// <summary>
		/// <para>判断路径是否位于指定的目录之下</para>
		/// </summary>
		/// <param name="path">路径</param>
		/// <param name="directory">目录</param>
		private static bool IsUnderDirectory(string path, string directory)
		{
			if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(directory)) return false;
			string normalizedPath = path.Replace('/', '\\').TrimEnd('\\');
			string normalizedDirectory = directory.Replace('/', '\\').TrimEnd('\\');
			if (normalizedDirectory.Length == 0) return false;
			return normalizedPath.StartsWith(normalizedDirectory + "\\", StringComparison.OrdinalIgnoreCase);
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
				return;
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
				// 嵌套类型（例如 System.Net.Mime.MediaTypeNames+Text）不能只按短名称使用，
				// 否则 Text 之类的名字会被误认为是类型
				if (IsNestedType(type)) continue;
				if (!typesBySimpleName.ContainsKey(name)) typesBySimpleName[name] = type;
			}
		}

		/// <summary>
		/// 类型是否是嵌套类型
		/// </summary>
		/// <param name="type">类型</param>
		private static bool IsNestedType(Type type)
		{
			if (type == null) return false;
			return type.IsNested;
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
			Dictionary<string, List<string>> typesByNamespace, HashSet<string> typeSet,
			List<string> projectNamespaces,
			Dictionary<string, List<SourceMemberInfo>> membersByFullName,
			Dictionary<string, List<SourceMemberInfo>> membersBySimpleName,
			Dictionary<string, string> summariesByFullName,
			Dictionary<string, string> summariesBySimpleName)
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

				// 类型中的成员：项目程序集无法在 VS 中加载时，成员信息只能来自源代码
				// 文档注释从原文读取（注释在扫描时被屏蔽了）
				SourceMemberScanner.Scan(code, content, namespacePositions,
					membersByFullName, membersBySimpleName, summariesByFullName, summariesBySimpleName);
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
		/// <para>判断程序集是否可以安全地加载到宿主（VS）进程中</para>
		/// <para>面向 .NET Core 及更高版本编译的程序集在 .NET Framework 的宿主进程中无法正常使用，</para>
		/// <para>加载它们既没有意义，还会拖慢 VS（这类程序集的类型信息由源码扫描提供）</para>
		/// </summary>
		private static bool CanLoadInHost(string path)
		{
			try
			{
				if (!File.Exists(path)) return false;
				byte[] bytes = File.ReadAllBytes(path);
				if (bytes == null || bytes.Length == 0) return false;
				string text = Encoding.ASCII.GetString(bytes);
				// 目标框架标记（例如 .NETCoreApp,Version=v8.0）会出现在程序集的元数据里
				return text.IndexOf(".NETCoreApp", StringComparison.Ordinal) < 0
					&& text.IndexOf(".NETPortable", StringComparison.Ordinal) < 0;
			}
			catch (Exception)
			{
				return false;
			}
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

			// 依赖不全时不枚举类型：枚举会触发程序集解析，
			// 在 VS 中会占用程序集加载锁，界面容易卡住
			if (!CanResolveDependencies(assembly)) return;

			CollectTypes(assembly, namespaces, namespaceSet, typesByNamespace, typeSet, typesByFullName, typesBySimpleName);
		}

		/// <summary>
		/// <para>判断程序集的依赖是否都能找到</para>
		/// <para>找不到依赖时枚举类型会触发运行时的程序集解析事件，</para>
		/// <para>在 VS 这样的宿主进程中这会拖慢甚至卡住界面</para>
		/// </summary>
		private static bool CanResolveDependencies(Assembly assembly)
		{
			AssemblyName[] references;
			try
			{
				references = assembly.GetReferencedAssemblies();
			}
			catch (Exception)
			{
				return false;
			}
			if (references == null) return true;

			foreach (AssemblyName reference in references)
			{
				string simpleName;
				try
				{
					simpleName = reference.Name;
				}
				catch (Exception)
				{
					continue;
				}
				if (string.IsNullOrEmpty(simpleName)) continue;
				if (AssemblyMemoryLoader.IsLoaded(simpleName)) continue;
				if (AssemblyMemoryLoader.HasCandidate(simpleName)) continue;
				// 框架自带的程序集由宿主进程提供，没有被加载不代表无法使用
				if (IsFrameworkAssembly(simpleName)) continue;
				return false;
			}
			return true;
		}

		/// <summary>
		/// <para>是否是框架自带的程序集</para>
		/// <para>这些程序集由宿主进程（VS 是 .NET Framework 4.x）提供，</para>
		/// <para>引用它们不会导致程序集无法使用</para>
		/// </summary>
		/// <param name="simpleName">程序集的简单名</param>
		private static bool IsFrameworkAssembly(string simpleName)
		{
			if (string.IsNullOrEmpty(simpleName)) return false;
			if (simpleName == "mscorlib" || simpleName == "netstandard") return true;
			if (simpleName.StartsWith("System.", StringComparison.Ordinal)) return true;
			foreach (string name in _frameworkAssemblyNames)
			{
				if (string.Equals(simpleName, name, StringComparison.OrdinalIgnoreCase)) return true;
			}
			return false;
		}

		/// <summary>
		/// 框架自带的程序集（不在 System.* 命名空间中的那些）
		/// </summary>
		private static readonly string[] _frameworkAssemblyNames = new[]
		{
			"System", "Microsoft.CSharp", "Microsoft.VisualBasic", "Microsoft.Win32",
			"Microsoft.Win32.Registry", "WindowsBase", "PresentationCore", "PresentationFramework",
			"UIAutomationClient", "UIAutomationProvider", "UIAutomationTypes",
		};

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
		/// 合并源文件与程序集两批扫描结果（调用方需要持有 _sync 锁）
		/// </summary>
		/// <param name="scope">要合并的范围</param>
		private static void MergeResultsCore(ScopeData scope)
		{
			if (scope == null) return;

			var namespaces = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			foreach (string ns in scope.SourceNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}
			foreach (string ns in scope.AssemblyNamespaces)
			{
				if (namespaceSet.Add(ns)) namespaces.Add(ns);
			}
			foreach (string ns in scope.RuntimeNamespaces)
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
			MergeTypes(typesByNamespace, scope.SourceTypesByNamespace);
			MergeTypes(typesByNamespace, scope.AssemblyTypesByNamespace);
			MergeTypes(typesByNamespace, scope.RuntimeTypesByNamespace);
			MergeTypes(typesByNamespace, _coreTypesByNamespace);

			var typeNames = new List<string>();
			var typeFullNames = new List<string>();
			var seenNames = new HashSet<string>(StringComparer.Ordinal);
			var seenFullNames = new HashSet<string>(StringComparer.Ordinal);
			foreach (var pair in typesByNamespace)
			{
				foreach (string name in pair.Value)
				{
					if (seenNames.Add(name)) typeNames.Add(name);
					string full = pair.Key.Length == 0 ? name : pair.Key + "." + name;
					if (seenFullNames.Add(full)) typeFullNames.Add(full);
				}
			}

			// 同名类型的解析：按来源的优先级依次登记，先登记的优先
			// （项目源文件 → 项目程序集 → 进程内程序集 → 框架），
			// 不能按命名空间的遍历顺序决定，否则两个项目里都有 Order 时结果不确定
			var fullNameBySimpleName = new Dictionary<string, string>(StringComparer.Ordinal);
			MergeSimpleNames(fullNameBySimpleName, scope.SourceTypesByNamespace);
			MergeSimpleNames(fullNameBySimpleName, scope.AssemblyTypesByNamespace);
			MergeSimpleNames(fullNameBySimpleName, scope.RuntimeTypesByNamespace);
			MergeSimpleNames(fullNameBySimpleName, _coreTypesByNamespace);

			scope.Namespaces = namespaces;
			scope.NamespacePrefixes = BuildNamespacePrefixes(namespaces);
			scope.NamespaceSet = new HashSet<string>(namespaces, StringComparer.Ordinal);
			scope.TypesByNamespace = typesByNamespace;
			scope.TypeNames = typeNames;
			scope.TypeFullNames = typeFullNames;
			scope.TypeFullNameBySimpleName = fullNameBySimpleName;

			// 「命名空间 → CLR 类型」：用于查找扩展方法
			var clrTypesByNamespace = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
			MergeClrTypes(clrTypesByNamespace, _coreTypesByFullName);
			MergeClrTypes(clrTypesByNamespace, scope.AssemblyTypesByFullName);
			MergeClrTypes(clrTypesByNamespace, scope.RuntimeTypesByFullName);
			scope.ClrTypesByNamespace = clrTypesByNamespace;

			// 类型数据已经更新：按此版本缓存的数据（例如扩展方法）需要重新计算，
			// 否则扫描完成之前缓存到的空结果会一直生效
			_clrTypesVersion++;
		}

		/// <summary>
		/// <para>合并「类型全名 → 类型」到「命名空间 → 类型」</para>
		/// <para>追加而不是覆盖：调用方按优先级依次合并多个来源，</para>
		/// <para>覆盖会导致后合并的来源把先合并的来源挤掉</para>
		/// <para>（例如项目程序集里的 System.Linq 类型会覆盖掉框架里的 System.Linq 类型，</para>
		/// <para>导致扩展方法大量丢失）</para>
		/// </summary>
		internal static void MergeClrTypes(Dictionary<string, List<Type>> target, Dictionary<string, Type> source)
		{
			if (target == null || source == null) return;
			// 每个命名空间中已经合并过的类型：用于去重
			var merged = new Dictionary<string, HashSet<Type>>(StringComparer.Ordinal);
			foreach (var pair in source)
			{
				Type type = pair.Value;
				if (type == null) continue;
				string ns = type.Namespace ?? string.Empty;
				HashSet<Type> set;
				if (!merged.TryGetValue(ns, out set))
				{
					set = new HashSet<Type>();
					merged[ns] = set;
					// 已经合并到目标中的类型也要参与去重
					List<Type> existing;
					if (target.TryGetValue(ns, out existing))
					{
						foreach (Type t in existing) set.Add(t);
					}
				}
				if (!set.Add(type)) continue;

				List<Type> list;
				if (!target.TryGetValue(ns, out list))
				{
					list = new List<Type>();
					target[ns] = list;
				}
				list.Add(type);
			}
		}

		/// <summary>
		/// <para>合并「命名空间 → 类型名」到「类型名 → 类型全名」</para>
		/// <para>已经登记过的类型名不再覆盖：调用方按优先级依次调用即可</para>
		/// </summary>
		private static void MergeSimpleNames(Dictionary<string, string> target, Dictionary<string, List<string>> source)
		{
			if (source == null) return;
			foreach (var pair in source)
			{
				foreach (string name in pair.Value)
				{
					if (target.ContainsKey(name)) continue;
					target[name] = pair.Key.Length == 0 ? name : pair.Key + "." + name;
				}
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
		private static void IndexAssemblyDocs(ScopeData scope)
		{
			List<string> paths;
			lock (_sync)
			{
				paths = new List<string>(scope.AssemblyPaths);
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

		#region 引用解析

		/// <summary>
		/// <para>解析项目自身编译出来的程序集</para>
		/// <para>项目中的类型只有拿到编译结果才能反射出成员，因此在 bin 目录下查找</para>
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

			string binDirectory = Path.Combine(directory, "bin");
			if (!Directory.Exists(binDirectory)) yield break;

			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string config in new[] { "Debug", "Release" })
			{
				string configDirectory = Path.Combine(binDirectory, config);
				if (!Directory.Exists(configDirectory)) continue;

				// bin\<配置>\<程序集名>.dll
				string direct = Path.Combine(configDirectory, assemblyName + ".dll");
				if (File.Exists(direct) && seen.Add(direct)) yield return direct;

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
					if (File.Exists(candidate) && seen.Add(candidate)) yield return candidate;
				}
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
				if (path != null && File.Exists(path)) yield return path;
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
		/// <para>被屏蔽的部分用空格替换，换行保留，因此结果与原文长度一致，位置一一对应</para>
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
					while (i < content.Length && content[i] != '\r' && content[i] != '\n')
					{
						builder.Append(' ');
						i++;
					}
					continue;
				}
				if (c == '/' && i + 1 < content.Length && content[i + 1] == '*')
				{
					builder.Append("  ");
					i += 2;
					while (i < content.Length && !(content[i] == '*' && i + 1 < content.Length && content[i + 1] == '/'))
					{
						builder.Append(content[i] == '\r' || content[i] == '\n' ? content[i] : ' ');
						i++;
					}
					if (i < content.Length)
					{
						builder.Append("  ");
						i = Math.Min(content.Length, i + 2);
					}
					continue;
				}
				if (c == '"' || c == '\'')
				{
					char quote = c;
					bool verbatim = quote == '"' && i > 0 && content[i - 1] == '@';
					builder.Append(' ');
					i++;
					while (i < content.Length)
					{
						if (!verbatim && content[i] == '\\')
						{
							int count = Math.Min(2, content.Length - i);
							builder.Append(' ', count);
							i += count;
							continue;
						}
						if (content[i] == quote)
						{
							// 逐字字符串里的 "" 表示一个引号
							if (verbatim && i + 1 < content.Length && content[i + 1] == quote)
							{
								builder.Append("  ");
								i += 2;
								continue;
							}
							builder.Append(' ');
							i++;
							break;
						}
						builder.Append(content[i] == '\r' || content[i] == '\n' ? content[i] : ' ');
						i++;
					}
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
