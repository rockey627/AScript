using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 模板着色相关测试
	/// </summary>
	[TestClass]
	public class TemplateClassifierTests
	{
		[TestMethod]
		public void 查询表达式中的子句关键字按关键字着色()
		{
			string text = "@{ var r = from x in list where x > 1 select x; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindOf(document, "where", 1));
			Assert.AreEqual("Keyword", KindOf(document, "select", 1));
			Assert.AreEqual("Keyword", KindOf(document, "from", 1));
		}

		[TestMethod]
		public void 成员访问中的同名标识符不按关键字着色()
		{
			string text = "@{ var r = a.select; var g = a.Group; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreNotEqual("Keyword", KindOf(document, "select", 1));
			Assert.AreNotEqual("Keyword", KindOf(document, "Group", 1));
		}

		[TestMethod]
		public void 查询表达式之外不按关键字着色()
		{
			string text = "@{ var left = 1; var where = 2; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreNotEqual("Keyword", KindOf(document, "left", 1));
			Assert.AreNotEqual("Keyword", KindOf(document, "where", 1));
		}

		[TestMethod]
		public void 查询表达式跨越多个脚本行时后续行的子句关键字同样着色()
		{
			string text = "@var r = from x in list\n@where x > 1 select x;";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindOf(document, "where", 1));
			Assert.AreEqual("Keyword", KindOf(document, "select", 1));
		}

		[TestMethod]
		public void join_group_orderby等子句关键字按关键字着色()
		{
			string text = "@{ var r = from a in list join b in other on a.Id equals b.Id group a by a.Id orderby a.Id descending select a; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindOf(document, "join", 1));
			Assert.AreEqual("Keyword", KindOf(document, "on", 1));
			Assert.AreEqual("Keyword", KindOf(document, "equals", 1));
			Assert.AreEqual("Keyword", KindOf(document, "group", 1));
			Assert.AreEqual("Keyword", KindOf(document, "by", 1));
			Assert.AreEqual("Keyword", KindOf(document, "orderby", 1));
			Assert.AreEqual("Keyword", KindOf(document, "descending", 1));
		}

		[TestMethod]
		public void 控制流关键字按控制流关键字着色()
		{
			string text = "@{ if (a) { b = 1; } }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("ControlKeyword", KindOf(document, "if", 1));
		}

		[TestMethod]
		public void 方法参数按局部变量着色()
		{
			string text = "@{ int sum(int a1, int a2) { return a1 + a2; } }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "a1", 1));
			Assert.AreEqual("LocalVariable", KindOf(document, "a2", 1));
		}

		[TestMethod]
		public void 表达式体的方法参数按局部变量着色()
		{
			string text = "@{ int sum(int a1, int a2) => a1 + a2; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "a1", 1));
			Assert.AreEqual("LocalVariable", KindOf(document, "a2", 1));
		}

		[TestMethod]
		public void lambda参数按局部变量着色()
		{
			string text = "@{ var list = new List<int>(); list.ForEach(x => x); }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "x", 1));
			Assert.AreEqual("LocalVariable", KindOf(document, "x", 2));
		}

		[TestMethod]
		public void 框架中的类型名按类型着色()
		{
			string text = "@{ var t = DateTime.Now; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Type", KindOf(document, "DateTime", 1));
		}

		[TestMethod]
		public void 命名空间限定的类型名按类型着色()
		{
			string text = "@{ var t = System.Text.StringBuilder.Empty; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Type", KindOf(document, "StringBuilder", 1));
		}

		[TestMethod]
		public void 与类型同名的局部变量按局部变量着色()
		{
			string text = "@{ var DateTime = 1; var t = DateTime; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "DateTime", 2));
		}
	}
}
