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

		public SourceMemberInfo(string name, string typeName, string kind, string parameters)
			: this(name, typeName, kind, parameters, null)
		{
		}

		public SourceMemberInfo(string name, string typeName, string kind, string parameters, string declaringTypeName)
		{
			this.Name = name;
			this.TypeName = typeName;
			this.Kind = kind;
			this.Parameters = parameters;
			this.DeclaringTypeName = declaringTypeName;
		}

		/// <summary>
		/// <para>显示文本，例如：属性 string Order.OrderNo、方法 bool customFlag(Order order)</para>
		/// <para>属性带上所属类型的短名称，方便区分不同类里的同名属性</para>
		/// </summary>
		public string DisplayText
		{
			get
			{
				if (this.Kind == "方法")
				{
					string type = string.IsNullOrEmpty(this.TypeName) ? "void" : this.TypeName;
					return type + " " + this.Name + "(" + (this.Parameters ?? string.Empty) + ")";
				}
				if (string.IsNullOrEmpty(this.TypeName)) return this.Name;
				string prefix = string.IsNullOrEmpty(this.DeclaringTypeName) ? string.Empty : this.DeclaringTypeName + ".";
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
		/// <param name="code">去掉注释与字符串的源代码</param>
		/// <param name="namespacePositions">命名空间声明的位置与名称</param>
		/// <param name="byFullName">按「命名空间.类型名」保存的成员</param>
		/// <param name="bySimpleName">按类型名保存的成员</param>
		public static void Scan(string code, List<KeyValuePair<int, string>> namespacePositions,
			Dictionary<string, List<SourceMemberInfo>> byFullName,
			Dictionary<string, List<SourceMemberInfo>> bySimpleName)
		{
			if (string.IsNullOrEmpty(code)) return;

			foreach (Match typeMatch in _typeRegex.Matches(code))
			{
				string typeName = typeMatch.Groups[1].Value;
				string body = GetBody(code, typeMatch.Index + typeMatch.Length);
				if (string.IsNullOrEmpty(body)) continue;

				var members = new List<SourceMemberInfo>();
				CollectMembers(body, members, typeName);
				if (members.Count == 0) continue;

				string namespaceName = FindNamespaceAt(namespacePositions, typeMatch.Index);
				string fullName = string.IsNullOrEmpty(namespaceName) ? typeName : namespaceName + "." + typeName;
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
		/// <para>取类型声明之后的大括号中的内容</para>
		/// <para>没有类型体（例如 record 的主构造函数写法）时返回 null</para>
		/// </summary>
		private static string GetBody(string code, int fromIndex)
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
				if (c == ';') return null;
			}
			if (start < 0) return null;

			int depth = 0;
			for (int i = start; i < code.Length; i++)
			{
				char c = code[i];
				if (c == '{') depth++;
				else if (c == '}')
				{
					depth--;
					if (depth == 0) return code.Substring(start + 1, i - start - 1);
				}
			}
			return code.Substring(start + 1);
		}

		/// <summary>
		/// 收集类型体中的成员
		/// </summary>
		private static void CollectMembers(string body, List<SourceMemberInfo> members, string declaringTypeName)
		{
			var names = new HashSet<string>(StringComparer.Ordinal);

			foreach (Match match in _propertyRegex.Matches(body))
			{
				string type = match.Groups[1].Value.Trim();
				string name = match.Groups[2].Value;
				if (!IsValidMember(type, name) || !names.Add(name)) continue;
				members.Add(new SourceMemberInfo(name, type, "属性", null, declaringTypeName));
			}

			foreach (Match match in _methodRegex.Matches(body))
			{
				string type = match.Groups[1].Value.Trim();
				string name = match.Groups[2].Value;
				string parameters = match.Groups[3].Value.Trim();
				if (!IsValidMember(type, name) || !names.Add(name)) continue;
				members.Add(new SourceMemberInfo(name, type, "方法", parameters, declaringTypeName));
			}

			foreach (Match match in _fieldRegex.Matches(body))
			{
				string type = match.Groups[1].Value.Trim();
				string name = match.Groups[2].Value;
				if (!IsValidMember(type, name) || !names.Add(name)) continue;
				members.Add(new SourceMemberInfo(name, type, "字段", null, declaringTypeName));
			}
		}

		private static bool IsValidMember(string type, string name)
		{
			if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(name)) return false;
			if (_typeKeywords.Contains(type) || _typeKeywords.Contains(name)) return false;
			return true;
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
