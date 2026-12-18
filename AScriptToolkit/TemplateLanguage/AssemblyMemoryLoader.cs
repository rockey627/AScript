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
	/// <para><b>这里不注册全局的 <see cref="AppDomain.AssemblyResolve"/></b>：
	/// 在 VS 这样的宿主进程里，程序集解析事件会在程序集加载锁内被触发，
	/// 在事件处理中再次加载程序集极容易造成死锁，表现为 VS 界面卡死。
	/// 依赖的解析改为：程序集加载之后按引用列表提前把依赖加载进来，
	/// 运行时再需要依赖时就能在进程内找到已经加载好的同名程序集。</para>
	/// </summary>
	public static class AssemblyMemoryLoader
	{
		private static readonly object _sync = new object();

		/// <summary>程序集路径 -> 已加载的程序集（加载失败时为 null）</summary>
		private static readonly Dictionary<string, Assembly> _assemblies =
			new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

		/// <summary>程序集实例 -> 加载它的文件路径（从内存加载的程序集没有 Location）</summary>
		private static readonly Dictionary<Assembly, string> _sourcePaths = new Dictionary<Assembly, string>();

		/// <summary>正在加载中的程序集路径（防止互相引用时无限递归）</summary>
		private static readonly HashSet<string> _loading = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>依赖探测目录（已加载程序集所在目录），解析依赖时按顺序查找</summary>
		private static readonly List<string> _probeDirectories = new List<string>();

		/// <summary>候选程序集：简单名 -> 程序集路径列表</summary>
		/// <remarks>
		/// 从内存加载的程序集没有上下文，运行时找不到依赖时只能靠已经加载好的同名程序集。
		/// NuGet 的每个包都放在各自的目录里（例如 Microsoft.VisualStudio.Text.Data 与
		/// Microsoft.VisualStudio.Language 分属不同的包目录），因此需要把项目引用的
		/// 全部程序集登记为候选，解析依赖时按简单名查找。
		/// </remarks>
		private static readonly Dictionary<string, List<string>> _candidates =
			new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// 从内存中加载程序集
		/// </summary>
		/// <param name="path">程序集文件路径</param>
		/// <returns>加载到的程序集；失败时返回 null</returns>
		public static Assembly Load(string path)
		{
			if (string.IsNullOrEmpty(path)) return null;

			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(path);
			}
			catch (Exception)
			{
				fullPath = path;
			}

			lock (_sync)
			{
				Assembly cached;
				if (_assemblies.TryGetValue(fullPath, out cached)) return cached;
				// 正在加载中（互相引用），直接跳过，避免无限递归
				if (_loading.Contains(fullPath)) return null;
				_loading.Add(fullPath);
			}

			Assembly assembly = null;
			try
			{
				assembly = LoadCore(fullPath);
				// 依赖提前加载：运行时需要依赖时才能在进程内找到
				if (assembly != null) PreloadDependencies(assembly, 0);
			}
			catch (Exception)
			{
				assembly = null;
			}
			finally
			{
				lock (_sync)
				{
					_loading.Remove(fullPath);
					_assemblies[fullPath] = assembly;
				}
			}
			return assembly;
		}

		/// <summary>
		/// 读取文件内容并从内存中加载程序集
		/// </summary>
		private static Assembly LoadCore(string fullPath)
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
			if (name != null)
			{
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
				lock (_sync)
				{
					// 记录来源路径：从内存加载的程序集没有 Location，需要靠它判断归属的项目
					if (!_sourcePaths.ContainsKey(assembly)) _sourcePaths[assembly] = fullPath;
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
		/// <para>取得程序集的来源文件路径</para>
		/// <para>从内存加载的程序集没有 <see cref="Assembly.Location"/>，用它来区分</para>
		/// <para>「哪个项目的编译产物」</para>
		/// </summary>
		/// <param name="assembly">程序集</param>
		/// <returns>来源文件路径；未知时返回 null</returns>
		public static string GetSourcePath(Assembly assembly)
		{
			if (assembly == null) return null;
			lock (_sync)
			{
				string path;
				return _sourcePaths.TryGetValue(assembly, out path) ? path : null;
			}
		}

		/// <summary>
		/// <para>提前加载程序集引用的依赖</para>
		/// <para>依赖加载好之后，运行时需要它们时就能在进程内找到同名的程序集</para>
		/// </summary>
		private static void PreloadDependencies(Assembly assembly, int depth)
		{
			if (assembly == null || depth > 3) return;

			AssemblyName[] references;
			try
			{
				// 只读元数据，不会触发依赖的加载
				references = assembly.GetReferencedAssemblies();
			}
			catch (Exception)
			{
				return;
			}
			if (references == null) return;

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
				if (IsLoaded(simpleName)) continue;

				string path = FindCandidatePath(simpleName);
				if (path == null) continue;
				Load(path);
			}
		}

		/// <summary>
		/// 进程中是否已经加载了同名程序集
		/// </summary>
		public static bool IsLoaded(string simpleName)
		{
			try
			{
				foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
				{
					try
					{
						if (loaded.IsDynamic) continue;
						if (string.Equals(loaded.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase)) return true;
					}
					catch (Exception)
					{
						// 忽略无法读取的程序集
					}
				}
			}
			catch (Exception)
			{
				// 忽略
			}
			return false;
		}

		/// <summary>
		/// 是否登记过同名程序集（登记过的程序集可以用来解析依赖）
		/// </summary>
		public static bool HasCandidate(string simpleName)
		{
			if (string.IsNullOrEmpty(simpleName)) return false;
			lock (_sync)
			{
				return _candidates.ContainsKey(simpleName);
			}
		}

		/// <summary>
		/// 查找同名程序集的候选路径
		/// </summary>
		private static string FindCandidatePath(string simpleName)
		{
			List<string> candidates;
			lock (_sync)
			{
				_candidates.TryGetValue(simpleName, out candidates);
			}
			if (candidates != null)
			{
				foreach (string candidate in candidates)
				{
					try
					{
						if (File.Exists(candidate)) return candidate;
					}
					catch (Exception)
					{
						// 忽略
					}
				}
			}

			foreach (string directory in GetProbeDirectories(null))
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
				try
				{
					if (File.Exists(candidate)) return candidate;
				}
				catch (Exception)
				{
					// 忽略
				}
			}
			return null;
		}

		/// <summary>
		/// 登记候选程序集（项目引用的全部程序集），用于解析依赖
		/// </summary>
		/// <param name="assemblyPaths">程序集文件路径</param>
		public static void RegisterCandidates(IEnumerable<string> assemblyPaths)
		{
			if (assemblyPaths == null) return;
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
	}
}
