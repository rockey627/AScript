using AScript.Lang.Go;
using AScript.Lang.JavaScript;
using AScript.Lang.Lua;
using AScript.Lang.Python3;
using AScript.Lang.Sql;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AScript.Test.MSTests
{
	[TestClass]
	public class ScriptLangTest
	{
		[ClassInitialize]
		public static void Init(TestContext context)
		{
			Script.Langs["python3"] = Python3Lang.Instance;
			Script.Langs["sql"] = SqlLang.Instance;
			Script.Langs["lua"] = LuaLang.Instance;
			Script.Langs["go"] = GoLang.Instance;
			Script.Langs["js"] = JavaScriptLang.Instance;
		}

		[ClassCleanup]
		public static void Cleanup()
		{
			Script.Langs.TryRemove("python3");
			Script.Langs.TryRemove("sql");
			Script.Langs.TryRemove("lua");
			Script.Langs.TryRemove("go");
			Script.Langs.TryRemove("js");
		}
		public const string SampleScript = "// ===== AScript 六语言 @lang 示例 =====\n// 每段都是 AScript 语言包真实支持的语法；整篇可直接运行，返回 30。\n// 语言名别名：csharp/cs、python3/python/py、sql/tsql、js/javascript、lua、go/golang。\n\n@lang sql\ndeclare sqlBase int;\nset sqlBase = 20;\n@end\n\n@lang python3\ndef pyadd(a, b):\n    # 这里的 @end 是 Python 注释，不应提前收段\n    return a + b\n@end\n\n@lang js\nfunction jsadd(a, b) {\n    return a + b;\n}\n@end\n\n@lang lua\nfunction luaadd(a, b)\n    return a + b\nend\n@end\n\n@lang go\nfunc goadd(a int, b int) int {\n    return a + b\n}\n@end\n\n@lang csharp\nint csadd(int a, int b) { return a + b; }\n@end\n\n// 行内 #lang：表达式级切换，再切回 AScript\nvar inlineSql = #lang sql 10 #end;\n\n// 嵌套切换：Python 里临时嵌一段 C# 条件表达式\n@lang python3\ndef classify(v):\n    if v > 0:\n        return 1\n    elif @lang csharp v == 0 @end:\n        return 2\n    return 3\n@end\n\nint Add(int a, int b) {\n    return a + b;\n}\n\n// 六段都执行后，用 SQL 段声明的 sqlBase（20）验证跨语言变量可见\nAdd(10, sqlBase)\n";
		
		[TestMethod]
		public async Task Test02Async()
		{
			var script = new Script();
			var result = await script.EvalAsync(SampleScript);
			Console.WriteLine(result.Value);
			Assert.AreEqual(30, result.Value);
		}

		[TestMethod]
		public void Test02()
		{
			var script = new Script();
			var result = script.Eval(SampleScript);
			Console.WriteLine(result);
			Assert.AreEqual(30, result);
		}

		[TestMethod]
		public void Test01_2()
		{
			string s = @"
int n=10;
@lang python3
def sum(a,b):
	return a+b
@end
@lang sql
declare m int;
set m=20;
@end
sum(m, n)";
			var script = new Script();
			script.Options.CompileMode = ECompileMode.All;
			Assert.AreEqual(30, script.Eval(s));
		}

		[TestMethod]
		public void Test01()
		{
			string s = @"
int n=10;
@lang python3
def sum(a,b):
	return a+b
@end
@lang sql
declare m int;
set m=20;
@end
sum(m, n)";
			var script = new Script();
			Assert.AreEqual(30, script.Eval(s));
		}
	}
}
