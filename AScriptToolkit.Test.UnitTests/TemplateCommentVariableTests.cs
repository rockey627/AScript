using System;
using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>注释中的代码不是脚本的一部分，不应该参与类型推断</para>
	/// <para>例如注释掉的 var b = new JsonDocument(); 不能影响同名变量的类型</para>
	/// </summary>
	[TestClass]
	public class TemplateCommentVariableTests
	{
		[TestMethod]
		public void 单行注释中的声明不影响变量的类型()
		{
			string text = @"@{
	//var b = new JsonDocument();
	var b = new List<int>();
	b
}";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("var b = new List", StringComparison.Ordinal) + "var ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "b没有悬停提示");
			Assert.AreEqual("(局部变量) List<int> b", hover.Description);
		}

		[TestMethod]
		public void 块注释中的声明不影响变量的类型()
		{
			string text = @"@{
	/*var b = new JsonDocument();*/
	var b = new List<int>();
	b
}";
			var document = TemplateDocument.Parse(text);
			int position = text.IndexOf("var b = new List", StringComparison.Ordinal) + "var ".Length;
			var hover = TemplateHover.GetHover(document, position);

			Assert.IsNotNull(hover, "b没有悬停提示");
			Assert.AreEqual("(局部变量) List<int> b", hover.Description);
		}

		[TestMethod]
		public void 注释中的声明不出现在补全列表中()
		{
			string text = @"@{
	//var bcommented = new JsonDocument();
	var b = new List<int>();
	b
}";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length - 1;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count > 0, "没有补全提示");
			foreach (var item in result.Items)
			{
				Assert.AreNotEqual("bcommented", item.DisplayText, "注释中的变量不应该出现在补全列表中");
			}
		}
	}
}
