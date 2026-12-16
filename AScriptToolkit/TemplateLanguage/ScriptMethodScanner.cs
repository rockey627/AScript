using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 脚本中定义的方法
	/// </summary>
	public sealed class ScriptMethod
	{
		/// <summary>方法名</summary>
		public string Name { get; private set; }
		/// <summary>返回类型</summary>
		public string ReturnType { get; private set; }
		/// <summary>参数列表</summary>
		public string Parameters { get; private set; }
		/// <summary>说明</summary>
		public string Description { get; private set; }

		public ScriptMethod(string name, string returnType, string parameters)
		{
			this.Name = name;
			this.ReturnType = returnType;
			this.Parameters = parameters;
			this.Description = string.IsNullOrEmpty(returnType)
				? name + "(" + parameters + ")"
				: returnType + " " + name + "(" + parameters + ")";
		}
	}

	/// <summary>
	/// <para>扫描脚本中定义的方法</para>
	/// <para>例如 int Add(int a, int b) { ... }，void Show(string text) { ... }</para>
	/// <para>该类不依赖编辑器，可以在任何环境中使用</para>
	/// </summary>
	public static class ScriptMethodScanner
	{
		/// <summary>
		/// 方法声明：修饰符 返回类型 方法名(参数) { 或者 =>
		/// </summary>
		private static readonly Regex _methodRegex = new Regex(
			@"(?<![\w\.])(?:(?:public|private|protected|internal|static|virtual|override|sealed|async|extern|partial|readonly|new)\s+)*(?<type>[A-Za-z_][\w\.]*(?:\s*<[^>]*>)?(?:\s*\[\s*\])?)\s+(?<name>[A-Za-z_]\w*)\s*\((?<args>[^()]*)\)\s*(?:\{|=>)",
			RegexOptions.Compiled);

		/// <summary>
		/// 可以作为返回类型的名字
		/// </summary>
		private static readonly HashSet<string> _typeKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"void", "var", "object", "string", "bool", "char", "byte", "sbyte", "short", "ushort",
			"int", "uint", "long", "ulong", "float", "double", "decimal", "dynamic",
		};

		/// <summary>
		/// <para>扫描文档中可见的方法</para>
		/// <para>包含当前脚本区域中定义的方法，以及当前区域之前的脚本块中定义的方法</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="currentRegion">当前所在的区域</param>
		public static List<ScriptMethod> ScanDocument(TemplateDocument document, TemplateRegion currentRegion)
		{
			var result = new List<ScriptMethod>();
			if (document == null) return result;

			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.ScriptBlock && region.Type != TemplateRegionType.ScriptLine)
				{
					continue;
				}
				// 当前区域之后的方法还没有定义
				if (currentRegion != null && region.Start > currentRegion.Start) continue;

				result.AddRange(ScanText(document.GetScriptText(region)));
			}
			return result;
		}

		/// <summary>
		/// 扫描一段脚本内容中定义的方法
		/// </summary>
		public static List<ScriptMethod> ScanText(string scriptText)
		{
			var result = new List<ScriptMethod>();
			if (string.IsNullOrEmpty(scriptText)) return result;

			// 字符串与注释中的内容不参与匹配
			string masked = MaskStringsAndComments(scriptText);

			foreach (Match match in _methodRegex.Matches(masked))
			{
				string name = match.Groups["name"].Value;
				if (AScriptSymbols.IsKeyword(name)) continue;

				string type = Normalize(match.Groups["type"].Value);
				if (!IsTypeName(type)) continue;

				// 方法声明只能出现在语句的开头
				if (!IsStatementStart(masked, match.Index)) continue;

				string args = match.Groups["args"].Value.Trim();
				result.Add(new ScriptMethod(name, type, args));
			}
			return result;
		}

		/// <summary>
		/// 去掉类型名中多余的空格（例如 List &lt;string&gt; 变成 List&lt;string&gt;）
		/// </summary>
		private static string Normalize(string type)
		{
			if (string.IsNullOrEmpty(type)) return type;
			var sb = new StringBuilder();
			foreach (char c in type)
			{
				if (c == ' ') continue;
				sb.Append(c);
			}
			return sb.ToString();
		}

		/// <summary>
		/// 是否是像类型名的名字（内置类型或者首字母大写的类型）
		/// </summary>
		private static bool IsTypeName(string type)
		{
			if (string.IsNullOrEmpty(type)) return false;
			if (_typeKeywords.Contains(type)) return true;
			if (AScriptSymbols.IsKeyword(type)) return false;
			if (char.IsUpper(type[0])) return true;
			return ScriptTypeResolver.IsKnownTypeName(type);
		}

		/// <summary>
		/// 指定位置是否是语句的开头（前面只有空白，或者以 ; { } 结束）
		/// </summary>
		private static bool IsStatementStart(string text, int index)
		{
			int i = index - 1;
			while (i >= 0 && char.IsWhiteSpace(text[i])) i--;
			if (i < 0) return true;
			return text[i] == ';' || text[i] == '{' || text[i] == '}';
		}

		/// <summary>
		/// <para>把字符串与注释替换成空格</para>
		/// <para>替换之后长度不变，位置仍然对得上</para>
		/// </summary>
		private static string MaskStringsAndComments(string text)
		{
			var chars = text.ToCharArray();
			foreach (var token in ScriptLexer.Tokenize(text, 0))
			{
				if (token.Kind != ScriptTokenKind.String && token.Kind != ScriptTokenKind.Comment) continue;
				int start = token.Start;
				int end = Math.Min(token.End, chars.Length);
				for (int i = start; i < end; i++)
				{
					chars[i] = ' ';
				}
			}
			return new string(chars);
		}
	}
}
