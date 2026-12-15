using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>当前项目的命名空间与类型信息</para>
	/// <para>扫描当前解决方案（.sln）目录下的 C# 源文件，收集命名空间与类型名，</para>
	/// <para>用于 @using 之后补全命名空间、@parameter / @context 之后补全类型</para>
	/// <para>扫描结果有缓存，不会每次按键都重新读取磁盘</para>
	/// </summary>
	public static class TemplateProjectInfo
	{
		private static readonly object _sync = new object();

		/// <summary>缓存有效期（秒）</summary>
		private const int CacheSeconds = 120;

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

		private static string _rootDirectory;
		private static DateTime _scanTime = DateTime.MinValue;
		private static IReadOnlyList<string> _namespaces = new string[0];
		private static IReadOnlyList<string> _types = new string[0];

		/// <summary>
		/// 当前项目的根目录（包含 .sln 或 .csproj 的目录）
		/// </summary>
		public static string RootDirectory
		{
			get { lock (_sync) { return _rootDirectory; } }
		}

		/// <summary>
		/// <para>根据当前文档的路径设置项目根目录</para>
		/// <para>从文档所在目录向上查找包含 .sln 或 .csproj 的目录</para>
		/// </summary>
		/// <param name="filePath">当前文档的路径</param>
		public static void SetDocumentPath(string filePath)
		{
			if (string.IsNullOrEmpty(filePath)) return;
			string directory;
			try
			{
				directory = Path.GetDirectoryName(filePath);
			}
			catch (Exception)
			{
				return;
			}
			if (string.IsNullOrEmpty(directory)) return;

			string root = FindRootDirectory(directory);
			lock (_sync)
			{
				if (string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase)) return;
				_rootDirectory = root;
				_scanTime = DateTime.MinValue;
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
				lock (_sync) { return _namespaces; }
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
				lock (_sync) { return _types; }
			}
		}

		/// <summary>
		/// <para>向上查找项目的根目录</para>
		/// <para>优先查找包含 .sln 的目录（整个解决方案），找不到时再查找包含 .csproj 的目录</para>
		/// </summary>
		private static string FindRootDirectory(string directory)
		{
			string projectDirectory = null;
			string current = directory;
			for (int i = 0; i < 10 && !string.IsNullOrEmpty(current); i++)
			{
				try
				{
					if (Directory.GetFiles(current, "*.sln").Length > 0) return current;
					if (projectDirectory == null && Directory.GetFiles(current, "*.csproj").Length > 0)
					{
						projectDirectory = current;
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
			return projectDirectory ?? directory;
		}

		/// <summary>
		/// 缓存过期时重新扫描
		/// </summary>
		private static void EnsureScanned()
		{
			lock (_sync)
			{
				if (_rootDirectory == null) return;
				if (_scanTime != DateTime.MinValue
					&& (DateTime.Now - _scanTime).TotalSeconds < CacheSeconds)
				{
					return;
				}
			}
			Scan();
		}

		/// <summary>
		/// 扫描项目中的命名空间与类型
		/// </summary>
		private static void Scan()
		{
			string root;
			lock (_sync)
			{
				root = _rootDirectory;
			}
			if (root == null) return;

			var namespaces = new List<string>();
			var types = new List<string>();
			var namespaceSet = new HashSet<string>(StringComparer.Ordinal);
			var typeSet = new HashSet<string>(StringComparer.Ordinal);

			int count = 0;
			foreach (string file in EnumerateSourceFiles(root))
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
					string name = match.Groups[1].Value;
					if (namespaceSet.Add(name)) namespaces.Add(name);
				}
				foreach (Match match in _typeRegex.Matches(code))
				{
					string name = match.Groups[1].Value;
					if (typeSet.Add(name)) types.Add(name);
				}
			}

			lock (_sync)
			{
				_namespaces = namespaces;
				_types = types;
				_scanTime = DateTime.Now;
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
	}
}
