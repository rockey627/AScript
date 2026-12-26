using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>匿名对象（new { ... }）的属性补全与属性提示</para>
	/// <para>匿名对象的属性名是用户自己指定的，只能从脚本中分析出来</para>
	/// </summary>
	[TestClass]
	public class TemplateAnonymousTypeTests
	{
		[TestMethod]
		public void 匿名对象的属性可以补全()
		{
			string text = "@{ var a = new { Age = 18, Name = \"x\" }; a. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("a.", text.IndexOf("}")) + 2;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "Age"), "补全列表中没有 Age");
			Assert.IsTrue(HasItem(result, "Name"), "补全列表中没有 Name");
			Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
			Assert.IsTrue(HasItem(result, "GetHashCode"), "补全列表中没有 GetHashCode");
		}

		[TestMethod]
		public void 匿名对象的属性按输入的内容补全()
		{
			string text = "@{ var a = new { Age = 18, Name = \"x\" }; a.Ag }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("a.Ag") + "a.Ag".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			// 与其它成员补全一样：给出全部成员，由编辑器按输入的内容过滤
			Assert.IsTrue(HasItem(result, "Age"), "补全列表中没有 Age");
			Assert.IsTrue(result.HasMatches, "没有匹配输入内容的补全项");
		}

		[TestMethod]
		public void 匿名对象的属性的说明中带类型()
		{
			string text = "@{ var a = new { Age = 18 }; a.A }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("a.A") + "a.A".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			StringAssert.Contains(GetDescription(result, "Age"), "属性 int Age");
		}

		[TestMethod]
		public void 匿名对象的属性有悬停提示()
		{
			string text = "@{ var a = new { Age = 18 }; a.Age }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("Age", text.IndexOf("a.")) + 1;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "匿名对象的属性没有悬停提示");
			StringAssert.Contains(hover.Description, "(属性) int 'a.Age");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
		}

		[TestMethod]
		public void 匿名对象的属性有悬停提示2()
		{
			string text = "@{ var a = new { Age = 18 }; }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("Age") + 1;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "匿名对象的属性没有悬停提示");
			StringAssert.Contains(hover.Description, "(属性) int 'a.Age");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
		}

		[TestMethod]
		public void 匿名对象的属性有悬停提示3()
		{
			string text = "@{ var name='hello'; var a = new { Age = 18, name }; }";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("Age") + 1;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "匿名对象的属性没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) int 'a.Age");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string name }");
			}

			{
				int position = text.IndexOf(", name") + 4;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "name没有悬停提示");
				StringAssert.Contains(hover.Description, "(属性) string 'a.name");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string name }");
			}
		}

		[TestMethod]
		public void 匿名对象的变量有悬停提示()
		{
			string text = "@{ var p = new { Age = 18 }; p.Age }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("p =");
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "匿名对象的变量没有悬停提示");
			StringAssert.Contains(hover.Description, "(局部变量) 'a p");
			StringAssert.Contains(hover.Description, "'a 是 new { int Age }");
		}

		[TestMethod]
		public void 匿名对象的属性的类型按值的写法推断()
		{
			string script = "var a = new { Age = 18, Price = 1.5, Name = \"x\", Ok = true };";
			var declarations = TemplateAnonymousType.Scan(script, script.Length);

			Assert.AreEqual(1, declarations.Count);
			Assert.AreEqual("a", declarations[0].VariableName);
			Assert.AreEqual(4, declarations[0].Properties.Count);
			Assert.AreEqual("int", declarations[0].Find("Age").TypeName);
			Assert.AreEqual("double", declarations[0].Find("Price").TypeName);
			Assert.AreEqual("string", declarations[0].Find("Name").TypeName);
			Assert.AreEqual("bool", declarations[0].Find("Ok").TypeName);
		}

		[TestMethod]
		public void 匿名对象中单引号字面量的类型是字符串()
		{
			// 单引号与双引号一样表示字符串（AScript 中没有字符字面量）
			string script = "var a = new { Name = 'Tom' };";
			var declarations = TemplateAnonymousType.Scan(script, script.Length);

			Assert.AreEqual(1, declarations.Count);
			Assert.AreEqual("string", declarations[0].Find("Name").TypeName);
		}

		[TestMethod]
		public void 方法调用中的匿名对象不是变量声明()
		{
			string script = "var a = Foo(new { Age = 18 });";
			var declarations = TemplateAnonymousType.Scan(script, script.Length);

			Assert.AreEqual(0, declarations.Count);
		}

		[TestMethod]
		public void 只扫描光标之前的声明()
		{
			string script = "var a = new { Age = 18 }; a.Age";
			// 只看到脚本的前一部分时，还没有这个匿名对象的声明
			Assert.AreEqual(0, TemplateAnonymousType.Scan(script, 10).Count);
			Assert.AreEqual(1, TemplateAnonymousType.Scan(script, script.Length).Count);
		}

		[TestMethod]
		public void 成员访问形式的匿名属性名取最后一段()
		{
			// new { o.OrderNo }：属性名是 OrderNo（不是 o.OrderNo）
			string script = "var t = new { o.OrderNo, Amount = 1 };";
			var declarations = TemplateAnonymousType.Scan(script, script.Length);

			Assert.AreEqual(1, declarations.Count);
			Assert.AreEqual("t", declarations[0].VariableName);
			Assert.AreEqual(2, declarations[0].Properties.Count);
			Assert.AreEqual("OrderNo", declarations[0].Properties[0].Name);
			Assert.AreEqual("Amount", declarations[0].Properties[1].Name);
			Assert.AreEqual("int", declarations[0].Properties[1].TypeName);
			Assert.IsNotNull(declarations[0].Find("OrderNo"));
		}

		[TestMethod]
		public void 成员访问形式的匿名属性按表达式的类型推断()
		{
			// var s = "x"; var t = new { s.Length };
			// Length 的类型是 int
			string script = "var s = \"x\"; var t = new { s.Length };";
			var document = TemplateDocument.Parse("@{" + script + "}");
			var region = document.FindRegion(3);
			var variables = ScriptVariableScanner.ScanDocument(document, region, region.ContentLength);

			var declaration = TemplateAnonymousType.Find(script, script.Length, "t");
			Assert.IsNotNull(declaration);

			string typeName = TemplateAnonymousType.GetPropertyTypeName(document, region, variables,
				declaration.Find("Length"));
			Assert.AreEqual("int", typeName);
		}

		[TestMethod]
		public void 项目自身的类型作为匿名属性时补全与提示都有类型()
		{
			// Order 是项目自身的类型：成员信息来自项目的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = "@{ var o = new Order{Amount=1}; var t = new { o.OrderNo }; t.Order }";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length - 2;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "OrderNo"), "补全列表中没有 OrderNo");
				StringAssert.Contains(GetDescription(result, "OrderNo"), "string OrderNo");

				// 悬停属性给出类型
				string hoverText = "@{ var o = new Order{Amount=1}; var t = new { o.OrderNo }; t.OrderNo }";
				var hoverDocument = TemplateDocument.Parse(hoverText);
				int position = hoverText.IndexOf("t.OrderNo", StringComparison.Ordinal) + "t.".Length + 1;
				var hover = TemplateHover.GetHover(hoverDocument, position);
				Assert.IsNotNull(hover, "匿名对象的属性没有悬停提示");
				StringAssert.Contains(hover.Description, "string 'a.OrderNo");
				StringAssert.Contains(hover.Description, "'a 是 new { string OrderNo }");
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
		private static string CreateSampleProject()
		{
			string directory = Path.Combine(Path.GetTempPath(),
				"AScriptToolkitAnonymousTest_" + Guid.NewGuid().ToString("N"));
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
				+ "\tpublic class Order" + Environment.NewLine
				+ "\t{" + Environment.NewLine
				+ "\t\tpublic string OrderNo { get; set; }" + Environment.NewLine
				+ "\t\tpublic decimal Amount { get; set; }" + Environment.NewLine
				+ "\t}" + Environment.NewLine
				+ "}" + Environment.NewLine);

			TemplateProjectInfo.SetDocumentPath(Path.Combine(directory, "sample.a3"));
			return directory;
		}
	}
}
