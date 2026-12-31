using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 模板悬停提示相关测试
	/// </summary>
	[TestClass]
	public class TemplateHoverTests
	{
		[TestMethod]
		public void 方法参数悬停时提示局部变量()
		{
			string text = "@{ int sum(int a1, int a2) { return a1 + a2; } }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("return a1", StringComparison.Ordinal) + "return ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "方法参数没有悬停提示");
			StringAssert.Contains(hover.Description, "局部变量");
			StringAssert.Contains(hover.Description, "int");
			StringAssert.Contains(hover.Description, "a1");
		}

		[TestMethod]
		public void 方法参数的声明处悬停时提示局部变量()
		{
			string text = "@{ int sum(int a1, int a2) { return a1 + a2; } }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("int a1", StringComparison.Ordinal) + "int ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "方法参数没有悬停提示");
			StringAssert.Contains(hover.Description, "局部变量");
			StringAssert.Contains(hover.Description, "a1");
		}

		[TestMethod]
		public void lambda参数悬停时提示局部变量()
		{
			string text = "@{ var list = new List<int>(); list.ForEach(x => x); }";
			var document = TemplateDocument.Parse(text);
			// 悬停在表达式体中的参数上
			int position = text.IndexOf("x => x", StringComparison.Ordinal) + "x => ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "lambda 参数没有悬停提示");
			StringAssert.Contains(hover.Description, "局部变量");
			StringAssert.Contains(hover.Description, "x");
			StringAssert.Contains(hover.Description, "int");
		}

		[TestMethod]
		public void 扩展方法lambda参数悬停时提示局部变量()
		{
			string text = "@{ var list = new List<int>(); list.Select(x => x); }";
			var document = TemplateDocument.Parse(text);
			// 悬停在表达式体中的参数上
			int position = text.IndexOf("x => x", StringComparison.Ordinal) + "x => ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "lambda 参数没有悬停提示");
			Console.WriteLine(hover.Description);
			StringAssert.Contains(hover.Description, "局部变量");
			StringAssert.Contains(hover.Description, "x");
			StringAssert.Contains(hover.Description, "int");
		}

		[TestMethod]
		public void 扩展方法lambda参数悬停时提示局部变量_Order()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = "@{ var list = new List<Order>(); list.Select(x => x.OrderNo); }";
				var document = TemplateDocument.Parse(text);
				// 悬停在表达式体中参数的属性上
				int position = text.IndexOf("x => x.OrderNo", StringComparison.Ordinal) + "x => x.O".Length;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "lambda 参数的属性没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) string Order.OrderNo");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Linq参数属性悬停时提示_Order()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = "@{ var list = new List<Order>(); var q = from o in list where o.OrderNo==\"\" }";
				var document = TemplateDocument.Parse(text);
				// 悬停在表达式体中参数的属性上
				int position = text.Length - 10;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "linq 参数的属性没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) string Order.OrderNo");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		/// <summary>
		/// <para>准备一个临时的项目：其中有一个 Order 类</para>
		/// <para>项目中的类型在 VS 中来自项目本身，这里用源文件模拟</para>
		/// </summary>
		/// <returns>临时项目的目录</returns>
		private static string CreateSampleProject()
		{
			string directory = Path.Combine(Path.GetTempPath(),
				"AScriptToolkitHoverTest_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(directory);

			File.WriteAllText(Path.Combine(directory, "Sample.csproj"),
				"<Project Sdk=\"Microsoft.NET.Sdk\">"
				+ "<PropertyGroup>"
				+ "<TargetFramework>net472</TargetFramework>"
				+ "</PropertyGroup>"
				+ "</Project>");

			File.WriteAllText(Path.Combine(directory, "Order.cs"),
				"namespace Sample" + Environment.NewLine
				+ "{" + Environment.NewLine
				+ "	public class Order" + Environment.NewLine
				+ "	{" + Environment.NewLine
				+ "		public string OrderNo { get; set; }" + Environment.NewLine
				+ "		public decimal Amount { get; set; }" + Environment.NewLine
				+ "		public int ProductCount { get; set; }" + Environment.NewLine
				+ "	}" + Environment.NewLine
				+ "}" + Environment.NewLine);

			// 模板文件属于该项目
			TemplateProjectInfo.SetDocumentPath(Path.Combine(directory, "sample.a3"));
			return directory;
		}

		[TestMethod]
		public void 方法参数的成员悬停时提示成员信息()
		{
			// 方法参数的成员（例如 a1.Length）按参数的类型查找
			string text = "@{ int sum(string a1) { return a1.Length; } }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("a1.Length", StringComparison.Ordinal) + "a1.".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "方法参数的成员没有悬停提示");
			StringAssert.Contains(hover.Description, "(属性)");
			StringAssert.Contains(hover.Description, "Length");
		}

		[TestMethod]
		public void 作用域之外的同名参数不按参数提示()
		{
			// 方法体之外的 a1 是另一个局部变量（int），不是方法参数（string）
			string text = "@{ int sum(string a1) { return a1.Length; } var a1 = 2; }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("var a1", StringComparison.Ordinal) + "var ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "局部变量没有悬停提示");
			StringAssert.Contains(hover.Description, "局部变量");
			Assert.IsFalse(hover.Description.Contains("string"), "作用域之外的变量按方法参数提示：" + hover.Description);
		}

		[TestMethod]
		public void Test07_using_1()
		{
			string text = "@using System.Text;";
			var document = TemplateDocument.Parse(text);
			// 悬停在表达式体中的参数上
			int position = text.Length - 3;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "Text没有悬停提示");
			Console.WriteLine(hover.Description);
			StringAssert.Contains(hover.Description, "(命名空间) System.Text");
		}

		[TestMethod]
		public void Test07_using_2()
		{
			string text = "@using System.Linq.Expressions;";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 3;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "Expressions没有悬停提示");
			Console.WriteLine(hover.Description);
			StringAssert.Contains(hover.Description, "(命名空间) System.Linq.Expressions");
		}

		[TestMethod]
		public void Test08_context_1()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = "@context list3 List<Order>;";
				var document = TemplateDocument.Parse(text);
				int position = text.Length - 4;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "Order没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(类型) Sample.Order");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test09_Console()
		{
			string text = "@Console";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 3;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			StringAssert.Contains(hover.Description, "(类型) System.Console");
		}

		[TestMethod]
		public void Test10_Anonymous()
		{
			string text = "@{ var a = new { Age = 18 }; a.Age }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 3;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			StringAssert.Contains(hover.Description, "(属性) int");
			StringAssert.Contains(hover.Description, "Age");
		}

		[TestMethod]
		public void Test11()
		{
			string text = "@{ var a = new { Age = 18 }; var age = a.Age; }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 12;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			Assert.AreEqual(hover.Description, "(局部变量) int age");
		}

		[TestMethod]
		public void Test11_1()
		{
			string text = "@{ var a = new { Name = 'Tom' }; var name = a.Name; }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 14;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			Assert.AreEqual(hover.Description, "(局部变量) string name");
		}

		[TestMethod]
		public void Test11_2()
		{
			string text = "@{ var a = DateTime.Now; var year = a.Year; }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 14;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			Assert.AreEqual(hover.Description, "(局部变量) int year");
		}

		[TestMethod]
		public void Test11_3()
		{
			string text = "@{ int mul(int b1, int b2) => b1*b2;; var result = mul(1,2); }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 16;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			Assert.AreEqual(hover.Description, "(局部变量) int result");
		}

		[TestMethod]
		public void Test12_string()
		{
			string text = "@{ var length = \"abc\".Length; }";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.Length - 5;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual(hover.Description, "(属性) int string.Length");
			}

			{
				int position = 10;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual(hover.Description, "(局部变量) int length");
			}
		}

		[TestMethod]
		public void Test12_string2()
		{
			string text = "@{ var length = 'abc'.Length; }";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.Length - 5;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual(hover.Description, "(属性) int string.Length");
			}

			{
				int position = 10;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual(hover.Description, "(局部变量) int length");
			}
		}

		[TestMethod]
		public void Test12_string3()
		{
			{
				string text = "@'\"abc\".Length'";
				var document = TemplateDocument.Parse(text);

				int position = text.Length - 3;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNull(hover, "不应该有悬停提示");
			}

			{
				string text = "@\"\\\"abc\\\".Length\"";
				var document = TemplateDocument.Parse(text);

				int position = text.Length - 3;
				var hover = TemplateHover.GetHover(document, position);

				// 整个脚本行就是一个字符串字面量，光标在字符串内部，不提供提示
				Assert.IsNull(hover, "不应该有悬停提示");
			}

			{
				string text = "@'\\'abc\\'.Length'";
				var document = TemplateDocument.Parse(text);

				int position = text.Length - 3;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNull(hover, "不应该有悬停提示");
			}

			{
				string text = "@'10.ToString()'";
				var document = TemplateDocument.Parse(text);

				int position = text.Length - 5;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNull(hover, "不应该有悬停提示");
			}

			{
				string text = "@\"10.ToString()\"";
				var document = TemplateDocument.Parse(text);

				int position = text.Length - 5;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNull(hover, "不应该有悬停提示");
			}
		}

		[TestMethod]
		public void Test13_string()
		{
			string text = "@{var abc=10;'abc'}";
			var document = TemplateDocument.Parse(text);

			int position = text.Length - 3;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNull(hover, "不应该有悬停提示");
		}

		[TestMethod]
		public void Test14_linq()
		{
			string text = @"
@{
var list = new List<int>();
var query = from a in list select a;
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(局部变量) IEnumerable<int> query", hover.Description);
		}

		[TestMethod]
		public void Test14_linq2()
		{
			string text = @"
@{
var list = new List<int>();
var query = from a in list 
	select a;
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(局部变量) IEnumerable<int> query", hover.Description);
		}

		[TestMethod]
		public void Test15_linq()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var p = new { Age2 = 5, Name = """" };
var age = p.Age2;
var list = new List<int>();
var query = from a in list select new { Age = a, Name="""" };
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("query") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> query");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.IndexOf("Age = a") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}
		}

		[TestMethod]
		public void Test15_linq2()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var p = new { Age2 = 5, Name = """" };
var age = p.Age2;
var list = new List<int>();
var query = from a in list 
	select new { Age = a, Name="""" };
}";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> query");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
		}

		[TestMethod]
		public void Test16_linq()
		{
			// 有 where 子句时，元素类型仍然是 select 之后的类型
			string text = @"
@{
var list = new List<int>();
var query = from a in list where a > 0 select a;
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(局部变量) IEnumerable<int> query", hover.Description);
		}

		[TestMethod]
		public void Test16_linq2()
		{
			// 有 where 子句时，元素类型仍然是 select 之后的类型
			string text = @"
@{
var list = new List<int>();
var query = from a in list 
	where a > 0 
	select a;
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(局部变量) IEnumerable<int> query", hover.Description);
		}

		[TestMethod]
		public void Test17_linq_ToList()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query = from a in list select new { Age = a, Name="""" };
var result = query.ToList(); }";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.Length - 7;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "ToList没有悬停提示");
				StringAssert.Contains(hover.Description, "(扩展方法) List<'a> IEnumerable<'a>.ToList()");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.IndexOf("result") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				StringAssert.Contains(hover.Description, "(局部变量) List<'a> result");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}
		}

		[TestMethod]
		public void Test18_select()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query1 = list.Select(a=> new { Age = a, Name="""" });
var result = query1.Select(a=>new {Height=a.Age});
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("query1") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "query1没有悬停提示");
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> query1");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.IndexOf("result") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "result没有悬停提示");
				// Select 的返回类型是 IEnumerable（不是 List）
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> result");
				StringAssert.Contains(hover.Description, "'a 是 new { int Height }");
			}

			{
				int position = text.IndexOf("Select") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "第1个Select没有悬停提示");
				StringAssert.Contains(hover.Description, "(扩展方法) IEnumerable<'a> IEnumerable<int>.Select(Func<int, 'a> selector)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.LastIndexOf("Select") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "第2个Select没有悬停提示");
				StringAssert.Contains(hover.Description, "(扩展方法) IEnumerable<'b> IEnumerable<'a>.Select(Func<'a, 'b> selector)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
				StringAssert.Contains(hover.Description, "'b 是 new { int Height }");
			}
		}

		[TestMethod]
		public void Test19_linq1()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query1 = list.Select(a=> new { Age = a, Name="""" });
var result = query1.Select(item=>new {Height=item.Age});
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("item") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "item没有悬停提示");
				// Select 的返回类型是 IEnumerable（不是 List）
				StringAssert.Contains(hover.Description, "(局部变量) 'a item");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.IndexOf("Height") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "Height没有悬停提示");
				// Select 的返回类型是 IEnumerable（不是 List）
				StringAssert.Contains(hover.Description, "(属性) int 'a.Height");
				StringAssert.Contains(hover.Description, "'a 是 new { int Height }");
			}
		}

		[TestMethod]
		public void Test19_linq2()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query1 = list.Select(a=> new { Age = a, Name="""" });
var result = from item in query1 select new { Height = item.Age };
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("item") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "item没有悬停提示");
				Console.WriteLine(hover.Description);
				// Select 的返回类型是 IEnumerable（不是 List）
				StringAssert.Contains(hover.Description, "(范围变量) 'a item");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.IndexOf("Height") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "Height没有悬停提示");
				// Select 的返回类型是 IEnumerable（不是 List）
				StringAssert.Contains(hover.Description, "(属性) int 'a.Height");
				StringAssert.Contains(hover.Description, "'a 是 new { int Height }");
			}
		}

		[TestMethod]
		public void Test19_linq3()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query1 = list.Select(a=> new { Age = a, Name="""" });
var result = query1.Where(item=>item.Age>0);
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("item.Age") + 6;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "item.Age没有悬停提示");
			Console.WriteLine(hover.Description);
			// Select 的返回类型是 IEnumerable（不是 List）
			StringAssert.Contains(hover.Description, "(属性) int 'a.Age");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
		}

		[TestMethod]
		public void Test20_Order_Select()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = @"@{ 
var list = new List<Order>();
var r3 = list.Select(a=>new {a.Amount,a.OrderNo});
}";
				var document = TemplateDocument.Parse(text);

				{
					int position = text.IndexOf("Select") + 2;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "Select没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(扩展方法) IEnumerable<'a> IEnumerable<Order>.Select(Func<Order, 'a> selector)");
					StringAssert.Contains(hover.Description, "'a 是 new { decimal Amount, string OrderNo }");
				}

				{
					int position = text.IndexOf("r3") + 1;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "r3没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> r3");
					StringAssert.Contains(hover.Description, "'a 是 new { decimal Amount, string OrderNo }");
				}
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test20_Order_Select2()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = @"@{ 
var list = new List<Order>();
var q2 = from a1 in list
		from b in list
		where a1.OrderNo == b.OrderNo
		select new { a1.OrderNo, b.Amount };
}";
				var document = TemplateDocument.Parse(text);

				{
					int position = text.IndexOf("q2") + 1;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "q2没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q2");
					StringAssert.Contains(hover.Description, "'a 是 new { string OrderNo, decimal Amount }");
				}
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test20_Order_Select3()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = @"@{ 
var list = new List<Order>();
var values = new List<int>();
var q2 = from a1 in list
		from b in list
		left join c in values on 1 equals c
		where a1.OrderNo == b.OrderNo
		select new { a1.OrderNo, b.Amount, c };
}";
				var document = TemplateDocument.Parse(text);

				{
					int position = text.IndexOf("q2") + 1;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "q2没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q2");
					StringAssert.Contains(hover.Description, "'a 是 new { string OrderNo, decimal Amount, int c }");
				}
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test21_Queryable()
		{
			// 有 where 子句时，元素类型仍然是 select 之后的类型
			string text = @"
@{
var list = new List<int>();
var query = from a in list.AsQueryable
	where a > 0 
	select a;
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			Assert.AreEqual("(局部变量) IQueryable<int> query", hover.Description);
		}

		[TestMethod]
		public void Test22_Queryable()
		{
			// 有 where 子句时，元素类型仍然是 select 之后的类型
			string text = @"
@{
var list = new List<int>();
var query = list.AsQueryable.Where(a=>a>0);
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("query") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Console.WriteLine(hover.Description);
			Assert.AreEqual("(局部变量) IQueryable<int> query", hover.Description);
		}

		[TestMethod]
		public void Test23_linq()
		{
			string text = @"
@{
var list = new List<int>();
var q1 = from a in list select new { Age = a };
var q2 = from a in list select new { Age2 = a };
var q3 = from a in list select new { Age3 = a };
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("q1") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q1");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
			}

			{
				int position = text.IndexOf("q2") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q3") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q3");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age3 }");
			}
		}

		[TestMethod]
		public void Test23_linq2()
		{
			string text = @"
@{
var list = new List<int>();
var q1 = from a in list select new { Age = a };
var q2 = from a in q1 select new { Age2 = a.Age };
var q3 = from a in q2 select new { Age3 = a.Age2 };
var q4 = q2.Where(a=>a.Age2>0);
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("q1") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q1");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
			}

			{
				int position = text.IndexOf("q2") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("in q2") + 5;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "in q2没有补全提示");
				Assert.AreEqual("q2", result.Items[0].DisplayText);
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("a.Age2");
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(范围变量) 'a a");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("a.Age2") + 4;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q3") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q3");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age3 }");
			}

			{
				int position = text.IndexOf("Where") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(扩展方法) IEnumerable<'a> IEnumerable<'a>.Where(Func<'a, bool> predicate)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q4") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q4");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}
		}

		[TestMethod]
		public void Test23_linq3()
		{
			string text = @"
@context user = new { Name = ""John"" };
@{
var list = new List<int>();
var q1 = from a in list select new { Age = a };
var q2 = from a in q1 select new { Age2 = a.Age };
var q3 = from a in q2 select new { Age3 = a.Age2 };
var q4 = q2.Where(a=>a.Age2>0);
foreach(var a in q4){ 
	var age = a.
}
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("q1") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q1");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
			}

			{
				int position = text.IndexOf("q2") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("in q2") + 5;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "in q2没有补全提示");
				Assert.AreEqual("q2", result.Items[0].DisplayText);
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("a.Age2");
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(范围变量) 'a a");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("a.Age2") + 4;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q3") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q3");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age3 }");
			}

			{
				int position = text.IndexOf("Where") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(扩展方法) IEnumerable<'a> IEnumerable<'a>.Where(Func<'a, bool> predicate)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("Where") + 5;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "Where没有补全提示");
				Assert.AreEqual("Where", result.Items[0].DisplayText);
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "IEnumerable<'a> IEnumerable<'a>.Where(Func<'a, bool> predicate)");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q4") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q4");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("var a") + 5;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) 'a a");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("var age = a.") + 12;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "a.没有补全提示");
				Assert.IsFalse(HasItem(result, "Name"), "不应该有Name补全项");
				Assert.IsTrue(HasItem(result, "Age2"), "没有Age2补全项");
				Assert.IsTrue(HasItem(result, "ToString"), "没有ToString补全项");
			}

		}

		[TestMethod]
		public void Test23_linq4()
		{
			string text = @"
@context user = new { Name = ""John"" };
@{
var list = new List<int>();
var q1 = from a in list select new { Age = a };
var q2 = from a in q1 select new { Age2 = a.Age };
var q3 = from a in q2 select new { Age3 = a.Age2 };
var q4 = q2.Where(a=>a.Age2>0);
foreach(var a in q4){ 
	var age = a.Age2;
}
foreach(var a in q3){ 
	var ag2 = a.Age3;
	foreach(var b in q2) {
		var ag3 = a.Age3 + b.Age2;
	}
}
a}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("q1") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q1");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
			}

			{
				int position = text.IndexOf("q2") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("in q2") + 5;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "in q2没有补全提示");
				Assert.AreEqual("q2", result.Items[0].DisplayText);
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) IEnumerable<'a> q2");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("a.Age2");
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(范围变量) 'a a");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("a.Age2") + 4;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q3") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q3");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age3 }");
			}

			{
				int position = text.IndexOf("Where") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(扩展方法) IEnumerable<'a> IEnumerable<'a>.Where(Func<'a, bool> predicate)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("Where") + 5;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "Where没有补全提示");
				Assert.AreEqual("Where", result.Items[0].DisplayText);
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "IEnumerable<'a> IEnumerable<'a>.Where(Func<'a, bool> predicate)");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("q4") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> q4");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("var a in q4") + 5;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(局部变量) 'a a");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int caret = text.IndexOf("var age = a") + 11;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "a没有补全提示");
				Assert.AreEqual("a", result.Items[0].DisplayText);
				Assert.IsFalse(HasItem(result, "Name"), "不应该有Name补全项");
				Assert.IsFalse(HasItem(result, "Age2"), "不应该有Age2补全项");
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) 'a a");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("var age = a") + 6;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual("(局部变量) int age", hover.Description);
			}

			{
				int caret = text.IndexOf("var ag2 = a") + 11;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "a没有补全提示");
				Assert.AreEqual("a", result.Items[0].DisplayText);
				Assert.IsFalse(HasItem(result, "Name"), "不应该有Name补全项");
				Assert.IsFalse(HasItem(result, "Age2"), "不应该有Age2补全项");
				Assert.IsFalse(HasItem(result, "Age3"), "不应该有Age2补全项");
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) 'a a");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age3 }");
			}

			{
				int position = text.IndexOf("var ag2 = a") + 6;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual("(局部变量) int ag2", hover.Description);
			}

			{
				int position = text.IndexOf("var ag3 = a.Age3 + b.Age2") + 14;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "a.Age3没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age3");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age3 }");
			}

			{
				int position = text.IndexOf("var ag3 = a.Age3 + b.Age2") + 23;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "b.Age2没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age2");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
			}

			{
				int position = text.IndexOf("var ag3 = a.Age3 + b.Age2") + 6;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "ag3没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual("(局部变量) int ag3", hover.Description);
			}

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "a没有补全提示");
				Assert.IsFalse(HasItem(result, "a"), "不应该有a补全项");
			}

		}

		[TestMethod]
		public void Test24_context()
		{
			string text = @"
@context user = new { Name = ""John"" };
@{var name = user.Name}
@user.";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("user") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(字段) 'a user");
				StringAssert.Contains(hover.Description, "'a 是 new { string Name }");
			}

			{
				int position = text.IndexOf("user.Name") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(字段) 'a user");
				StringAssert.Contains(hover.Description, "'a 是 new { string Name }");
			}

			{
				int position = text.IndexOf("user.Name") + 7;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				StringAssert.Contains(hover.Description, "(属性) string 'a.Name");
				StringAssert.Contains(hover.Description, "'a 是 new { string Name }");
			}

			{
				int position = text.IndexOf("var name") + 6;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "没有悬停提示");
				Console.WriteLine(hover.Description);
				Assert.AreEqual("(局部变量) string name", hover.Description);
			}

			{
				int caret = text.Length;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "user.没有补全提示");
				Assert.IsTrue(HasItem(result, "Name"), "补全列表中没有 Name");
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
			}
		}

		[TestMethod]
		public void Test25_linq()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
	var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
	var r4 = list2.AsQueryable().Where(a=>a.Amount>5 && a.OrderNo=="""");
	var values = new List<int>();
	var q2 = from a in list2
		from b in list2.AsQueryable()
		left join c in values on b.ProductCount equals c
		where a.OrderNo == b.OrderNo && a.ProductCount > 3
		select new { a.OrderNo, b.Amount, c };

	var q3 = from a in q2 select new { X = a.Amount };
	
	foreach(var a in q3){
		var age = a.;
	}
}";
				var document = TemplateDocument.Parse(text);

				{
					int caret = text.IndexOf("var age = a.") + 12;
					var result = TemplateCompletionEngine.GetCompletions(document, caret);
					Assert.IsTrue(result.Items.Count > 0, "a.没有补全提示");
					Assert.IsFalse(HasItem(result, "Amount"), "不应该有Amount补全项");
					Assert.IsFalse(HasItem(result, "OrderNo"), "不应该有OrderNo补全项");
					Assert.IsTrue(HasItem(result, "X"), "没有X补全项");
					Assert.IsTrue(HasItem(result, "ToString"), "没有ToString补全项");
				}

			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test25_linq2()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
	//var b = new JsonDocument();
	var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
	var r4 = list2.AsQueryable().Where(a=>a.Amount>5 && a.OrderNo=="""");
	var values = new List<int>();
	var q2 = from a in list2
		from b in list2.AsQueryable()
		left join c in values on b.ProductCount equals c
		where a.OrderNo == b.OrderNo && a.ProductCount > 3
		select new { a.OrderNo, b.Amount, c };

	var q3 = from a in q2 select new { X = a.Amount };
	
	foreach(var a in q3){
		var age = a.X;
		foreach(var b in q2){
			var x = a.X + b.Amount;
		}
	}
}";
				var document = TemplateDocument.Parse(text);

				{
					int position = text.IndexOf("var x = a.X + b.Amount") + 11;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "a.X没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(属性) decimal 'a.X");
					StringAssert.Contains(hover.Description, "'a 是 new { decimal X }");
				}

				{
					int position = text.IndexOf("var x = a.X + b.Amount") + 15;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "b没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(局部变量) 'a b");
					StringAssert.Contains(hover.Description, "'a 是 new { string OrderNo, decimal Amount, int c }");
				}

				{
					int position = text.IndexOf("var x = a.X + b.Amount") + 18;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "b.Amount没有悬停提示");
					Console.WriteLine(hover.Description);
					StringAssert.Contains(hover.Description, "(属性) decimal 'a.Amount");
					StringAssert.Contains(hover.Description, "'a 是 new { string OrderNo, decimal Amount, int c }");
				}

				{
					int position = text.IndexOf("var x = a.X + b.Amount") + 5;
					var hover = TemplateHover.GetHover(document, position);

					Assert.IsNotNull(hover, "x没有悬停提示");
					Console.WriteLine(hover.Description);
					Assert.AreEqual("(局部变量) decimal x", hover.Description);
				}


			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test26_scope()
		{
			string text = @"@{
	{
		var x = 10;
	}
x}";

			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void Test26_scope2()
		{
			string text = @"@{
	for(var x=0;x<10;x++){}
x}";

			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void Test26_scope3()
		{
			string text = @"@{
	var values = new List<int>();
	foreach(var a in values) {
		var x = a;
	}
x}";

			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void Test26_scope4()
		{
			string text = @"@{
	for(var i=0;i<10;i++){var x=i;}
x}";

			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void Test26_scope5()
		{
			string text = @"@{
	while(true){var x=10;}
x}";

			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void Test26_scope6()
		{
			string text = @"@{
	if(true){var x=10;}
x}";
			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void Test26_scope7()
		{
			string text = @"@{
	if(true) {var y=10;}
	else {var x = 10;
var a=20;}
x}";
			var document = TemplateDocument.Parse(text);

			{
				int caret = text.Length - 1;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count > 0, "x没有补全提示");
				Assert.IsFalse(HasItem(result, "x"), "不应该有x补全项");
			}

		}

		[TestMethod]
		public void 多个from子句的查询结果类型是范围变量的类型_Order()
		{
			// 查询有多个 from 子句时，select 之后的范围变量决定元素类型
			string directory = CreateSampleProject();
			try
			{
				string text = "@{ var list = new List<Order>(); var q = from a1 in list from b in list select b; }";
				var document = TemplateDocument.Parse(text);
				int position = text.IndexOf("var q") + "var ".Length;

				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "q没有悬停提示");
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<Order> q");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void 匿名类型属性定义悬停时提示属性的类型_Order()
		{
			// 成员访问的写法（new { a.Amount }）：属性的类型按成员的类型推断
			string directory = CreateSampleProject();
			try
			{
				string text = "@{ var list = new List<Order>(); var r3 = list.Select(a=>new {a.Amount,a.OrderNo}); }";
				var document = TemplateDocument.Parse(text);
				int position = text.IndexOf("Amount") + 2;

				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "Amount没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) decimal 'a.Amount");
				StringAssert.Contains(hover.Description, "'a 是 new { decimal Amount, string OrderNo }");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void 泛型方法按实参推断普通类型()
		{
			// Select 的类型参数按实参推断（lambda 的返回值是 int）
			string text = "@{ var list = new List<int>(); var result = list.Select(a=> a); }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("result") + 2;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "result没有悬停提示");
			StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<int> result");
		}

		[TestMethod]
		public void 匿名类型属性的类型是范围变量()
		{
			// 属性的值是查询的范围变量时，类型是范围变量的类型
			string text = "@{ var list = new List<int>(); var q = from a in list where a > 0 select new { Age = a }; }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("Age = a") + 2;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "Age没有悬停提示");
			StringAssert.Contains(hover.Description, "(属性) int 'a.Age");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
		}

		[TestMethod]
		public void 匿名类型属性的类型是范围变量的成员_Order()
		{
			// Order 是项目自身的类型：属性的值是范围变量的成员时，类型按成员的类型推断
			string directory = CreateSampleProject();
			try
			{
				string text = "@{ var list = new List<Order>(); var q = from o in list select new { No = o.OrderNo }; }";
				var document = TemplateDocument.Parse(text);
				int position = text.IndexOf("No = o") + 2;

				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "No没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) string 'a.No");
				StringAssert.Contains(hover.Description, "'a 是 new { string No }");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void 数据源是查询时属性的类型按数据源的匿名类型推断()
		{
			// q2 的数据源是 q1（元素是匿名类型），
			// 属性 Age2 的值是范围变量的成员 a.Age，类型按 q1 的匿名类型推断；
			// 前面还有一个匿名类型不同的查询，按类型名查找会拿到它的匿名类型
			string text = "@{ var list = new List<int>(); var q0 = from a in list select new { Other = a }; var q1 = from a in list select new { Age = a }; var q2 = from a in q1 select new { Age2 = a.Age }; }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("Age2 = a") + 2;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "Age2没有悬停提示");
			StringAssert.Contains(hover.Description, "(属性) int 'a.Age2");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age2 }");
		}

		[TestMethod]
		public void 扩展方法匹配时优先匹配当前类型()
		{
			// IQueryable<int> 上既有 Enumerable.Where 也有 Queryable.Where，
			// 当前类型（IQueryable）上的那个优先
			string text = @"
@{
var list = new List<int>();
var query = list.AsQueryable.Where(a=>a>0);
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("Where") + 1;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "Where没有悬停提示");
			Assert.AreEqual("(扩展方法) IQueryable<int> IQueryable<int>.Where(Expression<Func<int, bool>> predicate)",
				hover.Description);
		}

		[TestMethod]
		public void 查询的数据源是可查询对象时结果也是可查询对象()
		{
			// 数据源是 IQueryable<int> 时，查询的结果也是 IQueryable<int>
			string text = @"
@{
var list = new List<int>();
var queryable = list.AsQueryable();
var query = from a in queryable select a;
}";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("var query = from") + "var q".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "query没有悬停提示");
			Assert.AreEqual("(局部变量) IQueryable<int> query", hover.Description);
		}

	}
}
