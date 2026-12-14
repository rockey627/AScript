using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 脚本中声明的变量
	/// </summary>
	public sealed class ScriptVariable
	{
		/// <summary>变量名</summary>
		public string Name { get; private set; }
		/// <summary>类型名，未知时为 null</summary>
		public string TypeName { get; private set; }
		/// <summary>说明</summary>
		public string Description { get; private set; }
		/// <summary>是否由指令声明</summary>
		public bool IsDirective { get; private set; }

		public ScriptVariable(string name, string typeName, string description, bool isDirective)
		{
			this.Name = name;
			this.TypeName = typeName;
			this.Description = description;
			this.IsDirective = isDirective;
		}
	}

	/// <summary>
	/// <para>扫描脚本块中的变量声明</para>
	/// <para>支持 @parameter / @context 指令声明的变量，以及 var、类型声明、foreach、for 中声明的局部变量</para>
	/// </summary>
	public static class ScriptVariableScanner
	{
		private static readonly Regex _directiveRegex = new Regex(
			@"^\s*(parameter|context)\s+([A-Za-z_]\w*)\s*([A-Za-z_][\w\.]*(?:\s*<[^>]*>)?(?:\s*\[\s*\])?)?\s*;",
			RegexOptions.Multiline | RegexOptions.Compiled);

		private static readonly Regex _foreachRegex = new Regex(
			@"foreach\s*\(\s*(?:var\s+)?([A-Za-z_]\w*)\s+([A-Za-z_]\w*)",
			RegexOptions.Compiled);

		private static readonly Regex _forRegex = new Regex(
			@"for\s*\(\s*(?:var\s+)?([A-Za-z_]\w*)\s+([A-Za-z_]\w*)\s*=",
			RegexOptions.Compiled);

		private static readonly Regex _varRegex = new Regex(
			@"(?<![\w\.])var\s+([A-Za-z_]\w*)",
			RegexOptions.Compiled);

		private static readonly Regex _typedRegex = new Regex(
			@"(?<![\w\.\)\]])(?:readonly\s+|const\s+|static\s+)*(string|bool|char|byte|sbyte|short|ushort|int|uint|long|ulong|float|double|decimal|object|DateTime|TimeSpan|Guid|Version|List|HashSet|Dictionary|IList|IDictionary|IEnumerable|Array|Task|Thread|ExpandoObject|[A-Z][A-Za-z0-9_]*)\s*([A-Za-z_]\w*)\s*(?=[=;,)])",
			RegexOptions.Compiled);

		private static readonly Regex _assignmentRegex = new Regex(
			@"(?<![\w\.\]\)])([A-Za-z_]\w*)\s*=(?![=])",
			RegexOptions.Compiled);

		/// <summary>
		/// 扫描整个文档中指令声明的变量
		/// </summary>
		public static List<ScriptVariable> ScanDirectives(TemplateDocument document)
		{
			var result = new List<ScriptVariable>();
			if (document == null) return result;
			foreach (var region in document.Regions)
			{
				if (region.Type != TemplateRegionType.Directive) continue;
				string text = document.GetScriptText(region);
				foreach (Match match in _directiveRegex.Matches(text))
				{
					string kind = match.Groups[1].Value;
					string name = match.Groups[2].Value;
					string typeName = match.Groups[3].Success ? match.Groups[3].Value : null;
					string desc = kind == "parameter"
						? "模板参数（由 @parameter 声明）"
						: "模板上下文对象（由 @context 声明）";
					result.Add(new ScriptVariable(name, typeName, desc, true));
				}
			}
			return result;
		}

		/// <summary>
		/// 扫描脚本区域中声明的局部变量
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="caret">光标位置（脚本内容内的偏移），只扫描该位置之前的声明</param>
		/// <param name="includeDirectives">是否把指令声明的变量也加入结果</param>
		public static List<ScriptVariable> ScanLocals(string scriptText, int caret)
		{
			var result = new List<ScriptVariable>();
			if (string.IsNullOrEmpty(scriptText)) return result;

			int limit = caret < 0 ? scriptText.Length : Math.Min(caret, scriptText.Length);
			string head = scriptText.Substring(0, limit);

			// foreach (var item in list)
			foreach (Match match in _foreachRegex.Matches(head))
			{
				string typeName = match.Groups[1].Value == "var" ? null : match.Groups[1].Value;
				result.Add(new ScriptVariable(match.Groups[2].Value, typeName, "foreach 循环变量", false));
			}

			// for (int i = 0; ...)
			foreach (Match match in _forRegex.Matches(head))
			{
				string typeName = match.Groups[1].Value == "var" ? null : match.Groups[1].Value;
				result.Add(new ScriptVariable(match.Groups[2].Value, typeName, "for 循环变量", false));
			}

			// var name
			foreach (Match match in _varRegex.Matches(head))
			{
				result.Add(new ScriptVariable(match.Groups[1].Value, null, "局部变量", false));
			}

			// Type name
			foreach (Match match in _typedRegex.Matches(head))
			{
				result.Add(new ScriptVariable(match.Groups[2].Value, match.Groups[1].Value, "局部变量", false));
			}

			// 赋值语句推断出的变量
			foreach (Match match in _assignmentRegex.Matches(head))
			{
				string name = match.Groups[1].Value;
				if (AScriptSymbols.IsKeyword(name)) continue;
				result.Add(new ScriptVariable(name, null, "局部变量", false));
			}

			return Deduplicate(result);
		}

		private static List<ScriptVariable> Deduplicate(List<ScriptVariable> items)
		{
			var seen = new Dictionary<string, ScriptVariable>(StringComparer.Ordinal);
			var ordered = new List<ScriptVariable>();
			foreach (var item in items)
			{
				ScriptVariable exist;
				if (seen.TryGetValue(item.Name, out exist))
				{
					// 已存在且新的一条没有类型信息，保留信息更完整的一条
					if (exist.TypeName == null && item.TypeName != null)
					{
						seen[item.Name] = item;
					}
					continue;
				}
				seen[item.Name] = item;
				ordered.Add(item);
			}
			return ordered;
		}
	}
}
