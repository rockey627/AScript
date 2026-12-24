using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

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
			StringAssert.Contains(hover.Description, "局部变量");
			StringAssert.Contains(hover.Description, "x");
			StringAssert.Contains(hover.Description, "int");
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
	}
}
