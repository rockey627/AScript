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

		[TestMethod]
		public void 方法参数与lambda参数能被扫描出来()
		{
			string script = "int sum(int a1, int a2) { return a1 + a2; }\nlist.ForEach(x => x);";
			List<ScriptScopedParameter> parameters = ScriptVariableScanner.ScanScopedParameters(script);

			Assert.IsTrue(HasParameter(parameters, "a1"), "没有扫描到方法参数 a1");
			Assert.IsTrue(HasParameter(parameters, "a2"), "没有扫描到方法参数 a2");
			Assert.IsTrue(HasParameter(parameters, "x"), "没有扫描到 lambda 参数 x");

			ScriptScopedParameter a1 = FindParameter(parameters, "a1");
			Assert.AreEqual("int", a1.TypeName, "方法参数 a1 的类型不正确");
			Assert.IsFalse(a1.IsLambda, "方法参数不是 lambda 参数");

			ScriptScopedParameter x = FindParameter(parameters, "x");
			Assert.IsTrue(x.IsLambda, "lambda 参数没有标记为 lambda 参数");
		}

		[TestMethod]
		public void 参数只在作用域内可见()
		{
			string script = "int sum(int a1, int a2) { return a1 + a2; }\nlist.ForEach(x => x);";
			List<ScriptScopedParameter> parameters = ScriptVariableScanner.ScanScopedParameters(script);

			ScriptScopedParameter a1 = FindParameter(parameters, "a1");
			// 参数名本身的位置在作用域内
			Assert.IsTrue(a1.Contains(a1.Start), "参数名本身的位置不在作用域内");
			// 方法体中的使用位置在作用域内
			Assert.IsTrue(a1.Contains(script.IndexOf("return a1", StringComparison.Ordinal)), "方法体中的位置不在作用域内");
			// 方法体之外不可见
			Assert.IsFalse(a1.Contains(script.Length - 1), "方法体之外的位置仍然在作用域内");

			ScriptScopedParameter x = FindParameter(parameters, "x");
			Assert.IsTrue(x.Contains(x.Start), "lambda 参数名本身的位置不在作用域内");
			Assert.IsFalse(x.Contains(script.Length - 1), "lambda 表达式体之外的位置仍然在作用域内");
		}

		[TestMethod]
		public void lambda参数的类型不会因为成员名被推断成数值类型()
		{
			// list2.OrderBy(a => a.Am) 中的 a 是集合的元素类型（Order）：
			// lambda 的箭头不是赋值，成员名 Am 也不是数值字面量，
			// 否则 a 的类型会被推断成 decimal，补全列表里就只剩 decimal 的成员
			string text = "@{ var list2 = new List<Order>(); list2.OrderBy(a => a.Am); }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("a.Am", StringComparison.Ordinal) + "a.Am".Length;
			List<ScriptVariable> variables = ScanVariables(document, caret);

			ScriptVariable a = FindVariable(variables, "a");
			Assert.IsNotNull(a, "没有扫描到 lambda 参数 a");
			Assert.AreEqual("Order", a.TypeName, "lambda 参数 a 的类型不正确");
		}

		[TestMethod]
		public void 成员访问不会被推断成数值类型()
		{
			// var x = a.Am; 中的 a.Am 不是数值字面量，不能按后缀推断成 decimal
			string text = "@{ var x = a.Am; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("a.Am", StringComparison.Ordinal));

			ScriptVariable x = FindVariable(variables, "x");
			Assert.IsNotNull(x, "没有扫描到变量 x");
			Assert.AreNotEqual("decimal", x.TypeName, "成员访问被推断成了 decimal");
		}

		[TestMethod]
		public void 数值字面量的类型能推断出来()
		{
			// 数值字面量的后缀仍然要生效：5m 是 decimal、1.5f 是 float、2L 是 long
			string text = "@{ var a1 = 5m; var a2 = 1.5f; var a3 = 2L; var a4 = 3; var a5 = 1.5; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("var a5", StringComparison.Ordinal));

			Assert.AreEqual("decimal", FindVariable(variables, "a1").TypeName, "5m 的类型不正确");
			Assert.AreEqual("float", FindVariable(variables, "a2").TypeName, "1.5f 的类型不正确");
			Assert.AreEqual("long", FindVariable(variables, "a3").TypeName, "2L 的类型不正确");
			Assert.AreEqual("int", FindVariable(variables, "a4").TypeName, "3 的类型不正确");
			Assert.AreEqual("double", FindVariable(variables, "a5").TypeName, "1.5 的类型不正确");
		}

		[TestMethod]
		public void 单引号字面量的类型是字符串()
		{
			// 单引号与双引号一样表示字符串（AScript 中没有字符字面量）
			string text = "@{ var a1 = 'Tom'; var a2 = \"Tom\"; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("var a2", StringComparison.Ordinal));

			Assert.AreEqual("string", FindVariable(variables, "a1").TypeName, "单引号字面量的类型不正确");
			Assert.AreEqual("string", FindVariable(variables, "a2").TypeName, "双引号字面量的类型不正确");
		}

		[TestMethod]
		public void var变量的类型能按匿名对象的属性推断()
		{
			// var age = a.Age; 中 a 是匿名对象，age 的类型是 Age 属性的类型
			string text = "@{ var a = new { Age = 18 }; var age = a.Age; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("var age", StringComparison.Ordinal));

			Assert.AreEqual("int", FindVariable(variables, "age").TypeName, "age 的类型不正确");
		}

		[TestMethod]
		public void var变量的类型能按已知类型的成员推断()
		{
			// var year = a.Year; 中 a 的类型是 DateTime，year 的类型是 int
			string text = "@{ var a = DateTime.Now; var year = a.Year; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("var year", StringComparison.Ordinal));

			Assert.AreEqual("DateTime", FindVariable(variables, "a").TypeName, "a 的类型不正确");
			Assert.AreEqual("int", FindVariable(variables, "year").TypeName, "year 的类型不正确");
		}

		[TestMethod]
		public void var变量的类型能按脚本中方法的返回值推断()
		{
			// var result = mul(1, 2); 中 mul 是脚本中定义的方法，返回 int
			string text = "@{ int mul(int b1, int b2) => b1*b2;; var result = mul(1,2); }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScanAllVariables(document, text.IndexOf("var result", StringComparison.Ordinal));

			Assert.AreEqual("int", FindVariable(variables, "result").TypeName, "result 的类型不正确");
		}

		/// <summary>
		/// 查找指定名字的变量（找不到时返回 null）
		/// </summary>
		private static ScriptVariable FindVariable(List<ScriptVariable> variables, string name)
		{
			foreach (ScriptVariable variable in variables)
			{
				if (string.Equals(variable.Name, name, StringComparison.Ordinal)) return variable;
			}
			return null;
		}
	}
}
