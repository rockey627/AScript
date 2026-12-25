using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>AScript 脚本语言的关键字、类型和模板内置对象的符号表</para>
	/// <para>关键字和类型与 AScript.Lang.CSharp.CSharpLang 中注册的内容保持一致</para>
	/// </summary>
	public static class AScriptSymbols
	{
		private static readonly List<TemplateSymbol> _keywords = new List<TemplateSymbol>
		{
			// 变量声明
			Symbol("var", null, TemplateCompletionKind.Keyword),
			Symbol("readonly", null, TemplateCompletionKind.Keyword),
			Symbol("const", null, TemplateCompletionKind.Keyword),
			Symbol("static", null, TemplateCompletionKind.Keyword),
			// 流程控制
			Symbol("if", null, TemplateCompletionKind.Keyword),
			Symbol("else", null, TemplateCompletionKind.Keyword),
			Symbol("switch", null, TemplateCompletionKind.Keyword),
			Symbol("case", null, TemplateCompletionKind.Keyword),
			Symbol("default", null, TemplateCompletionKind.Keyword),
			Symbol("for", null, TemplateCompletionKind.Keyword),
			Symbol("foreach", null, TemplateCompletionKind.Keyword),
			Symbol("in", null, TemplateCompletionKind.Keyword),
			Symbol("while", null, TemplateCompletionKind.Keyword),
			Symbol("do", null, TemplateCompletionKind.Keyword),
			Symbol("return", null, TemplateCompletionKind.Keyword),
			Symbol("break", null, TemplateCompletionKind.Keyword),
			Symbol("continue", null, TemplateCompletionKind.Keyword),
			Symbol("throw", null, TemplateCompletionKind.Keyword),
			Symbol("try", null, TemplateCompletionKind.Keyword),
			Symbol("catch", null, TemplateCompletionKind.Keyword),
			Symbol("finally", null, TemplateCompletionKind.Keyword),
			// 字面量
			Symbol("new", null, TemplateCompletionKind.Keyword),
			Symbol("null", null, TemplateCompletionKind.Keyword),
			Symbol("true", null, TemplateCompletionKind.Keyword),
			Symbol("false", null, TemplateCompletionKind.Keyword),
			// 类型转换与运算符
			Symbol("as", null, TemplateCompletionKind.Keyword),
			Symbol("is", null, TemplateCompletionKind.Keyword),
			Symbol("typeof", null, TemplateCompletionKind.Keyword),
			Symbol("await", null, TemplateCompletionKind.Keyword),
			Symbol("from", null, TemplateCompletionKind.Keyword),
			Symbol("this", null, TemplateCompletionKind.Keyword),
			Symbol("base", null, TemplateCompletionKind.Keyword),
			Symbol("void", null, TemplateCompletionKind.Keyword),
			Symbol("object", null, TemplateCompletionKind.Keyword),
			// 脚本语句（using、parameter、context 是脚本关键字）
			Symbol("using", "引入命名空间：using System;", TemplateCompletionKind.Keyword),
			Symbol("parameter", "声明模板参数：parameter name string;", TemplateCompletionKind.Keyword),
			Symbol("context", "声明模板上下文变量：context age int = 18;", TemplateCompletionKind.Keyword),
		};

		/// <summary>
		/// <para>LINQ 查询语法的关键字</para>
		/// <para>与 AScript 的 FromTokenHandler 保持一致：</para>
		/// <para>查询子句有 from、where、join、left、right、select、orderby、group，</para>
		/// <para>子句中还有 on、equals、by、into、ascending、descending、asc、desc。</para>
		/// <para>from 与 in 已经是普通关键字，这里不再重复。</para>
		/// </summary>
		private static readonly List<TemplateSymbol> _linqKeywords = new List<TemplateSymbol>
		{
			Symbol("where", null, TemplateCompletionKind.Keyword),
			Symbol("select", null, TemplateCompletionKind.Keyword),
			Symbol("join", null, TemplateCompletionKind.Keyword),
			Symbol("left", null, TemplateCompletionKind.Keyword),
			Symbol("right", null, TemplateCompletionKind.Keyword),
			Symbol("on", null, TemplateCompletionKind.Keyword),
			Symbol("equals", null, TemplateCompletionKind.Keyword),
			Symbol("into", null, TemplateCompletionKind.Keyword),
			Symbol("group", null, TemplateCompletionKind.Keyword),
			Symbol("by", null, TemplateCompletionKind.Keyword),
			Symbol("orderby", null, TemplateCompletionKind.Keyword),
			Symbol("ascending", null, TemplateCompletionKind.Keyword),
			Symbol("descending", null, TemplateCompletionKind.Keyword),
		};

		private static readonly List<TemplateSymbol> _types = new List<TemplateSymbol>
		{
			Symbol("string", null, TemplateCompletionKind.Type),
			Symbol("bool", null, TemplateCompletionKind.Type),
			Symbol("char", null, TemplateCompletionKind.Type),
			Symbol("byte", null, TemplateCompletionKind.Type),
			Symbol("short", null, TemplateCompletionKind.Type),
			Symbol("int", null, TemplateCompletionKind.Type),
			Symbol("uint", null, TemplateCompletionKind.Type),
			Symbol("long", null, TemplateCompletionKind.Type),
			Symbol("ulong", null, TemplateCompletionKind.Type),
			Symbol("float", null, TemplateCompletionKind.Type),
			Symbol("double", null, TemplateCompletionKind.Type),
			Symbol("decimal", null, TemplateCompletionKind.Type),
			//Symbol("List", null, TemplateCompletionKind.Type),
			//Symbol("HashSet", null, TemplateCompletionKind.Type),
			//Symbol("Dictionary", null, TemplateCompletionKind.Type),
			//Symbol("IList", null, TemplateCompletionKind.Type),
			//Symbol("IDictionary", null, TemplateCompletionKind.Type),
			//Symbol("IEnumerable", null, TemplateCompletionKind.Type),
			//Symbol("Array", null, TemplateCompletionKind.Type),
			//Symbol("DateTime", "System.DateTime", TemplateCompletionKind.Type),
			//Symbol("TimeSpan", "System.TimeSpan", TemplateCompletionKind.Type),
			//Symbol("Task", "异步任务", TemplateCompletionKind.Type),
			//Symbol("Thread", "线程", TemplateCompletionKind.Type),
			//Symbol("Guid", "全局唯一标识符", TemplateCompletionKind.Type),
			//Symbol("Version", "版本号", TemplateCompletionKind.Type),
			//Symbol("Delegate", "委托", TemplateCompletionKind.Type),
			//Symbol("Console", "控制台", TemplateCompletionKind.Type),
			//Symbol("Math", "数学函数", TemplateCompletionKind.Type),
			//Symbol("Convert", "类型转换", TemplateCompletionKind.Type),
			//Symbol("Enumerable", "LINQ 扩展方法", TemplateCompletionKind.Type),
			//Symbol("Exception", "异常基类", TemplateCompletionKind.Type),
			//Symbol("ArgumentException", "参数异常", TemplateCompletionKind.Type),
			//Symbol("ArgumentNullException", "参数为空异常", TemplateCompletionKind.Type),
			//Symbol("FormatException", "格式异常", TemplateCompletionKind.Type),
			//Symbol("InvalidOperationException", "无效操作异常", TemplateCompletionKind.Type),
			//Symbol("ExpandoObject", "动态对象", TemplateCompletionKind.Type),
			//Symbol("EventArgs", "事件参数", TemplateCompletionKind.Type),
		};

		private static readonly List<TemplateSymbol> _builtins = new List<TemplateSymbol>
		{
			Symbol("output", "输出流对象", TemplateCompletionKind.Variable),
			Symbol("model", "模板的模型对象", TemplateCompletionKind.Variable),
			Symbol("load", "加载模板文件并单独渲染：load(路径) 或 load(路径, 模型)", TemplateCompletionKind.Method),
			Symbol("include", "包含模板文件的内容到当前模板中：include(路径)", TemplateCompletionKind.Method),
			//Symbol("await", null, TemplateCompletionKind.Keyword),
		};

		private static readonly List<TemplateSymbol> _outputMembers = new List<TemplateSymbol>
		{
			Symbol("Write", "写出内容：Write(内容)", TemplateCompletionKind.Method),
			Symbol("WriteLine", "写出内容并换行：WriteLine(内容)", TemplateCompletionKind.Method),
			Symbol("WriteAsync", "异步写出内容：WriteAsync(内容)", TemplateCompletionKind.Method),
			Symbol("WriteLineAsync", "异步写出内容并换行：WriteLineAsync(内容)", TemplateCompletionKind.Method),
			Symbol("Flush", "清空缓冲区", TemplateCompletionKind.Method),
		};

		/// <summary>
		/// <para>基本类型（内置类型）关键字</para>
		/// <para>与 C# 一致：int、bool、string 等是关键字，使用关键字颜色（蓝色）</para>
		/// </summary>
		private static readonly HashSet<string> _predefinedTypeSet = new HashSet<string>(StringComparer.Ordinal)
		{
			"bool", "byte", "sbyte", "char", "decimal", "double", "float", "int", "uint", "long", "ulong",
			"short", "ushort", "string", "dynamic", "nint", "nuint",
		};

		private static readonly HashSet<string> _keywordSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// <para>控制流关键字</para>
		/// <para>与 C# 保持一致：控制流关键字使用 "keyword - control" 分类着色</para>
		/// </summary>
		private static readonly HashSet<string> _controlKeywordSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"if", "else", "switch", "case", "default", "for", "foreach", "in", "while", "do",
			"return", "break", "continue", "goto", "throw", "try", "catch", "finally", "when", "yield",
		};

		static AScriptSymbols()
		{
			foreach (var item in _keywords)
			{
				_keywordSet.Add(item.Name);
			}
		}

		/// <summary>
		/// AScript 关键字
		/// </summary>
		public static IReadOnlyList<TemplateSymbol> Keywords
		{
			get { return _keywords; }
		}

		/// <summary>
		/// LINQ 查询语法的关键字
		/// </summary>
		public static IReadOnlyList<TemplateSymbol> LinqKeywords
		{
			get { return _linqKeywords; }
		}

		/// <summary>
		/// AScript 内置类型
		/// </summary>
		public static IReadOnlyList<TemplateSymbol> Types
		{
			get { return _types; }
		}

		/// <summary>
		/// 模板内置对象和函数
		/// </summary>
		public static IReadOnlyList<TemplateSymbol> Builtins
		{
			get { return _builtins; }
		}

		/// <summary>
		/// 输出流（output）的成员
		/// </summary>
		public static IReadOnlyList<TemplateSymbol> OutputMembers
		{
			get { return _outputMembers; }
		}

		/// <summary>
		/// 是否为关键字
		/// </summary>
		/// <param name="word"></param>
		/// <returns></returns>
		public static bool IsKeyword(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			return _keywordSet.Contains(word);
		}

		/// <summary>
		/// <para>是否为基本类型（内置类型）</para>
		/// <para>与 C# 一致：int、bool、string 等是关键字，按关键字着色（蓝色）</para>
		/// </summary>
		/// <param name="word"></param>
		/// <returns></returns>
		public static bool IsPredefinedType(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			return _predefinedTypeSet.Contains(word);
		}

		/// <summary>
		/// 是否为控制流关键字
		/// </summary>
		/// <param name="word"></param>
		/// <returns></returns>
		public static bool IsControlKeyword(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			return _controlKeywordSet.Contains(word);
		}

		/// <summary>
		/// 是否为已知类型
		/// </summary>
		/// <param name="word"></param>
		/// <returns></returns>
		public static bool IsType(string word)
		{
			if (string.IsNullOrEmpty(word)) return false;
			foreach (var symbol in _types)
			{
				if (string.Equals(symbol.Name, word, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static TemplateSymbol Symbol(string name, string description, TemplateCompletionKind kind)
		{
			return new TemplateSymbol(name, description, kind);
		}
	}
}
