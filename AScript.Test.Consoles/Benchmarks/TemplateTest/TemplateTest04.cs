using BenchmarkDotNet.Attributes;
using JinianNet.JNTemplate;
using RazorEngine.Templating;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace AScript.Test.Consoles.Benchmarks.TemplateTest
{
	[MaxColumn]
	[MinColumn]
	[MemoryDiagnoser]
	public class TemplateTest04
	{
		private static readonly string _SaveDir = "./Benchmarks/TemplateTest/";
		private static readonly FileInfo _ATemplate_File = new FileInfo("./Benchmarks/TemplateTest/orders_ATemplate.html");
		private static readonly FileInfo _Razor_File = new FileInfo("./Benchmarks/TemplateTest/orders_Razor.html");
		private static readonly FileInfo _JNTemplate_File = new FileInfo("./Benchmarks/TemplateTest/orders_JNTemplate.html");
		private static readonly string _ATemplate_Content = File.ReadAllText(_ATemplate_File.FullName);
		private static readonly string _Razor_Content = File.ReadAllText(_Razor_File.FullName);
		private static readonly string _JNTemplate_Content = File.ReadAllText(_JNTemplate_File.FullName);
		private static readonly List<Order> _Orders = new List<Order>
		{
			new Order { OrderNo = "M20260001", UserName = "周一", ProductCount = 2, Amount = 35.7m, Created = new DateTime(2026, 11, 5) },
			new Order { OrderNo = "M20260002", UserName = "周二", ProductCount = 1, Amount = 23.0m, Created = new DateTime(2026, 11, 15) },
			new Order { OrderNo = "M20260003", UserName = "周三", ProductCount = 5, Amount = 149.83m, Created = new DateTime(2026, 11, 8) },
			new Order { OrderNo = "M20260004", UserName = "周四", ProductCount = 3, Amount = 235.1m, Created = new DateTime(2026, 11, 23) },
			new Order { OrderNo = "M20260005", UserName = "周五", ProductCount = 4, Amount = 97.3m, Created = new DateTime(2026, 11, 7) },
			new Order { OrderNo = "M20260006", UserName = "周六", ProductCount = 1, Amount = 12.6m, Created = new DateTime(2026, 11, 5) },
			new Order { OrderNo = "M20260007", UserName = "周日", ProductCount = 3, Amount = 56.7m, Created = new DateTime(2026, 11, 8) },
			new Order { OrderNo = "M20260008", UserName = "张三", ProductCount = 2, Amount = 73.9m, Created = new DateTime(2026, 11, 15) },
			new Order { OrderNo = "M20260009", UserName = "李四", ProductCount = 6, Amount = 135.4m, Created = new DateTime(2026, 11, 2) },
			new Order { OrderNo = "M20260010", UserName = "王五", ProductCount = 2, Amount = 65.3m, Created = new DateTime(2026, 11, 5) },
		};

		static TemplateTest04()
		{
			// JNTemplate默认为编译缓存，手动设置为解释执行
			JinianNet.JNTemplate.Engine.Configure(options =>
			{
				options.Mode = EngineMode.Interpreted;
				options.EnableCache = false;
				options.OutMode = OutMode.Auto;
			});
		}

		[Benchmark]
		public void ATemplate_解释模式()
		{
			var template = new AScript.Template(_ATemplate_Content);
			//var template = new AScript.Template(new FileInfo("orders_ATemplate.html"));
			template.Context.SetVar("title", "订单列表");
			template.Context.SetVar("timeMode", 2);
			template.Context.SetVar("orders", _Orders);
			template.Render(null);
			//template.Render(null, _SaveDir + "result_orders_ATemplate.html");
		}

		[Benchmark]
		public void ATemplate_编译模式()
		{
			var template = new Template(_ATemplate_Content);
			template.Options.CompileMode = ECompileMode.All;
			template.Context.SetVar("title", "订单列表");
			template.Context.SetVar("timeMode", 2);
			template.Context.SetVar("orders", _Orders);
			template.Render(null);
			//template.Render(null, _SaveDir + "result_orders_ATemplate_CompileAll.html");
		}

		[Benchmark]
		public void ATemplate_缓存模式()
		{
			var template = new Template(_ATemplate_Content);
			template.WithCache(cacheTime: -1, cacheKey: "orders", cacheVersion: "1");
			template.Context.SetVar("title", "订单列表");
			template.Context.SetVar("timeMode", 2);
			template.Context.SetVar("orders", _Orders);
			var result = template.Render(null);
			//template.Render(null, _SaveDir + "result_orders_ATemplate_Cache.html");
		}

		[Benchmark]
		public void Razor_缓存模式()
		{
			var viewBag = new DynamicViewBag();
			viewBag.AddValue("title", "订单列表");
			viewBag.AddValue("timeMode", 2);
			viewBag.AddValue("orders", _Orders);
			var result = RazorEngine.Engine.Razor.RunCompile(_Razor_Content, "orders", null, null, viewBag);
			//File.WriteAllText(_SaveDir + "result_orders_Razor.html", result);
		}

		[Benchmark]
		public void JNTemplate()
		{
			var template = JinianNet.JNTemplate.Engine.CreateTemplate(_JNTemplate_Content);
			template.SetStaticType(typeof(DateTime));
			template.Set("title", "订单列表");
			template.Set("timeMode", 2);
			template.Set("orders", _Orders);
			var result = template.Render();
			//File.WriteAllText(_SaveDir + "result_orders_JNTemplate.html", result);
		}

		public class Order
		{
			public string OrderNo { get; set; }
			public string UserName { get; set; }
			public int ProductCount { get; set; }
			public decimal Amount { get; set; }
			public DateTime Created { get; set; }
		}
	}
}
