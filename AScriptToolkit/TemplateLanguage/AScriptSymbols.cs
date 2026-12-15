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
			Symbol("var", "定义变量，类型由变量的值类型决定", TemplateCompletionKind.Keyword),
			Symbol("readonly", "定义只读变量", TemplateCompletionKind.Keyword),
			Symbol("const", "定义常量", TemplateCompletionKind.Keyword),
			Symbol("static", "静态修饰符", TemplateCompletionKind.Keyword),
			// 流程控制
			Symbol("if", "条件语句", TemplateCompletionKind.Keyword),
			Symbol("else", "条件语句的否则分支", TemplateCompletionKind.Keyword),
			Symbol("switch", "分支语句", TemplateCompletionKind.Keyword),
			Symbol("case", "switch 的分支", TemplateCompletionKind.Keyword),
			Symbol("default", "switch 的默认分支", TemplateCompletionKind.Keyword),
			Symbol("for", "for 循环", TemplateCompletionKind.Keyword),
			Symbol("foreach", "遍历循环", TemplateCompletionKind.Keyword),
			Symbol("in", "foreach 的遍历变量", TemplateCompletionKind.Keyword),
			Symbol("while", "while 循环", TemplateCompletionKind.Keyword),
			Symbol("do", "do...while 循环", TemplateCompletionKind.Keyword),
			Symbol("return", "返回", TemplateCompletionKind.Keyword),
			Symbol("break", "跳出循环或 switch", TemplateCompletionKind.Keyword),
			Symbol("continue", "继续下一次循环", TemplateCompletionKind.Keyword),
			Symbol("throw", "抛出异常", TemplateCompletionKind.Keyword),
			Symbol("try", "异常处理语句", TemplateCompletionKind.Keyword),
			Symbol("catch", "捕获异常", TemplateCompletionKind.Keyword),
			Symbol("finally", "finally 语句块", TemplateCompletionKind.Keyword),
			// 字面量
			Symbol("new", "创建对象实例", TemplateCompletionKind.Keyword),
			Symbol("null", "空值", TemplateCompletionKind.Keyword),
			Symbol("true", "布尔值 true", TemplateCompletionKind.Keyword),
			Symbol("false", "布尔值 false", TemplateCompletionKind.Keyword),
			// 类型转换与运算符
			Symbol("as", "类型转换", TemplateCompletionKind.Keyword),
			Symbol("is", "类型判断", TemplateCompletionKind.Keyword),
			Symbol("typeof", "获取类型", TemplateCompletionKind.Keyword),
			Symbol("await", "等待异步任务完成", TemplateCompletionKind.Keyword),
			Symbol("from", "LINQ 查询表达式", TemplateCompletionKind.Keyword),
			Symbol("this", "当前对象", TemplateCompletionKind.Keyword),
			Symbol("base", "基类", TemplateCompletionKind.Keyword),
			Symbol("void", "无返回值", TemplateCompletionKind.Keyword),
			Symbol("object", "对象类型", TemplateCompletionKind.Keyword),
			// 模板指令
			Symbol("using", "引入命名空间：using System;", TemplateCompletionKind.Keyword),
			Symbol("parameter", "声明模板参数：parameter name string;", TemplateCompletionKind.Keyword),
			Symbol("context", "声明模板上下文对象：context name Type [defaultValue];", TemplateCompletionKind.Keyword),
		};

		private static readonly List<TemplateSymbol> _types = new List<TemplateSymbol>
		{
			Symbol("string", "字符串", TemplateCompletionKind.Type),
			Symbol("bool", "布尔值", TemplateCompletionKind.Type),
			Symbol("char", "字符", TemplateCompletionKind.Type),
			Symbol("byte", "字节", TemplateCompletionKind.Type),
			Symbol("short", "短整数", TemplateCompletionKind.Type),
			Symbol("int", "整数", TemplateCompletionKind.Type),
			Symbol("uint", "无符号整数", TemplateCompletionKind.Type),
			Symbol("long", "长整数", TemplateCompletionKind.Type),
			Symbol("ulong", "无符号长整数", TemplateCompletionKind.Type),
			Symbol("float", "单精度浮点数", TemplateCompletionKind.Type),
			Symbol("double", "双精度浮点数", TemplateCompletionKind.Type),
			Symbol("decimal", "十进制数", TemplateCompletionKind.Type),
			Symbol("List", "列表", TemplateCompletionKind.Type),
			Symbol("HashSet", "哈希集合", TemplateCompletionKind.Type),
			Symbol("Dictionary", "字典", TemplateCompletionKind.Type),
			Symbol("IList", "列表接口", TemplateCompletionKind.Type),
			Symbol("IDictionary", "字典接口", TemplateCompletionKind.Type),
			Symbol("IEnumerable", "可枚举接口", TemplateCompletionKind.Type),
			Symbol("Array", "数组", TemplateCompletionKind.Type),
			Symbol("DateTime", "日期时间", TemplateCompletionKind.Type),
			Symbol("TimeSpan", "时间跨度", TemplateCompletionKind.Type),
			Symbol("Task", "异步任务", TemplateCompletionKind.Type),
			Symbol("Thread", "线程", TemplateCompletionKind.Type),
			Symbol("Guid", "全局唯一标识符", TemplateCompletionKind.Type),
			Symbol("Version", "版本号", TemplateCompletionKind.Type),
			Symbol("Delegate", "委托", TemplateCompletionKind.Type),
			Symbol("Console", "控制台", TemplateCompletionKind.Type),
			Symbol("Math", "数学函数", TemplateCompletionKind.Type),
			Symbol("Convert", "类型转换", TemplateCompletionKind.Type),
			Symbol("Enumerable", "LINQ 扩展方法", TemplateCompletionKind.Type),
			Symbol("Exception", "异常基类", TemplateCompletionKind.Type),
			Symbol("ArgumentException", "参数异常", TemplateCompletionKind.Type),
			Symbol("ArgumentNullException", "参数为空异常", TemplateCompletionKind.Type),
			Symbol("FormatException", "格式异常", TemplateCompletionKind.Type),
			Symbol("InvalidOperationException", "无效操作异常", TemplateCompletionKind.Type),
			Symbol("ExpandoObject", "动态对象", TemplateCompletionKind.Type),
			Symbol("EventArgs", "事件参数", TemplateCompletionKind.Type),
		};

		private static readonly List<TemplateSymbol> _builtins = new List<TemplateSymbol>
		{
			Symbol("output", "输出流对象，写入模板的输出内容", TemplateCompletionKind.Variable),
			Symbol("model", "模板的模型对象", TemplateCompletionKind.Variable),
			Symbol("load", "加载模板文件并单独渲染：load(路径) 或 load(路径, 模型)", TemplateCompletionKind.Method),
			Symbol("include", "包含模板文件的内容到当前模板中：include(路径)", TemplateCompletionKind.Method),
			Symbol("await", "等待异步任务完成", TemplateCompletionKind.Keyword),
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
