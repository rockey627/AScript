using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>模板中可见的命名空间</para>
	/// <para>与 C# 的规则一致：</para>
	/// <para>1、默认引入 System、System.Collections.Generic、System.Linq；</para>
	/// <para>2、加上模板中 @using 声明的命名空间；</para>
	/// <para>3、加上当前文件所在目录的命名空间；</para>
	/// <para>4、加上当前项目的命名空间及其上级命名空间。</para>
	/// </summary>
	public static class TemplateUsingResolver
	{
		/// <summary>
		/// 默认引入的命名空间
		/// </summary>
		private static readonly string[] _defaultNamespaces = new[]
		{
			"System", "System.Collections.Generic", "System.Linq",
		};

		private static readonly Regex _usingRegex = new Regex(
			@"^\s*using\s+([A-Za-z_][\w\.]*)",
			RegexOptions.Compiled);

		/// <summary>
		/// 默认引入的命名空间
		/// </summary>
		public static IReadOnlyList<string> DefaultNamespaces
		{
			get { return _defaultNamespaces; }
		}

		/// <summary>
		/// <para>获取模板中可见的命名空间</para>
		/// <para>类型补全、扩展方法补全都只使用这些命名空间中的类型</para>
		/// <para>与 C# 一致：默认引入的命名空间 + 模板中 @using 的命名空间 +</para>
		/// <para>当前文件所在目录的命名空间 + 当前命名空间及其上级命名空间</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		public static List<string> GetVisibleNamespaces(TemplateDocument document)
		{
			var result = new List<string>();
			var seen = new HashSet<string>(StringComparer.Ordinal);

			foreach (string ns in _defaultNamespaces)
			{
				Add(result, seen, ns);
			}

			// 当前项目的命名空间及其上级命名空间
			string current = TemplateProjectInfo.CurrentNamespace;
			foreach (string ns in GetNamespaceWithAncestors(current))
			{
				Add(result, seen, ns);
			}

			// 当前文件所在目录的命名空间（该目录中的类型不需要 using 就能使用）
			Add(result, seen, TemplateProjectInfo.CurrentDirectoryNamespace);

			// 模板中 @using 声明的命名空间
			foreach (string ns in GetDeclaredNamespaces(document))
			{
				Add(result, seen, ns);
			}

			return result;
		}

		/// <summary>
		/// 获取模板中 @using 声明的命名空间
		/// </summary>
		/// <param name="document">模板文档</param>
		public static List<string> GetDeclaredNamespaces(TemplateDocument document)
		{
			var result = new List<string>();
			if (document == null) return result;
			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.Directive) continue;
				if (region.Directive != TemplateDirectiveType.Using) continue;
				string text = document.GetScriptText(region);
				Match match = _usingRegex.Match(text);
				if (!match.Success) continue;
				string ns = match.Groups[1].Value;
				if (ns.Length > 0) result.Add(ns);
			}
			return result;
		}

		/// <summary>
		/// <para>命名空间及其上级命名空间</para>
		/// <para>例如 "A.B.C" 得到 "A.B.C"、"A.B"、"A"</para>
		/// </summary>
		/// <param name="ns">命名空间</param>
		public static List<string> GetNamespaceWithAncestors(string ns)
		{
			var result = new List<string>();
			if (string.IsNullOrEmpty(ns)) return result;
			result.Add(ns);
			// 从最后一个点号截断，依次得到上一级命名空间
			int index = ns.LastIndexOf('.');
			while (index > 0)
			{
				ns = ns.Substring(0, index);
				result.Add(ns);
				index = ns.LastIndexOf('.');
			}
			return result;
		}

		private static void Add(List<string> result, HashSet<string> seen, string ns)
		{
			if (string.IsNullOrEmpty(ns)) return;
			if (!seen.Add(ns)) return;
			result.Add(ns);
		}
	}
}
