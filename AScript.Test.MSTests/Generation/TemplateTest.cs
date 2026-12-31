using AScript.Generation;
using AScript.Generation.TokenHandlers;
using AScript.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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
		public Test.User model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public List<Order> orders { get; set; }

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

		public virtual void Render(Test.User model, System.IO.TextWriter output)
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

		[TestMethod]
		public void Test01_2_System_DateTime()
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

	var now = System.DateTime.Now;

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
		public Test.User model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public List<Order> orders { get; set; }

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

		public virtual void Render(Test.User model, System.IO.TextWriter output)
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

			var now = System.DateTime.Now;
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

		[TestMethod]
		public void Test02()
		{
			string s = @"@using Test.Model;
@parameter model Test.User;
@context orders List<Order>  new List<Order>() ;
@context title string=   ""默认标题""   ;
@context count int	=	 0;
@context ratio decimal =0.5m	;
订单：${orders.Count}";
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
		public Test.User model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public List<Order> orders { get; set; } = new List<Order>();
		public string title { get; set; } = ""默认标题"";
		public int count { get; set; } = 0;
		public decimal ratio { get; set; } = 0.5m;

		public IDictionary<string, object> Context { get; set; }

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

		public virtual void Render(Test.User model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;
			if (this.Context != null)
			{
				if (this.Context.TryGetValue(""orders"", out var __orders__))
				{
					this.orders = (List<Order>)__orders__;
				}
				if (this.Context.TryGetValue(""title"", out var __title__))
				{
					this.title = (string)__title__;
				}
				if (this.Context.TryGetValue(""count"", out var __count__))
				{
					this.count = (int)__count__;
				}
				if (this.Context.TryGetValue(""ratio"", out var __ratio__))
				{
					this.ratio = (decimal)__ratio__;
				}
			}

			output.Write(""订单："");
			output.Write(orders.Count);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test03()
		{
			string s = "@context title string \"a;b\";\n"
				+ "@context list List<int> new List<int> { 1, 2 };\n"
				+ "@context flag bool= true;\n"
				+ "@context count int 0;\n"
				+ "@context map Dictionary<string, int> null;\n"
				+ "标题：${title}";
			var generator = new Generator(s, true);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			// 默认值与类型之间使用空格分隔，默认值为类型之后的全部内容
			StringAssert.Contains(code, "public string title { get; set; } = \"a;b\";");
			StringAssert.Contains(code, "public List<int> list { get; set; } = new List<int>() { 1, 2 };");
			StringAssert.Contains(code, "public bool flag { get; set; } = true;");
			StringAssert.Contains(code, "public int count { get; set; } = 0;");
			// 类型中包含泛型参数时，空格不会提前结束类型
			StringAssert.Contains(code, "public Dictionary<string, int> map { get; set; } = null;");
		}

		[TestMethod]
		public void Test04()
		{
			var parameters = new Dictionary<string, GenerateVariable>();
			var template = new Template(File.ReadAllText("./Generation/test.a3"));
			//template.Context.AddTokenHandler("using", new GenerateUsingTokenHandler(null));
			template.Context.AddTokenHandler("context", new GenerateContextTokenHandler(null));
			template.Context.AddTokenHandler("parameter", new GenerateParameterTokenHandler(parameters));
			template.Context.GetTypeFunc = typeName =>
			{
				//var type = Type.GetType(typeName);
				var type = typeof(TemplateTest).Assembly.GetTypes().FirstOrDefault(a => a.Name == typeName);
				return type;
			};
			var result = template.Render(null);
			Assert.IsTrue(parameters.TryGetValue("extension", out var extObj));
			Assert.AreEqual(".html", GetExtension(extObj.Value));
			Assert.AreEqual(File.ReadAllText("./Generation/test.html"), result);
		}

		[TestMethod]
		public void Test05_new_Generation_Order()
		{
			string s = "@new Generation.Order();";
			var generator = new Generator(s, true);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public dynamic model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public IDictionary<string, object> Context { get; set; }

		public string Render(dynamic model)
		{
			var output = new System.IO.StringWriter();
			Render(model, output);
			return output.ToString();
		}

		public void Render(dynamic model, string outputPath)
		{
			using (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))
			{
				Render(model, output);
			}
		}

		public virtual void Render(dynamic model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;

			new Generation.Order();
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test06_new_System_DateTime()
		{
			string s = "@new System.DateTime(2026, 12, 23);";
			var generator = new Generator(s, true);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public dynamic model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public IDictionary<string, object> Context { get; set; }

		public string Render(dynamic model)
		{
			var output = new System.IO.StringWriter();
			Render(model, output);
			return output.ToString();
		}

		public void Render(dynamic model, string outputPath)
		{
			using (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))
			{
				Render(model, output);
			}
		}

		public virtual void Render(dynamic model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;

			new System.DateTime(2026, 12, 23);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test07_Render_new_System_DateTime()
		{
			string s = "${var date = new System.DateTime(2026, 12, 23);date.ToString('yyyy-MM-dd')}";
			var template = new Template(s);
			template.Context.GetTypeFunc = name => Type.GetType(name);
			Assert.AreEqual("2026-12-23", template.Render(null));
		}

		[TestMethod]
		public void Test08_left_join()
		{
			string s = @"@{
var list1 = new List<Order>();
var q = from a in list1
	from c in list1
	join b in list1 on c.OrderNo equals b.OrderNo into bb
	from b in bb.DefaultIfEmpty()
	where a.OrderNo == '' && a.OrderNo == c.OrderNo
	select new { a.OrderNo, b.ProductCount };
}
";
			var generator = new Generator(s, true);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public dynamic model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public IDictionary<string, object> Context { get; set; }

		public string Render(dynamic model)
		{
			var output = new System.IO.StringWriter();
			Render(model, output);
			return output.ToString();
		}

		public void Render(dynamic model, string outputPath)
		{
			using (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))
			{
				Render(model, output);
			}
		}

		public virtual void Render(dynamic model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;

			var list1 = new List<Order>();
			var q = from a in list1
				from c in list1
				join b in list1 on c.OrderNo equals b.OrderNo into bb
				from b in bb.DefaultIfEmpty()
				where a.OrderNo == """" && a.OrderNo == c.OrderNo
				select new { a.OrderNo, b.ProductCount };
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test09_left_join()
		{
			string s = @"@{
var list1 = new List<Order>();
var q = from a in list1
	from c in list1
	left join b in list1 on c.OrderNo equals b.OrderNo
	where a.OrderNo == '' && a.OrderNo == c.OrderNo
	select new { a.OrderNo, b.ProductCount };
}
";
			var generator = new Generator(s, true);
			generator.Namespace = "Test";
			generator.ClassName = "MyClass";
			var code = generator.Generate();
			var expected = @"using System;
using System.Collections.Generic;
using System.Linq;

namespace Test
{
	public partial class MyClass
	{
		public dynamic model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public IDictionary<string, object> Context { get; set; }

		public string Render(dynamic model)
		{
			var output = new System.IO.StringWriter();
			Render(model, output);
			return output.ToString();
		}

		public void Render(dynamic model, string outputPath)
		{
			using (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))
			{
				Render(model, output);
			}
		}

		public virtual void Render(dynamic model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;

			var list1 = new List<Order>();
			var q = from a in list1
				from c in list1
				join b in list1 on c.OrderNo equals b.OrderNo into ___b
				from b in ___b.DefaultIfEmpty()
				where a.OrderNo == """" && a.OrderNo == c.OrderNo
				select new { a.OrderNo, b.ProductCount };
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test10_MaxTextLengthForToken()
		{
			string s = @"@using Test.Model;
@parameter model Test.User;
@context orders List<Order>  new List<Order>() ;
@context title string=   ""默认标题""   ;
@context count int	=	 0;
@context ratio decimal =0.5m	;
Hello World!
Happy New Year!
订单：${orders.Count}";
			var generator = new Generator(s, true) { MaxTextLengthForToken = 10 };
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
		public Test.User model { get; private set; }
		public System.IO.TextWriter output { get; private set; }

		public List<Order> orders { get; set; } = new List<Order>();
		public string title { get; set; } = ""默认标题"";
		public int count { get; set; } = 0;
		public decimal ratio { get; set; } = 0.5m;

		public IDictionary<string, object> Context { get; set; }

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

		public virtual void Render(Test.User model, System.IO.TextWriter output)
		{
			this.model = model;
			this.output = output;
			if (this.Context != null)
			{
				if (this.Context.TryGetValue(""orders"", out var __orders__))
				{
					this.orders = (List<Order>)__orders__;
				}
				if (this.Context.TryGetValue(""title"", out var __title__))
				{
					this.title = (string)__title__;
				}
				if (this.Context.TryGetValue(""count"", out var __count__))
				{
					this.count = (int)__count__;
				}
				if (this.Context.TryGetValue(""ratio"", out var __ratio__))
				{
					this.ratio = (decimal)__ratio__;
				}
			}

			output.Write(""Hello Worl"");
			output.Write(""d!\r\nHappy "");
			output.Write(""New Year!\r"");
			output.Write(""\n订单："");
			output.Write(orders.Count);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		[TestMethod]
		public void Test11_parameter()
		{
			string s = @"@using Test.Model;
@parameter model Test.User;
@parameter name string;
@context orders List<Order>  new List<Order>() ;
@context title string=   ""默认标题""   ;
@context count int	=	 0;
@context ratio decimal =0.5m	;
订单：${orders.Count}";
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
		public Test.User model { get; private set; }
		public System.IO.TextWriter output { get; private set; }
		public string name { get; private set; }

		public List<Order> orders { get; set; } = new List<Order>();
		public string title { get; set; } = ""默认标题"";
		public int count { get; set; } = 0;
		public decimal ratio { get; set; } = 0.5m;

		public IDictionary<string, object> Context { get; set; }

		public string Render(Test.User model, string name)
		{
			var output = new System.IO.StringWriter();
			Render(model, output, name);
			return output.ToString();
		}

		public void Render(Test.User model, string outputPath, string name)
		{
			using (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))
			{
				Render(model, output, name);
			}
		}

		public virtual void Render(Test.User model, System.IO.TextWriter output, string name)
		{
			this.model = model;
			this.output = output;
			this.name = name;
			if (this.Context != null)
			{
				if (this.Context.TryGetValue(""orders"", out var __orders__))
				{
					this.orders = (List<Order>)__orders__;
				}
				if (this.Context.TryGetValue(""title"", out var __title__))
				{
					this.title = (string)__title__;
				}
				if (this.Context.TryGetValue(""count"", out var __count__))
				{
					this.count = (int)__count__;
				}
				if (this.Context.TryGetValue(""ratio"", out var __ratio__))
				{
					this.ratio = (decimal)__ratio__;
				}
			}

			output.Write(""订单："");
			output.Write(orders.Count);
		}
	}
}
";
			Assert.AreEqual(expected, code);
		}

		private static string GetExtension(object extObj)
		{
			if (extObj is string s)
			{
				return s.Trim().Trim('"', '\'');
			}
			if (extObj is TreeBuilder builder)
			{
				return GetExtension(builder.Root);
			}
			if (extObj is ObjectNode objectNode)
			{
				return GetExtension(objectNode.Data);
			}
			return null;
		}
	}
}
