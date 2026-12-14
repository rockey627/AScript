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
}
订单：${orders.Count} 商品：${productTotal} 总金额：${amountTotal}";
			var generator = new Generator(s, true);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;
using Test.Model;

namespace Test
{
	public partial class MyClass
	{
		private Test.User model;
		private System.IO.TextWriter output;
		private List<Order> orders;

		public IDictionary<string, object> Context { get; set; }

		protected bool customFlag(Order order)
		{
			return order.ProductCount > 2 && order.Amount > 100;
		}

		public string Render(Test.User model)
		{
			var output = new System.IO.StringWriter();
			Render(model, output);
			return output.ToString();
		}

		public void Render(Test.User model, string outputPath)
		{
			using (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))
			{
				Render(model, output);
			}
		}

		public void Render(Test.User model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;
			if (this.Context != null)
			{
				if (this.Context.TryGetValue(""orders"", out var __orders__))
				{
					this.orders = (List<Order>)__orders__;
				}
			}

			var now = DateTime.Now;
			orders = orders.OrderByDescending(a => a.Created).ToList();
			int productTotal = 0;
			decimal amountTotal = 0;
			foreach (var item in orders)
			{
				productTotal += item.ProductCount;
				amountTotal += item.Amount;
			}
			output.Write(""订单："");
			output.Write(orders.Count);
			output.Write("" 商品："");
			output.Write(productTotal);
			output.Write("" 总金额："");
			output.Write(amountTotal);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}
	}
}
