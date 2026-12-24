using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>补全查询时使用的光标位置</para>
	/// <para>编辑器在文本变化的过程中还没有移动光标，触发位置也正好落在刚输入的字符上，</para>
	/// <para>此时按光标位置算出来的「正在输入的内容」少一个字符，</para>
	/// <para>补全列表的顺序就会停留在上一个前缀上</para>
	/// </summary>
	[TestClass]
	public class TemplateEffectiveCaretTests
	{
		[TestMethod]
		public void 输入字符时编辑器还没有移动光标则补全位置在刚输入的字符之后()
		{
			// 文本 "@{ t"，刚输入的 't' 在下标 3 处，编辑器给出的光标还停在 3
			string text = "@{ t";
			int caret = TemplateCompletionEngine.GetEffectiveCaret(text, 3, 3, 't', false);
			Assert.AreEqual(4, caret, "补全位置应该停在刚输入的字符之后");
		}

		[TestMethod]
		public void 编辑器已经移动光标时补全位置就是光标位置()
		{
			// 文本 "@{ te"，编辑器给出的光标已经在 5
			string text = "@{ te";
			int caret = TemplateCompletionEngine.GetEffectiveCaret(text, 5, 4, 'e', false);
			Assert.AreEqual(5, caret, "补全位置应该就是光标位置");
		}

		[TestMethod]
		public void 删除字符时补全位置是被删除字符的位置()
		{
			// 删除 "te" 中的 'e'：删除之后光标停在被删除字符的位置 4
			string text = "@{ t";
			int caret = TemplateCompletionEngine.GetEffectiveCaret(text, 4, 4, '\0', true);
			Assert.AreEqual(4, caret, "补全位置应该是被删除字符的位置");
		}

		[TestMethod]
		public void 主动触发补全时补全位置就是光标位置()
		{
			// Ctrl+Space 与自行重新计算：触发字符是 '\0'，直接用光标位置
			string text = "@{ tem";
			int caret = TemplateCompletionEngine.GetEffectiveCaret(text, 5, 3, '\0', false);
			Assert.AreEqual(5, caret, "补全位置应该就是光标位置");
		}

		[TestMethod]
		public void 连续输入相同字符时补全位置仍然正确()
		{
			// 文本 "@{ aa"，第二次输入的 'a' 在下标 4 处，编辑器给出的光标还停在 4
			string text = "@{ aa";
			int caret = TemplateCompletionEngine.GetEffectiveCaret(text, 4, 4, 'a', false);
			Assert.AreEqual(5, caret, "补全位置应该停在刚输入的字符之后");
		}

		[TestMethod]
		public void 删除之后重新输入得到与第一次输入相同的补全顺序()
		{
			// 输入 tem、删除、再输入 s、再删除、再输入 tem，
			// 补全列表的顺序必须与第一次输入 tem 时完全相同
			string baseText = "@{ var orders = 1; var Order = 2; }";
			int baseCaret = baseText.IndexOf(" }", StringComparison.Ordinal);

			var first = new EditorSimulator(baseText, baseCaret);
			first.Type("Ord");
			string firstOrder = GetCompletionOrder(first.Text, first.Caret);
			Assert.IsTrue(firstOrder.Length > 0, "补全列表是空的");

			var second = new EditorSimulator(baseText, baseCaret);
			second.Type("Ord");
			second.Backspace();
			second.Type("x");
			second.Backspace();
			second.Type("d");
			string secondOrder = GetCompletionOrder(second.Text, second.Caret);

			Assert.AreEqual(firstOrder, secondOrder, "删除之后重新输入得到了不同的补全顺序");
		}

		[TestMethod]
		public void 按文本变化计算补全位置时停在刚输入的字符之后()
		{
			// 变化之前 "@{ t"，变化之后 "@{ te"，刚输入的 'e' 在下标 4 处
			int caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ t", "@{ te", 4, 'e', false);
			Assert.AreEqual(5, caret, "补全位置应该停在刚输入的字符之后");
		}

		[TestMethod]
		public void 按文本变化计算补全位置时不受光标位置影响()
		{
			// 编辑器还没有移动光标（光标还停在刚输入的字符上）
			int caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ t", "@{ te", 4, 'e', false);
			Assert.AreEqual(5, caret, "补全位置应该停在刚输入的字符之后");

			// 编辑器已经移动光标（光标在刚输入的字符之后）
			caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ t", "@{ te", 5, 'e', false);
			Assert.AreEqual(5, caret, "补全位置应该停在刚输入的字符之后");
		}

		[TestMethod]
		public void 按文本变化计算补全位置时连续输入相同字符也正确()
		{
			// "@{ a" -> "@{ aa"：刚输入的第二个 'a' 在下标 4 处，
			// 后面恰好还有一个 'a' 时也不能算错位置
			int caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ a", "@{ aa", 4, 'a', false);
			Assert.AreEqual(5, caret, "补全位置应该停在刚输入的字符之后");

			// "@{ aa" -> "@{ aaa"
			caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ aa", "@{ aaa", 5, 'a', false);
			Assert.AreEqual(6, caret, "补全位置应该停在刚输入的字符之后");
		}

		[TestMethod]
		public void 按文本变化计算补全位置时删除字符停在被删除字符的位置()
		{
			// "@{ te" -> "@{ t"：被删除的 'e' 在下标 4 处
			int caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ te", "@{ t", 4, '\0', true);
			Assert.AreEqual(4, caret, "补全位置应该是被删除字符的位置");

			// 编辑器已经移动光标（光标在 3）
			caret = TemplateCompletionEngine.GetEffectiveCaretByChange("@{ te", "@{ t", 3, '\0', true);
			Assert.AreEqual(4, caret, "补全位置应该是被删除字符的位置");
		}

		[TestMethod]
		public void 按文本变化计算补全位置时没有变化之前的文本则按光标位置计算()
		{
			int caret = TemplateCompletionEngine.GetEffectiveCaretByChange(null, "@{ te", 5, 'e', false);
			Assert.AreEqual(5, caret, "补全位置应该就是光标位置");
		}

		[TestMethod]
		public void 输入过程中正在输入的内容始终正确()
		{
			// 每输入一个字符，正在输入的内容都要包含刚输入的字符，
			// 否则补全列表会按上一个前缀排序
			string baseText = "@{ var orders = 1; var Order = 2; }";
			int baseCaret = baseText.IndexOf(" }", StringComparison.Ordinal);

			var simulator = new EditorSimulator(baseText, baseCaret);
			simulator.Type("O");
			Assert.AreEqual("O", GetTypedPrefix(simulator.Text, simulator.Caret));

			simulator.Type("r");
			Assert.AreEqual("Or", GetTypedPrefix(simulator.Text, simulator.Caret));

			simulator.Type("d");
			Assert.AreEqual("Ord", GetTypedPrefix(simulator.Text, simulator.Caret));

			// 删除最后一个字符
			simulator.Backspace();
			Assert.AreEqual("Or", GetTypedPrefix(simulator.Text, simulator.Caret));

			// 重新输入最后一个字符
			simulator.Type("d");
			Assert.AreEqual("Ord", GetTypedPrefix(simulator.Text, simulator.Caret));
		}

		private static string GetTypedPrefix(string text, int caret)
		{
			var document = TemplateDocument.Parse(text);
			return TemplateCompletionEngine.GetTypedPrefix(document, caret);
		}

		private static string GetCompletionOrder(string text, int caret)
		{
			var document = TemplateDocument.Parse(text);
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			return Join(result.Items);
		}

		/// <summary>
		/// <para>模拟编辑器中的输入与删除</para>
		/// <para>编辑器在文本变化的过程中还没有移动光标，触发位置落在刚输入的字符上，</para>
		/// <para>因此每次输入、删除之后都要按补全引擎的规则修正光标位置</para>
		/// </summary>
		private sealed class EditorSimulator
		{
			public string Text { get; private set; }

			public int Caret { get; private set; }

			public EditorSimulator(string text, int caret)
			{
				this.Text = text;
				this.Caret = caret;
			}

			public void Type(string text)
			{
				foreach (char c in text) Type(c);
			}

			public void Type(char typedChar)
			{
				int triggerPosition = this.Caret;
				this.Text = this.Text.Insert(this.Caret, typedChar.ToString());
				// 编辑器还没有移动光标，光标还停在刚输入的字符上
				int staleCaret = this.Caret;
				this.Caret = TemplateCompletionEngine.GetEffectiveCaret(this.Text, staleCaret,
					triggerPosition, typedChar, false);
			}

			public void Backspace()
			{
				if (this.Caret <= 0) return;
				int triggerPosition = this.Caret - 1;
				this.Text = this.Text.Remove(this.Caret - 1, 1);
				// 删除之后光标停在被删除字符的位置上
				int staleCaret = this.Caret - 1;
				this.Caret = TemplateCompletionEngine.GetEffectiveCaret(this.Text, staleCaret,
					triggerPosition, '\0', true);
			}
		}
	}
}
