using BenchmarkDotNet.Attributes;
using JinianNet.JNTemplate;
using RazorEngine.Templating;
using System;
using System.Collections.Generic;
using System.Text;

namespace AScript.Test.Consoles.Benchmarks.TemplateTest
{
	[MaxColumn]
	[MinColumn]
	[MemoryDiagnoser]
	public class TemplateTest01_Cache
	{
		private static readonly string _template_text = "Hello ${name1}, my name is ${name2}";
		private static readonly string _template_text_razor = "Hello @Model.name1, my name is @Model.name2";
		private static readonly string _result = "Hello Tom, my name is John";

		private static RazorEngineCore.RazorEngine razor = new RazorEngineCore.RazorEngine();

		static TemplateTest01_Cache()
		{
			// 编译缓存
			JinianNet.JNTemplate.Engine.Configure(options =>
			{
				options.Mode = EngineMode.Compiled;
				options.EnableCache = true;
			});
		}

		[Benchmark]
		public void Template()
		{
			var template = new Template(_template_text);
			template.WithCache(-1, null);
			template.Context.SetVar("name1", "Tom");
			template.Context.SetVar("name2", "John");
			var r = template.Render(null);
			if (r != _result)
			{
				throw new Exception("result error");
			}
		}

		private AScript.Template _Template;

		[Benchmark]
		public void Template_Compile()
		{
			if (_Template == null)
			{
				_Template = new Template(_template_text);
				_Template.Context.SetVar("name1", "Tom");
				_Template.Context.SetVar("name2", "John");
				_Template.Compile(null, false);
			}
			var r = _Template.Render(null);
			if (r != _result)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void JNTemplate()
		{
			var template = JinianNet.JNTemplate.Engine.CreateTemplate(_template_text);
			template.Set("name1", "Tom");
			template.Set("name2", "John");
			var r = template.Render();
			if (r != _result)
			{
				throw new Exception("result error");
			}
		}

		private RazorEngineCore.IRazorEngineCompiledTemplate _Razor_CompiledTemplate;

		[Benchmark]
		public void Razor()
		{
			if (_Razor_CompiledTemplate == null)
			{
				_Razor_CompiledTemplate = razor.Compile(_template_text_razor);
			}
			var r = _Razor_CompiledTemplate.Run(new { name1 = "Tom", name2 = "John" });
			if (r != _result)
			{
				throw new Exception("result error");
			}
		}

		[Benchmark]
		public void Razor2()
		{
			var model = new { name1 = "Tom", name2 = "John" };
			var r = RazorEngine.Engine.Razor.RunCompile(_template_text_razor, "key1", null, model, null);
			if (r != _result)
			{
				throw new Exception("result error");
			}
		}
	}
}
