using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>泛型方法的返回类型按实参推断的测试</para>
	/// <para>例如 list.Select(a =&gt; new { Age = a }) 的返回类型是 IEnumerable&lt;'a&gt;</para>
	/// </summary>
	[TestClass]
	public class TemplateGenericInferenceTests
	{
		/// <summary>
		/// <para>泛型方法的类型参数按实参推断</para>
		/// <para>返回类型中的泛型参数换成实际推断出来的类型（包含匿名类型）</para>
		/// </summary>
		[TestMethod]
		public void 泛型方法按实参推断返回类型()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query1 = list.Select(a=> new { Age = a, Name="""" });
var result = query1.Select(a=>new {Height=a.Age});
}";
			var document = TemplateDocument.Parse(text);

			{
				int position = text.IndexOf("query1") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "query1没有悬停提示");
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> query1");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.IndexOf("result") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "result没有悬停提示");
				// Select 的返回类型是 IEnumerable（不是 List）
				StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<'a> result");
				StringAssert.Contains(hover.Description, "'a 是 new { int Height }");
			}

			{
				int position = text.IndexOf("Select") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "第1个Select没有悬停提示");
				StringAssert.Contains(hover.Description,
					"(扩展方法) IEnumerable<'a> IEnumerable<int>.Select(Func<int, 'a> selector)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
			}

			{
				int position = text.LastIndexOf("Select") + 2;
				var hover = TemplateHover.GetHover(document, position);

				Assert.IsNotNull(hover, "第2个Select没有悬停提示");
				StringAssert.Contains(hover.Description,
					"(扩展方法) IEnumerable<'b> IEnumerable<'a>.Select(Func<'a, 'b> selector)");
				StringAssert.Contains(hover.Description, "'a 是 new { int Age, string Name }");
				StringAssert.Contains(hover.Description, "'b 是 new { int Height }");
			}
		}

		/// <summary>
		/// <para>泛型方法的类型参数按实参推断（元素是普通类型）</para>
		/// <para>Select 的 TResult 是 lambda 的返回值</para>
		/// </summary>
		[TestMethod]
		public void 泛型方法按实参推断普通类型()
		{
			string text = "@{ var list = new List<int>(); var result = list.Select(a=> a); }";
			var document = TemplateDocument.Parse(text);

			int position = text.IndexOf("result") + 2;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "result没有悬停提示");
			StringAssert.Contains(hover.Description, "(局部变量) IEnumerable<int> result");
		}

		/// <summary>
		/// <para>正在输入数字时不弹出补全列表</para>
		/// </summary>
		[TestMethod]
		public void 输入数字时不弹出补全列表()
		{
			{
				string text = "@{1}";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length - 1;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count == 0, "数字后面不应该有补全列表");
			}

			{
				string text = "@{ var x = 10; }";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("10") + 2;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count == 0, "数字后面不应该有补全列表");
			}

			{
				string text = "@{ var x = 10m; }";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("10m") + 3;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(result.Items.Count == 0, "数字后面不应该有补全列表");
			}
		}

		/// <summary>
		/// <para>数字后面输入成员名时仍然要弹出补全列表</para>
		/// <para>（数字的补全不受「正在输入数字」的限制）</para>
		/// </summary>
		[TestMethod]
		public void 数字后面输入成员名时弹出补全列表()
		{
			string text = "@10m.T";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
		}

		/// <summary>
		/// 补全列表中是否有指定名字的项
		/// </summary>
		private static bool HasItem(TemplateCompletionResult result, string name)
		{
			foreach (var item in result.Items)
			{
				if (string.Equals(item.DisplayText, name, StringComparison.Ordinal)) return true;
			}
			return false;
		}
	}
}
