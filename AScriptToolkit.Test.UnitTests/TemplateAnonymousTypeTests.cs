using System;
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
			StringAssert.Contains(hover.Description, "(属性) int Age");
		}

		[TestMethod]
		public void 匿名对象的变量有悬停提示()
		{
			string text = "@{ var a = new { Age = 18 }; a.Age }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("a =");
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "匿名对象的变量没有悬停提示");
			StringAssert.Contains(hover.Description, "(匿名类型) a");
			StringAssert.Contains(hover.Description, "int Age");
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
	}
}
