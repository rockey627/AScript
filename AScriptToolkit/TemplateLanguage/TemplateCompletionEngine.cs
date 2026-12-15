using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>模板语法与脚本的补全引擎</para>
	/// <para>该类不依赖编辑器，可以在任何环境中使用</para>
	/// </summary>
	public static class TemplateCompletionEngine
	{
		private static readonly string[] _namespaces = new[]
		{
			"System",
			"System.Collections",
			"System.Collections.Generic",
			"System.IO",
			"System.Text",
			"System.Linq",
			"System.Threading",
			"System.Threading.Tasks",
		};

		/// <summary>
		/// <para>指定区域是否提供智能提示</para>
		/// <para>脚本块（@{...}、@(...)）、脚本行（@...）、其中的指令以及表达式（${...}）提供智能提示，</para>
		/// <para>模板的普通文本中不提供智能提示</para>
		/// </summary>
		/// <param name="region">模板区域</param>
		/// <returns></returns>
		public static bool CanComplete(TemplateRegion region)
		{
			if (region == null) return false;
			return region.Type == TemplateRegionType.ScriptBlock
				|| region.Type == TemplateRegionType.ScriptLine
				|| region.Type == TemplateRegionType.Directive
				|| region.Type == TemplateRegionType.Expression;
		}

		/// <summary>
		/// 获取指定位置的补全结果
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="caret">光标位置（文档偏移）</param>
		/// <returns></returns>
		public static TemplateCompletionResult GetCompletions(TemplateDocument document, int caret)
		{
			if (document == null) return TemplateCompletionResult.Empty;
			if (caret < 0 || caret > document.Text.Length) return TemplateCompletionResult.Empty;

			var region = document.FindRegion(caret);
			if (!CanComplete(region)) return TemplateCompletionResult.Empty;

			// 注释中不提供智能提示
			if (TemplateScript.IsInComment(document, region, caret)) return TemplateCompletionResult.Empty;

			string text = document.Text;
			int wordStart = FindWordStart(text, caret, region.ContentStart);
			string prefix = text.Substring(wordStart, caret - wordStart);

			if (region.Type == TemplateRegionType.Directive)
			{
				return CompleteDirective(document, region, wordStart, prefix);
			}

			// 正在输入指令名（例如 @par）
			if (region.Type == TemplateRegionType.ScriptLine && IsDirectiveNamePrefix(document, region, wordStart, prefix))
			{
				return CompleteDirective(document, region, wordStart, prefix);
			}

			string qualifier;
			if (TryFindQualifier(text, wordStart, region.ContentStart, out qualifier))
			{
				var members = GetMemberItems(document, region, caret, qualifier);
				return new TemplateCompletionResult(wordStart, caret - wordStart, members);
			}

			var items = new List<TemplateCompletionEntry>();
			items.AddRange(ToEntries(AScriptSymbols.Keywords));
			items.AddRange(ToEntries(AScriptSymbols.Types));
			items.AddRange(ToEntries(AScriptSymbols.Builtins));
			items.AddRange(GetVariableItems(document, region, caret));
			return new TemplateCompletionResult(wordStart, caret - wordStart, items);
		}

		private static List<TemplateCompletionEntry> ToEntries(IEnumerable<TemplateSymbol> symbols)
		{
			var items = new List<TemplateCompletionEntry>();
			foreach (var symbol in symbols)
			{
				items.Add(new TemplateCompletionEntry(symbol));
			}
			return items;
		}

		#region 指令补全

		private static readonly string[] _directiveNames = new[] { "using", "parameter", "context" };

		/// <summary>
		/// 指令补全时最多返回的条目数
		/// </summary>
		private const int MaxDirectiveItems = 500;

		/// <summary>
		/// 脚本行的内容是否是某个指令名的前缀（例如 @par）
		/// </summary>
		private static bool IsDirectiveNamePrefix(TemplateDocument document, TemplateRegion region, int wordStart, string prefix)
		{
			if (prefix.Length == 0) return false;
			string content = document.GetScriptText(region);
			int offset = wordStart - region.ContentStart;
			string before = offset > 0 ? content.Substring(0, offset) : string.Empty;
			// 必须是脚本行的第一个单词
			if (before.Trim().Length > 0) return false;
			foreach (string name in _directiveNames)
			{
				if (name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// 统计空白分隔的单词数量（末尾的单词不计入）
		/// </summary>
		private static int CountWords(string text)
		{
			int count = 0;
			bool inWord = false;
			for (int i = 0; i < text.Length; i++)
			{
				if (char.IsWhiteSpace(text[i]))
				{
					inWord = false;
					continue;
				}
				if (!inWord)
				{
					inWord = true;
					count++;
				}
			}
			// 末尾的单词不完整（正在输入中），不算作已完成的单词
			return inWord ? count - 1 : count;
		}

		private static string GetFirstToken(string text)
		{
			string trimmed = text.TrimStart();
			int end = 0;
			while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end])) end++;
			return trimmed.Substring(0, end);
		}

		private static TemplateCompletionResult CompleteDirective(TemplateDocument document, TemplateRegion region, int wordStart, string prefix)
		{
			string content = document.GetScriptText(region);
			int offset = wordStart - region.ContentStart;
			string before = offset > 0 ? content.Substring(0, offset) : string.Empty;
			string trimmed = before.TrimStart();

			// 当前处在第几个单词（空白分隔）
			int wordIndex = CountWords(trimmed);

			var items = new List<TemplateCompletionEntry>();

			// 指令名本身
			if (wordIndex == 0)
			{
				items.Add(new TemplateCompletionEntry("using", "using", "@using 引入命名空间", TemplateCompletionKind.Keyword));
				items.Add(new TemplateCompletionEntry("parameter", "parameter", "@parameter 声明模板参数", TemplateCompletionKind.Keyword));
				items.Add(new TemplateCompletionEntry("context", "context", "@context 声明模板上下文对象", TemplateCompletionKind.Keyword));
				return new TemplateCompletionResult(wordStart, prefix.Length, items);
			}

			string directive = GetFirstToken(trimmed);
			if (string.Equals(directive, "using", StringComparison.OrdinalIgnoreCase))
			{
				// using 之后是命名空间
				items.AddRange(Limit(GetNamespaceItems(), prefix, MaxDirectiveItems));
				return new TemplateCompletionResult(wordStart, prefix.Length, items);
			}
			if (string.Equals(directive, "parameter", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(directive, "context", StringComparison.OrdinalIgnoreCase))
			{
				// parameter / context 之后是参数名（字段名），再之后是类型名
				if (wordIndex >= 2)
				{
					items.AddRange(Limit(GetTypeItems(), prefix, MaxDirectiveItems));
					return new TemplateCompletionResult(wordStart, prefix.Length, items);
				}
				return TemplateCompletionResult.Empty;
			}
			return TemplateCompletionResult.Empty;
		}

		/// <summary>
		/// <para>限制补全项的数量</para>
		/// <para>与输入内容匹配的项目排在前面，避免一次返回上千项影响响应速度</para>
		/// </summary>
		private static List<TemplateCompletionEntry> Limit(List<TemplateCompletionEntry> items, string prefix, int max)
		{
			if (items.Count <= max && string.IsNullOrEmpty(prefix)) return items;
			var matched = new List<TemplateCompletionEntry>();
			var others = new List<TemplateCompletionEntry>();
			foreach (var item in items)
			{
				if (!string.IsNullOrEmpty(prefix)
					&& item.DisplayText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				{
					matched.Add(item);
				}
				else
				{
					others.Add(item);
				}
			}
			var result = new List<TemplateCompletionEntry>();
			foreach (var item in matched)
			{
				if (result.Count >= max) break;
				result.Add(item);
			}
			foreach (var item in others)
			{
				if (result.Count >= max) break;
				result.Add(item);
			}
			return result;
		}

		/// <summary>
		/// 命名空间的补全项：当前项目中的命名空间 + 常用的系统命名空间
		/// </summary>
		private static List<TemplateCompletionEntry> GetNamespaceItems()
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (string ns in TemplateProjectInfo.Namespaces)
			{
				if (!seen.Add(ns)) continue;
				items.Add(new TemplateCompletionEntry(ns, ns, "当前项目的命名空间", TemplateCompletionKind.Type));
			}
			foreach (string ns in _namespaces)
			{
				if (!seen.Add(ns)) continue;
				items.Add(new TemplateCompletionEntry(ns, ns, "命名空间", TemplateCompletionKind.Type));
			}
			return items;
		}

		/// <summary>
		/// 类型的补全项：当前项目中的类型 + 内置类型
		/// </summary>
		private static List<TemplateCompletionEntry> GetTypeItems()
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (string name in TemplateProjectInfo.TypeNames)
			{
				if (!seen.Add(name)) continue;
				items.Add(new TemplateCompletionEntry(name, name, "当前项目的类型", TemplateCompletionKind.Type));
			}
			foreach (var symbol in AScriptSymbols.Types)
			{
				if (!seen.Add(symbol.Name)) continue;
				items.Add(new TemplateCompletionEntry(symbol.Name, symbol.Name, symbol.Description, TemplateCompletionKind.Type));
			}
			return items;
		}

		#endregion

		#region 成员补全

		private static List<TemplateCompletionEntry> GetMemberItems(TemplateDocument document, TemplateRegion region, int caret, string qualifier)
		{
			var items = new List<TemplateCompletionEntry>();

			if (string.Equals(qualifier, "output", StringComparison.OrdinalIgnoreCase))
			{
				items.AddRange(ToEntries(AScriptSymbols.OutputMembers));
				return items;
			}

			// 局部变量
			var variables = GetVariables(document, region, caret);
			foreach (var variable in variables)
			{
				if (!string.Equals(variable.Name, qualifier, StringComparison.Ordinal)) continue;
				Type type = ScriptTypeResolver.Resolve(variable.TypeName);
				if (type == null) return items;
				items.AddRange(ToEntries(type));
				return items;
			}

			// 静态成员（DateTime.Now、Math.Max 等）
			Type qualifierType = ScriptTypeResolver.Resolve(qualifier);
			if (qualifierType != null)
			{
				items.AddRange(ToEntries(qualifierType));
			}
			return items;
		}

		private static List<TemplateCompletionEntry> ToEntries(Type type)
		{
			var items = new List<TemplateCompletionEntry>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var member in ScriptTypeResolver.GetMembers(type))
			{
				if (!seen.Add(member.Name)) continue;
				TemplateCompletionKind kind = member.Kind == MemberInfoEntryKind.Method
					? TemplateCompletionKind.Method
					: TemplateCompletionKind.Property;
				items.Add(new TemplateCompletionEntry(member.Name, member.Name, member.Description, kind));
			}
			return items;
		}

		#endregion

		#region 变量补全

		private static List<TemplateCompletionEntry> GetVariableItems(TemplateDocument document, TemplateRegion region, int caret)
		{
			var items = new List<TemplateCompletionEntry>();
			foreach (var variable in GetVariables(document, region, caret))
			{
				items.Add(new TemplateCompletionEntry(variable.Name, variable.Name, variable.DisplayText, TemplateCompletionKind.Variable));
			}
			return items;
		}

		private static List<ScriptVariable> GetVariables(TemplateDocument document, TemplateRegion region, int caret)
		{
			if (region == null) return ScriptVariableScanner.ScanDirectives(document);

			// 当前区域只扫描光标之前的声明，之前的脚本块中声明的变量同样可见
			int caretInRegion = caret - region.ContentStart;
			return ScriptVariableScanner.ScanDocument(document, region, caretInRegion);
		}

		#endregion

		#region 文本扫描

		/// <summary>
		/// 查找光标处标识符的起始位置
		/// </summary>
		private static int FindWordStart(string text, int caret, int limit)
		{
			int i = caret;
			while (i > limit && IsIdentifierChar(text[i - 1]))
			{
				i--;
			}
			return i;
		}

		/// <summary>
		/// 查找补全限定符（例如 output. 中的 output），没有限定符时 qualifier 为 null
		/// </summary>
		private static bool TryFindQualifier(string text, int wordStart, int limit, out string qualifier)
		{
			qualifier = null;
			int i = wordStart - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit) return false;
			if (text[i] != '.') return false;
			i--;
			// 空传播运算符 ?.
			if (i >= limit && text[i] == '?') i--;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			int nameEnd = i + 1;
			while (i >= limit && IsIdentifierChar(text[i])) i--;
			int nameStart = i + 1;
			if (nameEnd <= nameStart) return false;
			qualifier = text.Substring(nameStart, nameEnd - nameStart);
			return true;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}

		#endregion
	}
}
