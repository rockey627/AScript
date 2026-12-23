using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 局部变量扫描（作用域、初始化器属性）相关测试
	/// </summary>
	[TestClass]
	public class ScriptVariableScannerTests
	{
		[TestMethod]
		public void 对象初始化器中的属性名不是变量声明()
		{
			string text = "@{ var order2 = new Order{ Amount = 5m, OrderNo = \"\", UserName = \"\", }; var list2 = new List<Order> { new Order{Amount=1, OrderNo=\"\"} }; }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("UserName", StringComparison.Ordinal);
			List<ScriptVariable> variables = ScanAllVariables(document, caret);

			Assert.IsFalse(HasVariable(variables, "Amount"), "补全列表中有 Amount 变量");
			Assert.IsFalse(HasVariable(variables, "UserName"), "补全列表中有 UserName 变量");
			Assert.IsFalse(HasVariable(variables, "OrderNo"), "补全列表中有 OrderNo 变量");
			Assert.IsTrue(HasVariable(variables, "order2"), "补全列表中没有 order2 变量");
			Assert.IsTrue(HasVariable(variables, "list2"), "补全列表中没有 list2 变量");
		}

		[TestMethod]
		public void 显式类型的局部变量声明能识别且不会把属性名当成变量()
		{
			string typedText = "@{ Order order3 = new Order{ Amount = 1 }; }";
			var typedDocument = TemplateDocument.Parse(typedText);
			List<ScriptVariable> typedVariables = ScanVariables(typedDocument,
				typedText.IndexOf("Amount", StringComparison.Ordinal));

			Assert.IsTrue(HasVariable(typedVariables, "order3"), "补全列表中没有 order3 变量");
			Assert.IsFalse(HasVariable(typedVariables, "Amount"), "补全列表中有 Amount 变量");
		}

		[TestMethod]
		public void 类型名不会被截断()
		{
			string text = "@{ var order2 = new Order{ Amount = 5m, OrderNo = \"\", UserName = \"\", }; var list2 = new List<Order> { new Order{Amount=1, OrderNo=\"\"} }; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("UserName", StringComparison.Ordinal));

			foreach (ScriptVariable variable in variables)
			{
				Assert.IsFalse(variable.TypeName == "Amoun" || variable.TypeName == "UserNam" || variable.TypeName == "OrderN",
					"类型名被截断：" + variable.TypeName);
			}
		}

		[TestMethod]
		public void 方法参数与lambda参数不出现在全局补全列表中()
		{
			// 脚本块末尾：lambda 参数与方法参数都不可见
			string text = "@{\n\tint sum(int a1, int a2)=>a1+a2;\n\tvar list = new List<int>();\n\tlist.OrderBy(x=>x);\n\tvar total = 1;\n}";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("var total = 1;", StringComparison.Ordinal) + "var total = 1;".Length;
			List<ScriptVariable> variables = ScanVariables(document, caret);

			Assert.IsFalse(HasVariable(variables, "x"), "补全列表中有 lambda 参数 x");
			Assert.IsFalse(HasVariable(variables, "a1"), "补全列表中有方法参数 a1");
			Assert.IsFalse(HasVariable(variables, "a2"), "补全列表中有方法参数 a2");
			Assert.IsTrue(HasVariable(variables, "list"), "补全列表中没有 list 变量");
			Assert.IsTrue(HasVariable(variables, "total"), "补全列表中没有 total 变量");
		}

		[TestMethod]
		public void lambda表达式体内部能看到参数()
		{
			string lambdaText = "@{\n\tvar list = new List<int>();\n\tlist.OrderBy(x=>x);\n}";
			var lambdaDocument = TemplateDocument.Parse(lambdaText);
			int lambdaCaret = lambdaText.IndexOf("x=>x", StringComparison.Ordinal) + "x=>".Length;
			List<ScriptVariable> lambdaVariables = ScanVariables(lambdaDocument, lambdaCaret);

			Assert.IsTrue(HasVariable(lambdaVariables, "x"), "补全列表中没有 lambda 参数 x");
		}

		[TestMethod]
		public void 方法体内部能看到参数()
		{
			string methodText = "@{\n\tint sum(int a1, int a2)=>a1+a2;\n}";
			var methodDocument = TemplateDocument.Parse(methodText);
			int methodCaret = methodText.IndexOf("=>", StringComparison.Ordinal) + 2;
			List<ScriptVariable> methodVariables = ScanVariables(methodDocument, methodCaret);

			Assert.IsTrue(HasVariable(methodVariables, "a1"), "补全列表中没有方法参数 a1");
			Assert.IsTrue(HasVariable(methodVariables, "a2"), "补全列表中没有方法参数 a2");
		}
	}
}
