using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>从内存中加载程序集</para>
	/// <para><see cref="Assembly.LoadFrom(string)"/> 会一直占用 dll 文件（文件句柄要等程序集被回收才释放），
	/// 导致编译输出无法覆盖、无法删除（例如生成器重新生成 dll 时会失败）。
	/// 这里统一改成「先读入字节 → <see cref="Assembly.Load(byte[])"/>」，
	/// 加载完成后不再对文件持有任何句柄。</para>
	/// <para>从字节加载的程序集没有 Location，其依赖程序集需要自己解析：
	/// 这里注册 <see cref="AppDomain.AssemblyResolve"/>，
	/// 按「已加载程序集所在目录 → 程序目录」的顺序探测同名 dll，并同样从内存加载。</para>
	/// </summary>
	public static class AssemblyMemoryLoader
	{
		private static readonly object _sync = new object();

		/// <summary>程序集路径 -> 已加载的程序集（加载失败时为 null）</summary>
		private static readonly Dictionary<string, CacheEntry> _assemblies =
			new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);

		/// <summary>依赖探测目录（已加载程序集所在目录），解析依赖时按顺序查找</summary>
		private static readonly List<string> _probeDirectories = new List<string>();

		/// <summary>
		/// 程序集标识 -> 当前有效的程序集
		/// </summary>
		/// <remarks>
		/// 项目重新编译后，同一个标识会加载出新的实例。
		/// 这里记录每个标识当前有效的实例，保证「同一个程序集」在进程里始终是同一份，
		/// 智能提示与单文件生成器拿到的类型才是同一个。
		/// </remarks>
		private static readonly Dictionary<string, Assembly> _assembliesByIdentity =
			new Dictionary<string, Assembly>(StringComparer.Ordinal);

		/// <summary>候选程序集：简单名 -> 程序集路径列表</summary>
		/// <remarks>
		/// 从内存加载的程序集没有上下文，运行时找不到依赖时只会抛出 AssemblyResolve 事件。
		/// NuGet 的每个包都放在各自的目录里（例如 Microsoft.VisualStudio.Text.Data 与
		/// Microsoft.VisualStudio.Language 分属不同的包目录），因此需要把项目引用的
		/// 全部程序集登记为候选，解析依赖时按简单名查找。
		/// </remarks>
		private static readonly Dictionary<string, List<string>> _candidates =
			new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		private static bool _resolverRegistered;

		/// <summary>
		/// 从内存中加载程序集
		/// </summary>
		/// <param name="path">程序集文件路径</param>
		/// <returns>加载到的程序集；失败时返回 null</returns>
		public static Assembly Load(string path)
		{
			if (string.IsNullOrEmpty(path)) return null;

			// 目标框架与当前进程（.NET Framework）不兼容的程序集不能加载：
			// 它们的类型在 .NET Framework 里根本无法解析，
			// 加载了也只会让程序集标识被无效的副本占用
			if (!TemplateProjectInfo.IsFrameworkCompatible(path)) return null;

			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(path);
			}
			catch (Exception)
			{
				fullPath = path;
			}

			// 记录文件的修改时间与大小：项目重新编译之后要能拿到新的程序集
			DateTime writeTime = DateTime.MinValue;
			long length = 0;
			try
			{
				var info = new FileInfo(fullPath);
				writeTime = info.LastWriteTimeUtc;
				length = info.Length;
			}
			catch (Exception)
			{
				// 文件不存在或不可读
			}

			bool changed = false;
			lock (_sync)
			{
				CacheEntry cached;
				if (_assemblies.TryGetValue(fullPath, out cached))
				{
					if (cached.WriteTime == writeTime && cached.Length == length) return cached.Assembly;
					// 文件已经更新（重新编译），需要重新加载
					changed = true;
				}
			}

			Assembly assembly = LoadCore(fullPath, changed);

			lock (_sync)
			{
				_assemblies[fullPath] = new CacheEntry
				{
					Assembly = assembly,
					WriteTime = writeTime,
					Length = length,
				};
			}
			return assembly;
		}

		/// <summary>
		/// 读取文件内容并从内存中加载程序集
		/// </summary>
		/// <param name="fullPath">程序集文件的完整路径</param>
		/// <param name="reload">
		/// 文件是否已经更新。更新后必须重新加载，否则拿到的还是上一次编译的旧程序集
	/// </param>
		private static Assembly LoadCore(string fullPath, bool reload)
		{
			// 先取程序集标识（只短暂打开文件，随即关闭），用于复用进程里已有的同标识程序集
			AssemblyName name = null;
			try
			{
				name = AssemblyName.GetAssemblyName(fullPath);
			}
			catch (Exception)
			{
				// 不是程序集文件或文件不可读
			}

			// 进程里已经有同标识的程序集时直接复用，
			// 避免同一程序集被加载成多份（不同实例的类型无法互相赋值）
			// 但文件更新后必须重新加载，此时不复用旧实例
			if (name != null && !reload)
			{
				lock (_sync)
				{
					Assembly current;
					if (_assembliesByIdentity.TryGetValue(name.FullName, out current) && current != null)
					{
						return current;
					}
				}
				foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
				{
					try
					{
						if (loaded.IsDynamic) continue;
						if (loaded.GetName().FullName == name.FullName) return loaded;
					}
					catch (Exception)
					{
						// 忽略无法读取的程序集
					}
				}
			}

			byte[] bytes;
			try
			{
				bytes = File.ReadAllBytes(fullPath);
			}
			catch (Exception)
			{
				// 文件不存在或被占用时忽略
				return null;
			}
			if (bytes == null || bytes.Length == 0) return null;

			try
			{
				Assembly assembly = Assembly.Load(bytes);
				AddProbeDirectory(Path.GetDirectoryName(fullPath));
				EnsureResolver();
				// 记录该标识当前有效的实例：重新编译后拿到的是新实例
				if (name != null)
				{
					lock (_sync)
					{
						_assembliesByIdentity[name.FullName] = assembly;
					}
				}
				return assembly;
			}
			catch (Exception)
			{
				// 加载失败（例如缺少依赖）时忽略该程序集
				return null;
			}
		}

		/// <summary>
		/// 登记候选程序集（项目引用的全部程序集），用于解析依赖
		/// </summary>
		/// <param name="assemblyPaths">程序集文件路径</param>
		public static void RegisterCandidates(IEnumerable<string> assemblyPaths)
		{
			if (assemblyPaths == null) return;
			EnsureResolver();
			foreach (string path in assemblyPaths)
			{
				if (string.IsNullOrEmpty(path)) continue;
				string fullPath;
				try
				{
					fullPath = Path.GetFullPath(path);
				}
				catch (Exception)
				{
					continue;
				}
				if (!File.Exists(fullPath)) continue;

				string simpleName;
				try
				{
					simpleName = Path.GetFileNameWithoutExtension(fullPath);
				}
				catch (Exception)
				{
					continue;
				}
				if (string.IsNullOrEmpty(simpleName)) continue;

				lock (_sync)
				{
					List<string> list;
					if (!_candidates.TryGetValue(simpleName, out list))
					{
						list = new List<string>();
						_candidates[simpleName] = list;
					}
					if (!list.Contains(fullPath)) list.Add(fullPath);
				}

				AddProbeDirectory(Path.GetDirectoryName(fullPath));
			}
		}

		/// <summary>
		/// 注册依赖解析（只需要注册一次）
		/// </summary>
		private static void EnsureResolver()
		{
			if (_resolverRegistered) return;
			try
			{
				AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
				_resolverRegistered = true;
			}
			catch (Exception)
			{
				// 注册失败时依赖只能靠默认探测
			}
		}

		/// <summary>
		/// 解析依赖程序集：按探测目录依次找同名 dll，并从内存中加载
		/// </summary>
		private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
		{
			if (args == null || string.IsNullOrEmpty(args.Name)) return null;

			string simpleName;
			try
			{
				simpleName = new AssemblyName(args.Name).Name;
			}
			catch (Exception)
			{
				return null;
			}
			if (string.IsNullOrEmpty(simpleName)) return null;

			// 1、项目登记的候选程序集（按简单名精确匹配，命中率最高）
			List<string> candidates;
			lock (_sync)
			{
				_candidates.TryGetValue(simpleName, out candidates);
			}
			if (candidates != null)
			{
				foreach (string candidate in candidates)
				{
					Assembly assembly = Load(candidate);
					if (assembly != null) return assembly;
				}
			}

			// 2、按目录探测同名 dll
			foreach (string directory in GetProbeDirectories(args.RequestingAssembly))
			{
				string candidate;
				try
				{
					candidate = Path.Combine(directory, simpleName + ".dll");
				}
				catch (Exception)
				{
					continue;
				}
				if (!File.Exists(candidate)) continue;

				Assembly assembly = Load(candidate);
				if (assembly != null) return assembly;
			}
			return null;
		}

		/// <summary>
		/// 取得依赖探测目录（请求方所在目录优先）
		/// </summary>
		private static IEnumerable<string> GetProbeDirectories(Assembly requesting)
		{
			var directories = new List<string>();

			try
			{
				if (requesting != null && !string.IsNullOrEmpty(requesting.Location))
				{
					string dir = Path.GetDirectoryName(requesting.Location);
					if (!string.IsNullOrEmpty(dir)) directories.Add(dir);
				}
			}
			catch (Exception)
			{
				// 忽略
			}

			lock (_sync)
			{
				directories.AddRange(_probeDirectories);
			}

			try
			{
				string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
				if (!string.IsNullOrEmpty(baseDirectory)) directories.Add(baseDirectory);
			}
			catch (Exception)
			{
				// 忽略
			}

			return directories;
		}

		/// <summary>
		/// 登记探测目录（去重）
		/// </summary>
		private static void AddProbeDirectory(string directory)
		{
			if (string.IsNullOrEmpty(directory)) return;
			lock (_sync)
			{
				for (int i = 0; i < _probeDirectories.Count; i++)
				{
					if (string.Equals(_probeDirectories[i], directory, StringComparison.OrdinalIgnoreCase)) return;
				}
				_probeDirectories.Add(directory);
			}
		}

		/// <summary>
		/// 已加载程序集的缓存项
		/// </summary>
		private sealed class CacheEntry
		{
			/// <summary>已加载的程序集（加载失败时为 null）</summary>
			public Assembly Assembly { get; set; }

			/// <summary>加载时的文件修改时间</summary>
			public DateTime WriteTime { get; set; }

			/// <summary>加载时的文件大小</summary>
			public long Length { get; set; }
		}
	}
}
