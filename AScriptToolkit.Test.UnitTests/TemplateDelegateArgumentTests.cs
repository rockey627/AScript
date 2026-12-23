using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>调用方法时委托类型（Delegate）参数的补全行为</para>
	/// <para>参数是委托类型时通常写的是 lambda 表达式：</para>
	/// <para>1、不能默认选中补全项，否则输入 =&gt; 时会把补全项上屏，覆盖用户自己写的参数名；</para>
	/// <para>2、要能按委托的参数类型推导出 lambda 参数的类型。</para>
	/// </summary>
	[TestClass]
	public class TemplateDelegateArgumentTests
	{
		[TestMethod]
		public void 委托类型的参数中不默认选中补全项()
		{
			// list.ForEach(x 中的参数是 Action<int>，是委托类型
			string text = "@{ var list = new List<int>(); list.ForEach(x }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("x", StringComparison.Ordinal) + 1;

			Assert.IsTrue(TemplateCompletionEngine.IsInDelegateArgument(document, caret),
				"没有识别出 ForEach 的参数是委托类型");

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			int index = TemplateCompletionEngine.GetPreselectedIndex(result, true);
			Assert.AreEqual(-1, index, "委托类型的参数中不应该默认选中补全项");
		}

		[TestMethod]
		public void 不是委托类型的参数仍然可以默认选中补全项()
		{
			// list.Add(x 中的参数是 int，不是委托类型
			string text = "@{ var list = new List<int>(); list.Add(x }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("x", StringComparison.Ordinal) + 1;

			Assert.IsFalse(TemplateCompletionEngine.IsInDelegateArgument(document, caret),
				"int 不是委托类型，不应该按委托处理");
		}

		[TestMethod]
		public void 委托类型的参数中输入等号时不隐藏列表也不上屏()
		{
			// = 与 > 是 lambda 表达式（=>）的组成部分，此时不能把补全项上屏
			Assert.AreEqual(CompletionCharAction.Dismiss,
				TemplateCompletionEngine.GetCharAction('=', true, true),
				"委托类型的参数中输入等号时应该只隐藏补全列表，不上屏选中的项");
			Assert.AreEqual(CompletionCharAction.Dismiss,
				TemplateCompletionEngine.GetCharAction('>', true, true),
				"委托类型的参数中输入大于号时应该只隐藏补全列表，不上屏选中的项");

			// 不是委托参数时，等号仍然是结束补全的字符
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction('=', true, false));
		}

		[TestMethod]
		public void 委托参数中的lambda参数按委托的类型推导()
		{
			// list.ForEach(x => x. 中 x 的类型是 int（ForEach 的参数是 Action<int>）
			string text = "@{ var list = new List<int>(); list.ForEach(x => x. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("x.", StringComparison.Ordinal) + 2;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "ToString"),
				"没有出现 int 的成员，lambda 参数的类型没有按委托推导出来");
		}

		[TestMethod]
		public void 扩展方法中的委托参数按委托的类型推导()
		{
			// dict.Where(kvp => kvp. 中 kvp 的类型是 KeyValuePair<string, int>，
			// 按集合的元素类型推导会得到 string（字典的第一个类型参数），这是不对的
			string text = "@{ var dict = new Dictionary<string, int>(); dict.Where(kvp => kvp. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("kvp.", StringComparison.Ordinal) + 4;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Key"),
				"没有出现 KeyValuePair 的成员 Key，lambda 参数的类型没有按委托推导出来");
			Assert.IsTrue(HasItem(result, "Value"),
				"没有出现 KeyValuePair 的成员 Value，lambda 参数的类型没有按委托推导出来");
		}

		[TestMethod]
		public void 扩展方法中的委托参数能识别出委托类型()
		{
			// dict.Where(kvp 中的参数是 Func<KeyValuePair<string, int>, bool>
			string text = "@{ var dict = new Dictionary<string, int>(); dict.Where(kvp }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("kvp", StringComparison.Ordinal) + 3;

			Assert.IsTrue(TemplateCompletionEngine.IsInDelegateArgument(document, caret),
				"没有识别出扩展方法 Where 的参数是委托类型");
		}

		[TestMethod]
		public void 补全列表只选中第一项()
		{
			// 选中的项在列表中间时，列表会滚动到中间，
			// 刷新之后滚动条应该停在第一条记录处，因此只选中第一项
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("Template", "Template", "类型", TemplateCompletionKind.Type),
				new TemplateCompletionEntry("System", "System", "命名空间", TemplateCompletionKind.Namespace),
			};
			var result = new TemplateCompletionResult(0, 0, items, true);

			Assert.AreEqual(0, TemplateCompletionEngine.GetPreselectedIndex(result, false),
				"以 te 开头的项排在第一位时应该选中第一项");
			Assert.AreEqual(-1, TemplateCompletionEngine.GetPreselectedIndex(result, true),
				"不选中任何项时不应该返回补全项的序号");
		}

		[TestMethod]
		public void 匹配项不在第一位时仍然选中第一项()
		{
			// 补全列表滚动条的位置由选中的项决定，没有选中项时列表会保留上一次的滚动位置
			// （输入 t、删除、再输入 t 时滚动条停在下面，而不是回到第一条记录），
			// 因此总是选中第一项（补全列表已经按匹配程度排序，第一项就是匹配得最好的项）
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("System", "System", "命名空间", TemplateCompletionKind.Namespace),
				new TemplateCompletionEntry("string", "string", "类型", TemplateCompletionKind.Type),
				new TemplateCompletionEntry("Template", "Template", "类型", TemplateCompletionKind.Type),
			};
			var result = new TemplateCompletionResult(0, 0, items, true);

			Assert.AreEqual(0, TemplateCompletionEngine.GetPreselectedIndex(result, false),
				"总是选中第一项，列表的滚动条才会回到第一条记录处");
		}

		[TestMethod]
		public void 没有补全项时不选中任何项()
		{
			var result = new TemplateCompletionResult(0, 0, new List<TemplateCompletionEntry>(), true);
			Assert.AreEqual(-1, TemplateCompletionEngine.GetPreselectedIndex(result, false),
				"没有补全项时不应该返回补全项的序号");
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
