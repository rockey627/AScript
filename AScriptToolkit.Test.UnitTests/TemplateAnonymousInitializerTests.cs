using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>匿名对象初始化器（new { ... }）中的补全</para>
	/// <para>属性名由用户自己指定，因此这个位置补全变量与类型，但不默认选中任何一项，</para>
	/// <para>也不会把补全项上屏（否则会覆盖用户自己写的属性名）；</para>
	/// <para>带点号时（new { o.Order }）是成员的访问，按正常逻辑处理。</para>
	/// </summary>
	[TestClass]
	public class TemplateAnonymousInitializerTests
	{
		[TestMethod]
		public void 匿名对象的属性名位置补全变量()
		{
			string text = "@{ var order = 1; var t = new { ord } }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("new { ord", StringComparison.Ordinal) + "new { or".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count > 0, "补全列表是空的");
			Assert.AreEqual("order", result.Items[0].DisplayText);
		}

		[TestMethod]
		public void 匿名对象的属性名位置不默认选中补全项()
		{
			string text = "@{ var order = 1; var t = new { ord } }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("new { ord", StringComparison.Ordinal) + "new { or".Length;

			Assert.IsTrue(TemplateCompletionEngine.IsInAnonymousInitializerPropertyPosition(document, caret),
				"匿名对象的属性名位置没有识别出来");
		}

		[TestMethod]
		public void 匿名对象的属性名位置不把补全项上屏()
		{
			// 不选中任何补全项：GetPreselectedIndex 在抑制时返回 -1
			var items = new System.Collections.Generic.List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("order", "order", null, TemplateCompletionKind.Variable),
			};
			var result = new TemplateCompletionResult(0, 0, items, true);
			Assert.AreEqual(-1, TemplateCompletionEngine.GetPreselectedIndex(result, true),
				"抑制选中时仍然选中了补全项");
		}

		[TestMethod]
		public void 匿名对象中带点号时按正常逻辑处理()
		{
			// new { o.Order } 是成员的访问，不属于属性名的位置
			string text = "@{ var o = 1; var t = new { o.Order } }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("o.Order", StringComparison.Ordinal) + "o.Order".Length;

			Assert.IsFalse(TemplateCompletionEngine.IsInAnonymousInitializerPropertyPosition(document, caret),
				"带点号的位置被当成了属性名的位置");
		}

		[TestMethod]
		public void 匿名对象中赋值号之后是普通表达式()
		{
			// new { Amount = 1 } 中赋值号之后是值的位置，按普通表达式处理
			string text = "@{ var t = new { Amount = 1 } }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("= 1", StringComparison.Ordinal) + 2;

			Assert.IsFalse(TemplateCompletionEngine.IsInAnonymousInitializerPropertyPosition(document, caret),
				"值的位置被当成了属性名的位置");
		}

		[TestMethod]
		public void 指定类型的初始化器不是匿名对象()
		{
			// new Order { | } 中的属性名由类型决定，按正常逻辑处理
			string text = "@{ var t = new Order {  } }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("{  }", StringComparison.Ordinal) + 2;

			Assert.IsFalse(TemplateCompletionEngine.IsInAnonymousInitializerPropertyPosition(document, caret),
				"指定类型的初始化器被当成了匿名对象");
		}
	}
}
