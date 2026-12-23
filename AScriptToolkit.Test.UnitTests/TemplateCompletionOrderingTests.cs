using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>补全列表的排序</para>
	/// <para>正在输入的内容决定补全列表的顺序：</para>
	/// <para>以正在输入的内容开头的项排在前面，包含该内容的项排在后面。</para>
	/// <para>如果补全查询时用的位置不对（少算一个字符），</para>
	/// <para>列表就会按空前缀排序，结果是 System 排在 Template 前面。</para>
	/// </summary>
	[TestClass]
	public class TemplateCompletionOrderingTests
	{
		[TestMethod]
		public void 输入tem时以tem开头的项排在前面()
		{
			// Template 以 tem 开头，System 中 tem 出现在中间，
			// 因此 Template 必须排在 System 前面
			string text = "@{ var Template = 1; var orders = 2; tem }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("tem }", StringComparison.Ordinal) + "tem".Length;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			int template = IndexOf(result, "Template");
			int system = IndexOf(result, "System");

			Assert.IsTrue(template >= 0, "补全列表中没有 Template");
			Assert.IsTrue(system >= 0, "补全列表中没有 System");
			Assert.IsTrue(template < system,
				"以正在输入的内容开头的 Template 应该排在 System 前面，实际顺序：" + Join(result.Items));
		}

		[TestMethod]
		public void 没有正在输入的内容时按名称排序()
		{
			// 不输入任何内容时，列表按名称排序：System 在 Template 前面。
			// 这一条是为了说明：输入 tem 之后顺序发生变化，确实是按正在输入的内容排序的
			string text = "@{ var Template = 1; var orders = 2;  }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf(" }", StringComparison.Ordinal);

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			int template = IndexOf(result, "Template");
			int system = IndexOf(result, "System");

			Assert.IsTrue(template >= 0, "补全列表中没有 Template");
			Assert.IsTrue(system >= 0, "补全列表中没有 System");
			Assert.IsTrue(system < template,
				"没有正在输入的内容时 System 应该排在 Template 前面，实际顺序：" + Join(result.Items));
		}

		[TestMethod]
		public void 编辑器还没有移动光标时补全顺序与直接查询一致()
		{
			// 模拟编辑器中的输入：文本变化时编辑器还没有移动光标，
			// 补全查询的位置必须修正到刚输入的字符之后，
			// 否则得到的顺序与直接查询「正在输入的内容」的结果不同
			string baseText = "@{ var Template = 1; var orders = 2;  }";
			int baseCaret = baseText.IndexOf(" }", StringComparison.Ordinal);

			// 直接查询：正在输入的内容是 "tem"
			var expected = TemplateCompletionEngine.GetCompletions(
				TemplateDocument.Parse(baseText.Substring(0, baseCaret) + "tem" + baseText.Substring(baseCaret)),
				baseCaret + 3);
			string expectedOrder = Join(expected.Items);

			// 模拟编辑器：文本变化时光标还停在刚输入的字符上
			string typed = baseText.Substring(0, baseCaret) + "tem" + baseText.Substring(baseCaret);
			int triggerPosition = baseCaret + 2;
			int effectiveCaret = TemplateCompletionEngine.GetEffectiveCaret(typed, triggerPosition,
				triggerPosition, 'm', false);
			Assert.AreEqual(baseCaret + 3, effectiveCaret, "补全位置应该停在刚输入的字符之后");

			var actual = TemplateCompletionEngine.GetCompletions(TemplateDocument.Parse(typed), effectiveCaret);
			Assert.AreEqual(expectedOrder, Join(actual.Items),
				"编辑器中输入得到的补全顺序与直接查询不一致");
		}
	}
}
