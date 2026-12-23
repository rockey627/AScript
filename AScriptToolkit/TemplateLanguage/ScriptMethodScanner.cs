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
		/// <summary>方法体（或表达式体）的起始位置，找不到时为 -1</summary>
		public int BodyStart { get; internal set; }
		/// <summary>方法体（或表达式体）的结束位置，找不到时为 -1</summary>
		public int BodyEnd { get; internal set; }
		/// <summary>参数列表在脚本内容中的起始位置，找不到时为 -1</summary>
		public int ParametersStart { get; internal set; }
		/// <summary>参数列表的长度</summary>
		public int ParametersLength { get; internal set; }

		public ScriptMethod(string name, string returnType, string parameters)
		{
			this.Name = name;
			this.ReturnType = returnType;
			this.Parameters = parameters;
			this.BodyStart = -1;
			this.BodyEnd = -1;
			this.ParametersStart = -1;
			this.ParametersLength = 0;
			this.Description = string.IsNullOrEmpty(returnType)
				? name + "(" + parameters + ")"
				: returnType + " " + name + "(" + parameters + ")";
		}

		/// <summary>
		/// 是否有方法体（参数只在方法体内部可见）
		/// </summary>
		public bool HasBody
		{
			get { return BodyStart >= 0 && BodyEnd >= BodyStart; }
		}

		/// <summary>
		/// 指定位置是否在方法体内部
		/// </summary>
		/// <param name="position">位置（脚本内容中的偏移）</param>
		public bool Contains(int position)
		{
			return HasBody && position >= BodyStart && position <= BodyEnd;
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
				var method = new ScriptMethod(name, type, args);
				method.ParametersStart = match.Groups["args"].Index;
				method.ParametersLength = match.Groups["args"].Length;
				SetBody(masked, match, method);
				result.Add(method);
			}
			return result;
		}

		/// <summary>
		/// <para>记录方法体的位置</para>
		/// <para>方法体是 '{' ... '}'，表达式体是 =&gt; 之后的那一段</para>
		/// </summary>
		private static void SetBody(string masked, Match match, ScriptMethod method)
		{
			int end = match.Index + match.Length;
			if (end <= 0) return;
			// 方法声明以 '{' 或 '=>' 结尾
			if (masked[end - 1] == '{')
			{
				method.BodyStart = end - 1;
				method.BodyEnd = FindBlockEnd(masked, end - 1);
				return;
			}
			method.BodyStart = end;
			method.BodyEnd = FindExpressionEnd(masked, end);
		}

		/// <summary>
		/// <para>计算方法体（或 lambda 表达式体）的结束位置</para>
		/// <para>bodyStart 处是 '{' 时按代码块处理，否则按表达式处理</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="bodyStart">方法体的起始位置</param>
		/// <returns>结束位置，找不到时返回 -1</returns>
		public static int FindBodyEnd(string text, int bodyStart)
		{
			if (string.IsNullOrEmpty(text)) return -1;
			int i = bodyStart;
			while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
			if (i >= text.Length) return -1;
			if (text[i] == '{') return FindBlockEnd(text, i);
			return FindExpressionEnd(text, i);
		}

		/// <summary>
		/// 找出与 '{' 配对的 '}' 的位置，找不到时返回文本的末尾
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="braceIndex"> '{' 的位置</param>
		public static int FindBlockEnd(string text, int braceIndex)
		{
			if (string.IsNullOrEmpty(text)) return -1;
			int depth = 0;
			for (int i = braceIndex; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '{') depth++;
				else if (c == '}')
				{
					depth--;
					if (depth == 0) return i;
				}
			}
			return text.Length - 1;
		}

		/// <summary>
		/// <para>找出表达式体的结束位置</para>
		/// <para>表达式在分号、换行或者外层调用的右括号处结束</para>
		/// </summary>
		/// <param name="text">脚本内容（字符串与注释已经屏蔽）</param>
		/// <param name="start">表达式的起始位置</param>
		public static int FindExpressionEnd(string text, int start)
		{
			if (string.IsNullOrEmpty(text)) return -1;
			int depth = 0;
			for (int i = start; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '(' || c == '[' || c == '{') depth++;
				else if (c == ')' || c == ']' || c == '}')
				{
					// 多余的右括号：表达式到这里就结束了
					if (depth == 0) return i;
					depth--;
				}
				else if (depth == 0 && (c == ';' || c == '\n' || c == '\r')) return i;
			}
			return text.Length - 1;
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
			return ScriptLexer.MaskStringsAndComments(text);
		}
	}
}
