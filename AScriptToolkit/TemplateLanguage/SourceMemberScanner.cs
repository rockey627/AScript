using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>源代码中扫描到的成员</para>
	/// <para>VS 中运行的是 .NET Framework 进程，项目编译出来的程序集（新版本的 .NET）无法加载，</para>
	/// <para>因此项目自身的类型只能从源代码中获取成员信息</para>
	/// </summary>
	public sealed class SourceMemberInfo
	{
		/// <summary>成员名</summary>
		public string Name { get; private set; }
		/// <summary>成员的类型（属性的类型、方法返回的类型）</summary>
		public string TypeName { get; private set; }
		/// <summary>成员的种类：属性、方法、字段</summary>
		public string Kind { get; private set; }
		/// <summary>参数列表（方法才有）</summary>
		public string Parameters { get; private set; }

		/// <summary>声明该成员的类型的短名称（例如 Order）</summary>
		public string DeclaringTypeName { get; private set; }

		/// <summary>文档注释中的说明（来自源码的 /// &lt;summary&gt;，没有则为 null）</summary>
		public string Summary { get; private set; }

		public SourceMemberInfo(string name, string typeName, string kind, string parameters)
			: this(name, typeName, kind, parameters, null, null)
		{
		}

		public SourceMemberInfo(string name, string typeName, string kind, string parameters, string declaringTypeName)
			: this(name, typeName, kind, parameters, declaringTypeName, null)
		{
		}

		public SourceMemberInfo(string name, string typeName, string kind, string parameters,
			string declaringTypeName, string summary)
		{
			this.Name = name;
			this.TypeName = typeName;
			this.Kind = kind;
			this.Parameters = parameters;
			this.DeclaringTypeName = declaringTypeName;
			this.Summary = summary;
		}

		/// <summary>
		/// <para>显示文本，例如：属性 string Order.OrderNo、方法 bool Order.customFlag(Order order)</para>
		/// <para>成员前带上所属类型的短名称，方便区分不同类里的同名成员</para>
		/// </summary>
		public string DisplayText
		{
			get
			{
				string prefix = string.IsNullOrEmpty(this.DeclaringTypeName) ? string.Empty : this.DeclaringTypeName + ".";
				if (this.Kind == "方法")
				{
					string type = string.IsNullOrEmpty(this.TypeName) ? "void" : this.TypeName;
					return type + " " + prefix + this.Name + "(" + (this.Parameters ?? string.Empty) + ")";
				}
				if (string.IsNullOrEmpty(this.TypeName)) return prefix + this.Name;
				return this.TypeName + " " + prefix + this.Name;
			}
		}
	}

	/// <summary>
	/// <para>从 C# 源代码中扫描类型以及它们的成员</para>
	/// <para>只处理带访问修饰符（public、protected、internal、private）的成员，避免把局部变量误认为成员</para>
	/// </summary>
	public static class SourceMemberScanner
	{
		private static readonly Regex _typeRegex = new Regex(
			@"\b(?:class|struct|interface|record)\s+([A-Za-z_][A-Za-z0-9_]*)",
			RegexOptions.Compiled);

		private static readonly Regex _propertyRegex = new Regex(
			@"(?:public|protected|internal|private)\s+(?:static\s+|virtual\s+|override\s+|new\s+|abstract\s+|sealed\s+|readonly\s+|required\s+|async\s+|extern\s+|partial\s+|const\s+)*([A-Za-z_][A-Za-z0-9_\.]*(?:\s*<[^<>]*>)?(?:\s*\[\s*\])?)\s+([A-Za-z_][A-Za-z0-9_]*)\s*\{",
			RegexOptions.Compiled);

		private static readonly Regex _methodRegex = new Regex(
			@"(?:public|protected|internal|private)\s+(?:static\s+|virtual\s+|override\s+|new\s+|abstract\s+|sealed\s+|async\s+|extern\s+|partial\s+)*([A-Za-z_][A-Za-z0-9_\.]*(?:\s*<[^<>]*>)?(?:\s*\[\s*\])?)\s+([A-Za-z_][A-Za-z0-9_]*)\s*\(([^)]*)\)",
			RegexOptions.Compiled);

		private static readonly Regex _fieldRegex = new Regex(
			@"(?:public|protected|internal|private)\s+(?:static\s+|readonly\s+|const\s+|volatile\s+|new\s+)*([A-Za-z_][A-Za-z0-9_\.]*(?:\s*<[^<>]*>)?(?:\s*\[\s*\])?)\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:=|;)",
			RegexOptions.Compiled);

		/// <summary>
		/// 不能作为成员类型的关键字
		/// </summary>
		private static readonly HashSet<string> _typeKeywords = new HashSet<string>(StringComparer.Ordinal)
		{
			"class", "struct", "interface", "enum", "record", "delegate", "event", "return", "new",
			"if", "else", "for", "foreach", "while", "switch", "case", "do", "try", "catch", "finally",
			"throw", "using", "lock", "get", "set", "operator", "partial", "static", "readonly", "const",
			"public", "private", "protected", "internal", "virtual", "override", "abstract", "sealed",
			"async", "extern", "where", "base", "this", "void", "ref", "out", "in", "params",
		};

		/// <summary>
		/// <para>扫描源代码中的类型成员</para>
		/// </summary>
		/// <param name="code">去掉注释与字符串的源代码（与原文等长，位置一一对应）</param>
		/// <param name="originalCode">源码原文（用于读取文档注释）</param>
		/// <param name="namespacePositions">命名空间声明的位置与名称</param>
		/// <param name="byFullName">按「命名空间.类型名」保存的成员</param>
		/// <param name="bySimpleName">按类型名保存的成员</param>
		/// <param name="summariesByFullName">按「命名空间.类型名」保存的类型文档注释</param>
		/// <param name="summariesBySimpleName">按类型名保存的类型文档注释</param>
		public static void Scan(string code, string originalCode, List<KeyValuePair<int, string>> namespacePositions,
			Dictionary<string, List<SourceMemberInfo>> byFullName,
			Dictionary<string, List<SourceMemberInfo>> bySimpleName,
			Dictionary<string, string> summariesByFullName,
			Dictionary<string, string> summariesBySimpleName)
		{
			if (string.IsNullOrEmpty(code)) return;

			var docBlocks = SourceDocReader.Parse(originalCode);

			foreach (Match typeMatch in _typeRegex.Matches(code))
			{
				string typeName = typeMatch.Groups[1].Value;
				int bodyStart;
				string body = GetBody(code, typeMatch.Index + typeMatch.Length, out bodyStart);
				if (string.IsNullOrEmpty(body)) continue;

				string namespaceName = FindNamespaceAt(namespacePositions, typeMatch.Index);
				string fullName = string.IsNullOrEmpty(namespaceName) ? typeName : namespaceName + "." + typeName;

				string summary = SourceDocReader.FindSummary(docBlocks, originalCode,
					FindDeclarationStart(code, typeMatch.Index));
				if (!string.IsNullOrEmpty(summary))
				{
					if (summariesByFullName != null && !summariesByFullName.ContainsKey(fullName))
						summariesByFullName[fullName] = summary;
					if (summariesBySimpleName != null && !summariesBySimpleName.ContainsKey(typeName))
						summariesBySimpleName[typeName] = summary;
				}

				var members = new List<SourceMemberInfo>();
				CollectMembers(body, bodyStart, members, typeName, docBlocks, originalCode);
				if (members.Count == 0) continue;

				Add(byFullName, fullName, members);
				Add(bySimpleName, typeName, members);
			}
		}

		/// <summary>
		/// 查找指定位置所属的命名空间（取该位置之前最后一个命名空间声明）
		/// </summary>
		private static string FindNamespaceAt(List<KeyValuePair<int, string>> namespacePositions, int index)
		{
			if (namespacePositions == null) return null;
			string result = null;
			foreach (var pair in namespacePositions)
			{
				if (pair.Key > index) break;
				result = pair.Value;
			}
			return result;
		}

		/// <summary>
		/// <para>取类型声明的开始位置</para>
		/// <para>声明从上一个语句结束（; { }）之后开始，文档注释就挂在它前面</para>
		/// </summary>
		private static int FindDeclarationStart(string code, int typeIndex)
		{
			int i = typeIndex - 1;
			while (i >= 0)
			{
				char c = code[i];
				if (c == '{' || c == '}' || c == ';') break;
				i--;
			}
			int start = i + 1;
			while (start < code.Length && char.IsWhiteSpace(code[start])) start++;
			return start;
		}

		/// <summary>
		/// <para>取类型声明之后的大括号中的内容</para>
		/// <para>没有类型体（例如 record 的主构造函数写法）时返回 null</para>
		/// </summary>
		/// <param name="code">源代码</param>
		/// <param name="fromIndex">开始查找的位置</param>
		/// <param name="bodyStart">类型体的起始位置（在 code 中的偏移）</param>
		private static string GetBody(string code, int fromIndex, out int bodyStart)
		{
			int limit = Math.Min(code.Length, fromIndex + 500);
			int start = -1;
			for (int i = fromIndex; i < limit; i++)
			{
				char c = code[i];
				if (c == '{')
				{
					start = i;
					break;
				}
				// 声明以分号结束，说明没有类型体
				if (c == ';')
				{
					bodyStart = fromIndex;
					return null;
				}
			}
			if (start < 0)
			{
				bodyStart = fromIndex;
				return null;
			}

			int depth = 0;
			for (int i = start; i < code.Length; i++)
			{
				char c = code[i];
				if (c == '{') depth++;
				else if (c == '}')
				{
					depth--;
					if (depth == 0)
					{
						bodyStart = start + 1;
						return code.Substring(start + 1, i - start - 1);
					}
				}
			}
			bodyStart = start + 1;
			return code.Substring(start + 1);
		}

		/// <summary>
		/// 收集类型体中的成员
		/// </summary>
		/// <param name="body">类型体的内容</param>
		/// <param name="bodyStart">类型体在源代码中的起始位置</param>
		/// <param name="members">收集到的成员</param>
		/// <param name="declaringTypeName">所属类型的名称</param>
		/// <param name="docBlocks">源码中的文档注释</param>
		/// <param name="originalCode">源码原文</param>
		private static void CollectMembers(string body, int bodyStart, List<SourceMemberInfo> members,
			string declaringTypeName, List<SourceDocReader.DocBlock> docBlocks, string originalCode)
		{
			var names = new HashSet<string>(StringComparer.Ordinal);

			foreach (Match match in _propertyRegex.Matches(body))
			{
				string type = match.Groups[1].Value.Trim();
				string name = match.Groups[2].Value;
				if (!IsValidMember(type, name) || !names.Add(name)) continue;
				members.Add(new SourceMemberInfo(name, type, "属性", null, declaringTypeName,
					FindSummary(docBlocks, originalCode, bodyStart + match.Index)));
			}

			foreach (Match match in _methodRegex.Matches(body))
			{
				string type = match.Groups[1].Value.Trim();
				string name = match.Groups[2].Value;
				string parameters = match.Groups[3].Value.Trim();
				if (!IsValidMember(type, name) || !names.Add(name)) continue;
				members.Add(new SourceMemberInfo(name, type, "方法", parameters, declaringTypeName,
					FindSummary(docBlocks, originalCode, bodyStart + match.Index)));
			}

			foreach (Match match in _fieldRegex.Matches(body))
			{
				string type = match.Groups[1].Value.Trim();
				string name = match.Groups[2].Value;
				if (!IsValidMember(type, name) || !names.Add(name)) continue;
				members.Add(new SourceMemberInfo(name, type, "字段", null, declaringTypeName,
					FindSummary(docBlocks, originalCode, bodyStart + match.Index)));
			}
		}

		private static bool IsValidMember(string type, string name)
		{
			if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(name)) return false;
			if (_typeKeywords.Contains(type) || _typeKeywords.Contains(name)) return false;
			return true;
		}

		/// <summary>
		/// 取出成员声明之前的文档注释
		/// </summary>
		private static string FindSummary(List<SourceDocReader.DocBlock> docBlocks, string originalCode, int index)
		{
			if (docBlocks == null || docBlocks.Count == 0) return null;
			return SourceDocReader.FindSummary(docBlocks, originalCode, index);
		}

		private static void Add(Dictionary<string, List<SourceMemberInfo>> index, string key, List<SourceMemberInfo> members)
		{
			if (index == null || string.IsNullOrEmpty(key)) return;
			List<SourceMemberInfo> list;
			if (!index.TryGetValue(key, out list))
			{
				list = new List<SourceMemberInfo>();
				index[key] = list;
			}
			foreach (SourceMemberInfo member in members)
			{
				bool exists = false;
				foreach (SourceMemberInfo item in list)
				{
					if (!string.Equals(item.Name, member.Name, StringComparison.Ordinal)) continue;
					exists = true;
					break;
				}
				if (!exists) list.Add(member);
			}
		}
	}
}
