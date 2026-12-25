using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 字面量（字符串、数字）的成员补全与悬停提示
	/// </summary>
	[TestClass]
	public class TemplateLiteralMemberTests
	{
		[TestMethod]
		public void 字符串字面量后面补全成员()
		{
			string text = "@{ var s = \"abc\".Len; }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("Len", StringComparison.Ordinal) + 3;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "Length"), "补全列表中没有 Length");
		}

		[TestMethod]
		public void 数字字面量后面补全成员()
		{
			string text = "@{ var n = 10.ToS; }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("ToS", StringComparison.Ordinal) + 3;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
		}

		[TestMethod]
		public void 数字后面只有小数点时不补全()
		{
			// 10. 可能是小数，也可能是成员访问，此时不给提示
			string text = "@10.";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.AreEqual(0, result.Items.Count, "不应该有补全列表");
		}

		[TestMethod]
		public void 数字后面跟着分号时不补全成员()
		{
			// 10.; 不是成员访问，不补全数字的成员
			string text = "@{ var n = 10.; }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("10.", StringComparison.Ordinal) + 2;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsFalse(HasItem(result, "ToString"), "补全列表中有 ToString");
		}

		[TestMethod]
		public void 带后缀的数字字面量后面补全成员()
		{
			// 10m 是 decimal、10f 是 float、10L 是 long
			string[] texts = new string[] { "@10m.T", "@10f.T", "@10L.T", "@1.5m.T" };
			foreach (string text in texts)
			{
				var document = TemplateDocument.Parse(text);
				int caret = text.Length;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);

				Assert.IsTrue(HasItem(result, "ToString"), text + " 的补全列表中没有 ToString");
			}
		}

		[TestMethod]
		public void 字符串字面量内部不提供悬停提示()
		{
			// 字符串中的内容只是文本，不是代码
			string text = "@{ var abc = 10; 'abc' }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("'abc'", StringComparison.Ordinal) + 2;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNull(hover, "字符串字面量内部不应该有悬停提示");
		}

		[TestMethod]
		public void 脚本行中的字符串字面量内部不提供悬停提示()
		{
			// 整个脚本行就是一个字符串字面量，其中的内容不是代码
			string text = "@'\"abc\".Length'";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 3;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNull(hover, "字符串字面量内部不应该有悬停提示");
		}

		[TestMethod]
		public void 字符串字面量的成员能悬停提示()
		{
			string text = "@{ var length = \"abc\".Length; }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 5;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(属性) int string.Length", hover.Description, "悬停提示不正确");
		}

		[TestMethod]
		public void 单引号字符串字面量的成员能悬停提示()
		{
			string text = "@{ var length = 'abc'.Length; }";
			var document = TemplateDocument.Parse(text);
			int position = text.Length - 5;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(属性) int string.Length", hover.Description, "悬停提示不正确");
		}

		[TestMethod]
		public void 数字字面量的成员能悬停提示()
		{
			string text = "@{ var s = 10.ToString(); }";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("ToString", StringComparison.Ordinal) + 2;

			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "没有悬停提示");
			Assert.AreEqual("(方法) string int.ToString", hover.Description, "悬停提示不正确");
		}

		[TestMethod]
		public void 字符串字面量成员的变量类型能推断出来()
		{
			// var length = "abc".Length; 中 length 的类型是 int
			string text = "@{ var length = \"abc\".Length; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScriptVariableScanner.ScanDocument(document,
				document.FindRegion(10), document.FindRegion(10).ContentLength);

			Assert.AreEqual("int", FindVariable(variables, "length").TypeName, "length 的类型不正确");
		}

		[TestMethod]
		public void 单引号字符串字面量成员的变量类型能推断出来()
		{
			// var length = 'abc'.Length; 中 length 的类型是 int
			string text = "@{ var length = 'abc'.Length; }";
			var document = TemplateDocument.Parse(text);
			List<ScriptVariable> variables = ScriptVariableScanner.ScanDocument(document,
				document.FindRegion(10), document.FindRegion(10).ContentLength);

			Assert.AreEqual("int", FindVariable(variables, "length").TypeName, "length 的类型不正确");
		}

		private static bool HasItem(TemplateCompletionResult result, string name)
		{
			foreach (TemplateCompletionEntry item in result.Items)
			{
				if (string.Equals(item.DisplayText, name, StringComparison.Ordinal)) return true;
				if (string.Equals(item.FilterText, name, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static ScriptVariable FindVariable(List<ScriptVariable> variables, string name)
		{
			foreach (ScriptVariable variable in variables)
			{
				if (string.Equals(variable.Name, name, StringComparison.Ordinal)) return variable;
			}
			return null;
		}
	}
}
