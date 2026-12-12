using System;
using AScript.Generation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AScript.Test.MSTests.Generation
{
	[TestClass]
	public class TemplateTest
	{
		[TestMethod]
		public void Test01()
		{
			string s = @"@* 使用AScript.Template模板引擎 *@
@using Test.Model;
@parameter model Test.User;
@context orders List<Order>;
@{
	// 自定义订单标记：商品数量大于2，并且金额大于100元
	bool customFlag(Order order) {
		return order.ProductCount > 2 && order.Amount > 100;
	}

	var now = DateTime.Now;

	// 按创建时间降序
	orders = orders.OrderByDescending(a => a.Created).ToList();

	// 计算商品总数量和总金额
	int productTotal = 0;
	decimal amountTotal = 0;
	foreach(var item in orders) {
		productTotal += item.ProductCount;
		amountTotal += item.Amount;
	}
}";
			var generator = new Generator(s, true);
			generator.Options.Namespace = "Test";
			generator.Options.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using AScript;
using Test.Model;

namespace Test
{
	public partial class MyClass
	{
		public ScriptContext Context { get; private set; }

		public MyClass() : this(new ScriptContext()) { }
		public MyClass(ScriptContext context)
		{
			this.Context = context;
		}

		protected bool customFlag(Order order)
		{
			return order.ProductCount > 2 && order.Amount > 100;
		}

		private Test.User model;
		private Template.IOutput output;
		private List<Order> orders;

		public string Render(Test.User model)
		{
			var output = new Template.StringBuilderOutput();
			Render(model, output);
			return output.ToString();
		}

		public void Render(Test.User model, string outputPath)
		{
			Render(model, new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8));
		}

		public void Render(Test.User model, System.IO.TextWriter output)
		{
			Render(model, new Template.TextWriterOutput(output, true));
		}

		public void Render(Test.User model, Template.IOutput output)
		{
			this.model = model;
			this.output = output;
			this.orders = (List<Order>)this.Context.EvalVar(""orders"");

			var now = DateTime.Now;
			orders = orders.OrderByDescending(a => a.Created).ToList();
			int productTotal = 0;
			decimal amountTotal = 0;
			foreach (var item in orders)
			{
				productTotal += item.ProductCount;
				amountTotal += item.Amount;
			}
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}
	}
}
