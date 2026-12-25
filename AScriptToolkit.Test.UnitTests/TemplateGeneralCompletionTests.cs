using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>通用补全列表的测试</para>
	/// <para>补全列表的内容与 VS 中一致：输入的关键字、类型、变量、命名空间都要能出现</para>
	/// </summary>
	[TestClass]
	public class TemplateGeneralCompletionTests
	{
		[TestMethod]
		public void 输入C时补全列表中有Console()
		{
			string text = "@{ C }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("C") + 1;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "Console"), "补全列表中没有 Console");
		}

		[TestMethod]
		public void 输入C时补全列表中有Console2()
		{
			string text = "@c";
			var document = TemplateDocument.Parse(text);
			int caret = 2;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "Console"), "补全列表中没有 Console");
		}

		[TestMethod]
		public void 输入语句关键字的前缀时给出普通的补全列表()
		{
			// c 是 context（语句关键字）的前缀，但不能因此只显示语句关键字：
			// 与 VS 一样，普通的标识符（Console 等）同样要出现在列表中
			string text = "@{ c }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("c") + 1;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count > 3, "补全列表中只有语句关键字：" + Join(result.Items));
			Assert.IsTrue(HasItem(result, "context"), "补全列表中没有 context");
			Assert.IsTrue(HasItem(result, "Console"), "补全列表中没有 Console");
		}

		[TestMethod]
		public void 语句关键字写完整之后仍然按语句处理()
		{
			// using 写完整之后，空格之后补全的是命名空间
			string text = "@using System.";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count > 0, "补全列表是空的");
			Assert.IsTrue(HasItem(result, "Text"), "补全列表中没有 Text");
		}

		[TestMethod]
		public void 没有项目信息时也能补全框架基础库中的类型()
		{
			// 框架基础库（mscorlib 等）中的类型与项目无关，没有项目信息时也要能补全
			string text = "@{ LinkedL }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("LinkedL") + "LinkedL".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "LinkedList"), "补全列表中没有 LinkedList");
		}

		[TestMethod]
		public void 框架中的类型的说明带命名空间()
		{
			string text = "@{ LinkedL }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("LinkedL") + "LinkedL".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			StringAssert.Contains(GetDescription(result, "LinkedList"), "System.Collections.Generic");
		}

		[TestMethod]
		public void 补全列表中类型与关键字都有()
		{
			// 通用补全列表：关键字、类型、内置对象、变量、命名空间
			string text = "@{  }";
			var document = TemplateDocument.Parse(text);
			var result = TemplateCompletionEngine.GetCompletions(document, 3);

			Assert.IsTrue(HasItem(result, "var"), "补全列表中没有关键字 var");
			Assert.IsTrue(HasItem(result, "output"), "补全列表中没有内置对象 output");
			Assert.IsTrue(HasItem(result, "System"), "补全列表中没有命名空间 System");
			Assert.IsTrue(HasItem(result, "List"), "补全列表中没有类型 List");
		}
	}
}
