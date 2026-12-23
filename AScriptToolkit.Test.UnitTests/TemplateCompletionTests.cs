using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 模板补全、悬停相关测试
	/// </summary>
	[TestClass]
	public class TemplateCompletionTests
	{
		[TestMethod]
		public void 补全列表中包含LINQ查询语法的关键字()
		{
			string text = "@{  }";
			var document = TemplateDocument.Parse(text);
			var result = TemplateCompletionEngine.GetCompletions(document, 3);
			string[] keywords = new string[] { "select", "where", "orderby", "join", "group", "ascending", "descending", "on", "equals", "by", "into" };
			foreach (string keyword in keywords)
			{
				Assert.IsTrue(HasItem(result, keyword), "补全列表中没有 " + keyword);
			}
		}

		[TestMethod]
		public void LINQ关键字没有说明文字因此不提供悬停提示()
		{
			string text = "@{ var r = from x in list where x > 1 select x; }";
			var document = TemplateDocument.Parse(text);
			int position = document.Text.IndexOf("select", StringComparison.Ordinal);
			var hover = TemplateHover.GetHover(document, position + 1);
			Assert.IsNull(hover);
		}

		[TestMethod]
		public void from之后是变量名不弹补全列表()
		{
			// from 之后是变量名的位置：不弹补全列表
			string fromText = "@{ var r = from  }";
			var fromDocument = TemplateDocument.Parse(fromText);
			int fromCaret = fromText.IndexOf("from ") + "from ".Length;
			var fromResult = TemplateCompletionEngine.GetCompletions(fromDocument, fromCaret);
			Assert.AreEqual(0, fromResult.Items.Count);

			// 变量名已经写了一半，光标在变量名中：同样不弹补全列表
			string halfText = "@{ var r = from x  }";
			var halfDocument = TemplateDocument.Parse(halfText);
			int halfCaret = halfText.IndexOf("from x") + "from x".Length;
			var halfResult = TemplateCompletionEngine.GetCompletions(halfDocument, halfCaret);
			Assert.AreEqual(0, halfResult.Items.Count);

			// 查询的后续子句中补全范围变量
			string whereText = "@{ var r = from x in list where  }";
			var whereDocument = TemplateDocument.Parse(whereText);
			int whereCaret = whereText.IndexOf("where ") + "where ".Length;
			var whereResult = TemplateCompletionEngine.GetCompletions(whereDocument, whereCaret);
			Assert.IsTrue(HasItem(whereResult, "x"), "补全列表中没有 x");

			// 全局的补全列表中没有范围变量
			string globalText = "@{  }";
			var globalDocument = TemplateDocument.Parse(globalText);
			var globalResult = TemplateCompletionEngine.GetCompletions(globalDocument, 3);
			Assert.IsFalse(HasItem(globalResult, "x"), "补全列表中有 x");
		}

		[TestMethod]
		public void 查询结束后范围变量不再出现在全局补全列表中且类型能自动推导()
		{
			string text = "@{ var list = new System.Collections.Generic.List<int>(); var r = from x in list where x > 0 select x; var s = 1;  }";
			var document = TemplateDocument.Parse(text);

			// 查询结束后，全局补全列表中没有范围变量
			int caret = text.IndexOf("var s = 1;") + "var s = 1; ".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsFalse(HasItem(result, "x"), "补全列表中有 x");

			// 查询中能补全范围变量，并且给出类型
			int whereCaret = text.IndexOf("where ") + "where ".Length;
			var whereResult = TemplateCompletionEngine.GetCompletions(document, whereCaret);
			Assert.IsTrue(HasItem(whereResult, "x"), "补全列表中没有 x");
			StringAssert.Contains(GetDescription(whereResult, "x"), "int");

			// 悬停范围变量给出类型
			int hoverPosition = text.IndexOf("from x") + "from ".Length;
			var hover = TemplateHover.GetHover(document, hoverPosition);
			Assert.IsNotNull(hover);
			StringAssert.Contains(hover.Description, "int");
		}

		[TestMethod]
		public void 补全列表按匹配起始下标匹配数大小写字符串排序()
		{
			// 匹配起始下标优先，其次匹配数，其次大小写一致，最后按字符串排序
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("aOrder", "aOrder", null, TemplateCompletionKind.Variable),
				new TemplateCompletionEntry("Order", "Order", null, TemplateCompletionKind.Type),
				new TemplateCompletionEntry("order", "order", null, TemplateCompletionKind.Variable),
				new TemplateCompletionEntry("OrderX", "OrderX", null, TemplateCompletionKind.Type),
				new TemplateCompletionEntry("zzz", "zzz", null, TemplateCompletionKind.Variable),
			};
			TemplateCompletionEngine.SortItems(items, "or");
			Assert.AreEqual("order,Order,OrderX,aOrder,zzz", Join(items));
		}

		[TestMethod]
		public void 连续匹配多的补全项排在前面()
		{
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("aXb", "aXb", null, TemplateCompletionKind.Variable),
				new TemplateCompletionEntry("ab", "ab", null, TemplateCompletionKind.Type),
			};
			TemplateCompletionEngine.SortItems(items, "ab");
			Assert.AreEqual("ab,aXb", Join(items));
		}

		[TestMethod]
		public void 没有正在输入的内容时按字符串排序()
		{
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("b", "b", null, TemplateCompletionKind.Variable),
				new TemplateCompletionEntry("a", "a", null, TemplateCompletionKind.Type),
			};
			TemplateCompletionEngine.SortItems(items, "");
			Assert.AreEqual("a,b", Join(items));
		}

		[TestMethod]
		public void 补全列表中大小写一致的项排在前面()
		{
			string text = "@{ var orders = 1; var Order = 2; Ord }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("Ord ") + "Ord".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			int orderIndex = IndexOf(result, "Order");
			int ordersIndex = IndexOf(result, "orders");
			Assert.IsTrue(orderIndex >= 0 && ordersIndex >= 0, "补全列表中缺少 Order 或 orders");
			Assert.IsTrue(orderIndex < ordersIndex, "Order 的序号 " + orderIndex + "，orders 的序号 " + ordersIndex);
		}

		[TestMethod]
		public void 以数字结尾的标识符之后的点号同样能补全成员()
		{
			string sbText = "@{ var sb2 = new System.Text.StringBuilder(); sb2. }";
			var sbDocument = TemplateDocument.Parse(sbText);
			int caret = sbText.IndexOf("sb2.", StringComparison.Ordinal) + 4;
			var result = TemplateCompletionEngine.GetCompletions(sbDocument, caret);
			Assert.IsTrue(HasItem(result, "Append"), "补全列表中没有 Append");
		}

		[TestMethod]
		public void 已using命名空间中的扩展方法出现在变量的点号补全列表中()
		{
			string text = "@using System.Linq;\n@{ var list = new List<int>(); list. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("list.", StringComparison.Ordinal) + "list.".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "OrderBy"), "补全列表中没有 OrderBy");
			Assert.IsTrue(HasItem(result, "Where"), "补全列表中没有 Where");
			Assert.IsTrue(HasItem(result, "Select"), "补全列表中没有 Select");
			Assert.IsTrue(HasItem(result, "Add"), "补全列表中没有 Add");
		}
	}
}
