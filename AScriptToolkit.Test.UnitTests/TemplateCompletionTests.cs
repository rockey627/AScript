using AScriptToolkit.TemplateLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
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
		public void 范围变量的成员能补全()
		{
			// from x in list 中的 x 是范围变量（元素类型是 string），x. 之后要能补全它的成员
			string text = "@{ var list = new System.Collections.Generic.List<string>(); var r = from x in list where x. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("x.") + "x.".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Length"), "补全列表中没有 Length");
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

		[TestMethod]
		public void 删除之后重新输入时补全列表按新的前缀排序()
		{
			// 编辑器只会过滤已经显示的补全列表，不会重新查询补全源，
			// 因此删除字符之后列表的顺序会停留在删除之前的状态，
			// 这时必须按新的前缀重新查询一次
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("System", "System", null, TemplateCompletionKind.Namespace),
				new TemplateCompletionEntry("Template", "Template", null, TemplateCompletionKind.Type),
			};

			// 正在输入 tem：匹配到的项排在前面
			TemplateCompletionEngine.SortItems(items, "tem");
			Assert.AreEqual("Template,System", Join(items));

			// 删除到空（没有正在输入的内容）：按字符串排序
			TemplateCompletionEngine.SortItems(items, "");
			Assert.AreEqual("System,Template", Join(items));
		}

		[TestMethod]
		public void 输入标识符字符时补全列表要重新计算()
		{
			// 补全列表没有显示时不需要重新计算
			Assert.IsFalse(TemplateCompletionEngine.ShouldRecomputeOnTypedChar('t', false));
			// 补全列表正在显示时，标识符字符要重新计算
			Assert.IsTrue(TemplateCompletionEngine.ShouldRecomputeOnTypedChar('t', true));
			Assert.IsTrue(TemplateCompletionEngine.ShouldRecomputeOnTypedChar('_', true));
			Assert.IsTrue(TemplateCompletionEngine.ShouldRecomputeOnTypedChar('1', true));
			// 结束补全的字符不需要重新计算
			Assert.IsFalse(TemplateCompletionEngine.ShouldRecomputeOnTypedChar(' ', true));
			Assert.IsFalse(TemplateCompletionEngine.ShouldRecomputeOnTypedChar('.', true));
			Assert.IsFalse(TemplateCompletionEngine.ShouldRecomputeOnTypedChar('\0', true));
		}

		[TestMethod]
		public void 补全列表的排序文字保留补全引擎给出的顺序()
		{
			// 编辑器按排序文字排列补全列表：序号前缀必须保留补全引擎的顺序，
			// 否则输入、删除字符之后列表的顺序就会乱掉
			var items = new List<TemplateCompletionEntry>
			{
				new TemplateCompletionEntry("Template", "Template", null, TemplateCompletionKind.Type),
				new TemplateCompletionEntry("System", "System", null, TemplateCompletionKind.Namespace),
				new TemplateCompletionEntry("Test", "Test", null, TemplateCompletionKind.Type),
			};

			var sortTexts = new List<string>();
			for (int i = 0; i < items.Count; i++)
			{
				sortTexts.Add(TemplateCompletionEngine.GetSortText(i, items[i].DisplayText));
			}

			var sorted = new List<string>(sortTexts);
			sorted.Sort(StringComparer.Ordinal);
			CollectionAssert.AreEqual(sortTexts, sorted, "按排序文字排序之后顺序变了");
		}

		[TestMethod]
		public void 同样的输入总是得到同样的补全顺序()
		{
			// 补全列表的顺序只由当前输入的内容决定：
			// 输入 tem、删除、再输入 tem，顺序必须与第一次输入 tem 时相同
			string text = "@{ var list = new List<int>(); list.Tem }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("Tem", StringComparison.Ordinal) + 3;

			var first = TemplateCompletionEngine.GetCompletions(document, caret);
			var second = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.AreEqual(Join(first.Items), Join(second.Items), "同样的输入得到了不同的补全顺序");
			Assert.IsTrue(first.Items.Count > 0, "补全列表是空的");
		}

		[TestMethod]
		public void Test15_Order1()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = @"@{ 
	var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
	list2.OrderBy(a=>a.A
}";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("a=>a.A", StringComparison.Ordinal) + "a=>a.A".Length;

				var first = TemplateCompletionEngine.GetCompletions(document, caret);
				var second = TemplateCompletionEngine.GetCompletions(document, caret);

				Assert.AreEqual(Join(first.Items), Join(second.Items), "同样的输入得到了不同的补全顺序");
				Assert.IsTrue(first.Items.Count > 0, "补全列表是空的");
				Assert.AreEqual("Amount", first.Items[0].DisplayText);
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test15_Order2()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = @"@{ 
	var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""123""}, 
		new Order{ Amount = 5, OrderNo = ""13""}
	};
	list2.OrderBy(a=>a.Am
}";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("a=>a.Am", StringComparison.Ordinal) + "a=>a.Am".Length;

				var first = TemplateCompletionEngine.GetCompletions(document, caret);
				var second = TemplateCompletionEngine.GetCompletions(document, caret);

				Assert.AreEqual(Join(first.Items), Join(second.Items), "同样的输入得到了不同的补全顺序");
				Assert.IsTrue(first.Items.Count > 0, "补全列表是空的");
				Assert.AreEqual("Amount", first.Items[0].DisplayText);
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test15_Order3()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				string text = @"@{ 
	var o = new Order{Amount=1, OrderNo=""123""};
	o. }";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("o. }", StringComparison.Ordinal) + "o.".Length;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "OrderNo"), "补全列表中没有 OrderNo");
				Assert.IsTrue(HasItem(result, "Amount"), "补全列表中没有 Amount");
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
				Assert.IsTrue(HasItem(result, "GetHashCode"), "补全列表中没有 GetHashCode");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test16_New1()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				// 四个引号：字符串中的内容是两个引号（空字符串）
				string text = @"@{
	var order = new Order{Amount=1, OrderNo=""""};
	var t = new { ord }
}";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("new { ord", StringComparison.Ordinal) + 8;

				var first = TemplateCompletionEngine.GetCompletions(document, caret);
				var second = TemplateCompletionEngine.GetCompletions(document, caret);

				Assert.AreEqual(Join(first.Items), Join(second.Items), "同样的输入得到了不同的补全顺序");
				Assert.IsTrue(first.Items.Count > 0, "补全列表是空的");
				Assert.AreEqual("order", first.Items[0].DisplayText);
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test16_New2()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				// 四个引号：字符串中的内容是两个引号（空字符串）
				string text = @"@{
	var o = new Order{Amount=1, OrderNo=""""};
	var t = new { o.Order }
}";
				var document = TemplateDocument.Parse(text);
				int caret = text.IndexOf("o.Order", StringComparison.Ordinal) + 5;

				var first = TemplateCompletionEngine.GetCompletions(document, caret);
				var second = TemplateCompletionEngine.GetCompletions(document, caret);

				Assert.AreEqual(Join(first.Items), Join(second.Items), "同样的输入得到了不同的补全顺序");
				Assert.IsTrue(first.Items.Count > 0, "补全列表是空的");
				Assert.AreEqual("OrderNo", first.Items[0].DisplayText);
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test17_Console()
		{
			string text = "@{ C }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("C") + 1;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Console"), "补全列表中没有 Console");
		}

		[TestMethod]
		public void Test18_Anonymous()
		{
			string text = "@{ var a = new { Age = 18 }; a.Ag }";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length - 2;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Age"), "补全列表中没有 Age");
		}

		[TestMethod]
		public void Test19_Anonymous()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				// 四个引号：字符串中的内容是两个引号（空字符串）
				string text = @"@{
	var o = new Order{Amount=1, OrderNo=""""};
	var t = new { o.OrderNo };
	t.Order }";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length - 2;

				var first = TemplateCompletionEngine.GetCompletions(document, caret);
				var second = TemplateCompletionEngine.GetCompletions(document, caret);

				Assert.AreEqual(Join(first.Items), Join(second.Items), "同样的输入得到了不同的补全顺序");
				Assert.IsTrue(first.Items.Count > 0, "补全列表是空的");
				Assert.AreEqual("OrderNo", first.Items[0].DisplayText);
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test20_number()
		{
			string text = "@10.";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(result.Items.Count == 0, "不应该有补全列表");
		}

		[TestMethod]
		public void Test20_number2()
		{
			string text = "@10.T";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
		}

		[TestMethod]
		public void Test20_number3()
		{
			{
				string text = "@10m.T";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
			}

			{
				string text = "@10f.T";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
			}

			{
				string text = "@10L.T";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
			}

			{
				string text = "@10d.T";
				var document = TemplateDocument.Parse(text);
				int caret = text.Length;
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
			}
		}

		[TestMethod]
		public void Test21_x()
		{
			string text = "@{x}";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length - 1;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Exception"), "补全列表中没有 OrderNo");
		}

		[TestMethod]
		public void Test22_number()
		{
			string text = "@{1}";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length - 1;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(result.Items.Count == 0, "数字后面不应该有补全列表");
		}

		[TestMethod]
		public void Test23_linq_anonymouse()
		{
			string text = @"@{
var list = new List<int>();
var q = from a in list select new { Age = a, Name = """" };
var result = from a in q select a. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length - 2;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Age"), "没有Age补全项");
			Assert.IsTrue(HasItem(result, "ToString"), "没有ToString补全项");
		}

		[TestMethod]
		public void Test24_linq_select_anonymouse()
		{
			string text = @"@{
var list = new List<int>();
var q = from a in list select new { Age = a, Name = """" };
var result = from item in q select new { it }";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length - 2;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "item"), "没有item补全项");
		}

		[TestMethod]
		public void Test25()
		{
			// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
			string text = @"
@{
var list = new List<int>();
var query1 = list.Select(a=> new { Age = a, Name="""" });
var result = query1.Where(item=>item);}";
			var document = TemplateDocument.Parse(text);

			int caret = text.Length - 3;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.AreEqual("item", result.Items[0].DisplayText, "第1项不是item补全项");
			StringAssert.Contains(result.Items[0].Description, "(局部变量) 'a item");
			StringAssert.Contains(result.Items[0].Description, "'a 是 new { int Age, string Name }");
		}

		[TestMethod]
		public void Test26()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
var q = from c in list2
		where c.ProductCount > 3
		orderby c.Amount descending
		select new { c.OrderNo, c.Amount, Tot=c.Amount };
var r5 = q.Where(a=>a);}";
				var document = TemplateDocument.Parse(text);

				int caret = text.Length - 3;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.AreEqual("a", result.Items[0].DisplayText, "第1项不是a补全项");
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) 'a a");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { string OrderNo, decimal Amount, decimal Tot }");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test26_2()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
var r4 = list2.Where(a=>a.Amount>5 && a.OrderNo=="""");
var q = from c in list2
		where c.ProductCount > 3
		orderby c.Amount descending
		select new { c.OrderNo, c.Amount, Tot=c.Amount };
var r5 = q.Where(a=>a);}";
				var document = TemplateDocument.Parse(text);

				int caret = text.Length - 3;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.AreEqual("a", result.Items[0].DisplayText, "第1项不是a补全项");
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) 'a a");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { string OrderNo, decimal Amount, decimal Tot }");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test26_3()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
var r4 = list2.Where(a1=>a1.Amount>5 && a1.OrderNo=="""");
var q = from c in list2
		where c.ProductCount > 3
		orderby c.Amount descending
		select new { c.OrderNo, c.Amount, Tot=c.Amount };
var r5 = q.Where(a=>a);}";
				var document = TemplateDocument.Parse(text);

				int caret = text.Length - 3;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.AreEqual("a", result.Items[0].DisplayText, "第1项不是a补全项");
				Console.WriteLine(result.Items[0].Description);
				StringAssert.Contains(result.Items[0].Description, "(局部变量) 'a a");
				StringAssert.Contains(result.Items[0].Description, "'a 是 new { string OrderNo, decimal Amount, decimal Tot }");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test27_1()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
var r4 = list2.Where(a=>a.Amount>5 && a.OrderNo=="""");
var q = from c in list2
		where c.ProductCount > 3
		orderby c.Amount descending
		select new { c.OrderNo, c.Amount, Tot=c.Amount };
var r5 = q.Where(a=>a.);}";
				var document = TemplateDocument.Parse(text);

				int caret = text.Length - 3;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "OrderNo"), "补全列表无OrderNo");
				Assert.IsTrue(HasItem(result, "Amount"), "补全列表无Amount");
				Assert.IsTrue(HasItem(result, "Tot"), "补全列表无Tot");
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表无ToString");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test27_2()
		{
			string directory = CreateSampleProject();
			try
			{
				string text = @"
@{
var list2 = new List<Order> { 
		new Order{Amount=1, OrderNo=""""}, 
		new Order{ Amount = 5, OrderNo = """"}
	};
var r4 = list2.Where(a1=>a1.Amount>5 && a1.OrderNo=="""");
var q = from c in list2
		where c.ProductCount > 3
		orderby c.Amount descending
		select new { c.OrderNo, c.Amount, Tot=c.Amount };
var r5 = q.Where(a=>a.);}";
				var document = TemplateDocument.Parse(text);

				int caret = text.Length - 3;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "OrderNo"), "补全列表无OrderNo");
				Assert.IsTrue(HasItem(result, "Amount"), "补全列表无Amount");
				Assert.IsTrue(HasItem(result, "Tot"), "补全列表无Tot");
				Assert.IsTrue(HasItem(result, "ToString"), "补全列表无ToString");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void Test28()
		{
			string text = @"@{
var list = new List<int>();
var q = list..Where(a=>a>0);
}";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("list.") + 5;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "AsQueryable"), "补全列表中没有 AsQueryable");
			Assert.IsTrue(HasItem(result, "Where"), "补全列表中没有 Where");
		}

		[TestMethod]
		public void Test28_2()
		{
			string text = @"@{
var list = new List<int>();
var q = list.As.Where(a=>a>0);
}";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf(".As.") + 3;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "AsQueryable"), "补全列表中没有 AsQueryable");
		}

		[TestMethod]
		public void Test29()
		{
			string text = "S@{ }";
			var document = TemplateDocument.Parse(text);
			int caret = 1;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count == 0, "不应该有补全列表");
		}

		[TestMethod]
		public void Test30_foreach()
		{
			string text = "@foreach(var a in s";
			var document = TemplateDocument.Parse(text);
			int caret = text.Length;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count > 0, "没有补全列表");
		}

		[TestMethod]
		public void 语句中定义变量时不提供补全()
		{
			// 语句级的变量声明（Order o = ...）仍然不弹出补全列表
			string text = "@{ Order o";
			var document = TemplateDocument.Parse(text);

			var result = TemplateCompletionEngine.GetCompletions(document, text.Length);

			Assert.AreEqual(0, result.Items.Count, "定义变量时不应该有补全列表");
		}

		[TestMethod]
		public void 光标在脚本内容起始处仍然提供补全()
		{
			// 光标紧跟在 @{ 之后，属于脚本内容，应该有补全列表
			string text = "@{ }";
			var document = TemplateDocument.Parse(text);
			int caret = 2;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count > 0, "应该有补全列表");
		}

		[TestMethod]
		public void Test29_2()
		{
			string text = "@{ }";
			var document = TemplateDocument.Parse(text);
			int caret = 0;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(result.Items.Count == 0, "不应该有补全列表");
		}

		[TestMethod]
		public void 可查询对象上补全的是可查询的扩展方法()
		{
			// IQueryable<int> 上补全出的 Where 是 Queryable 的那个
			string text = "@{ var list = new List<int>(); var queryable = list.AsQueryable(); var q = queryable. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("queryable.") + "queryable.".Length;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "Where"), "补全列表中没有 Where");
			StringAssert.Contains(GetDescription(result, "Where"), "IQueryable<int>");
		}

		[TestMethod]
		public void 成员名只写了一半时补全替换的是写了一半的名字()
		{
			// list.Wh| 中的 Wh 是写了一半的成员名，补全的内容替换它
			string text = "@{ var list = new List<int>(); var q = list.Wh.Where(a=>a>0); }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf(".Wh.") + 3;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "Where"), "补全列表中没有 Where");
			Assert.AreEqual(text.IndexOf("Wh"), result.ApplicableStart, "替换的位置不对");
			Assert.AreEqual(2, result.ApplicableLength, "替换的长度不对");
		}

		[TestMethod]
		public void 补全列表中包含匿名类型时拼接匿名类型的定义()
		{
			// 脚本中的字符串用单引号写，避免与逐字字符串的引号混淆
			string text = "@{ var list = new List<int>(); var query = from a in list select new { Age = a, Name = 'x' }; query. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("query.", StringComparison.Ordinal) + "query.".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);

			Assert.IsTrue(HasItem(result, "ToList"), "补全列表中没有 ToList");
			string description = GetDescription(result, "ToList");
			StringAssert.Contains(description, "'a 是 new { int Age, string Name }");
		}

		/// <summary>
		/// <para>lambda 参数的类型是匿名类型时，补全它的成员（匿名类型的属性）</para>
		/// </summary>
		[TestMethod]
		public void 匿名类型的lambda参数补全成员()
		{
			// 脚本中的字符串用单引号写，避免与逐字字符串的引号混淆
			string text = "@{ var list = new List<int>(); var query = list.Select(x=> new { Age = x, Name = 'x' }); var r = query.Where(item=>item.); }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("item.);", StringComparison.Ordinal) + "item.".Length;

			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "Age"), "补全列表中没有 Age");
			Assert.IsTrue(HasItem(result, "Name"), "补全列表中没有 Name");
			Assert.IsTrue(HasItem(result, "ToString"), "补全列表中没有 ToString");
		}

		/// <summary>
		/// <para>同名参数出现在多个 lambda 中时，按光标的位置确定参数的类型</para>
		/// <para>光标在前一个 lambda 中时，参数的类型是前一个 lambda 的类型</para>
		/// </summary>
		[TestMethod]
		public void 同名lambda参数按光标位置确定类型()
		{
			// Order 是项目自身的类型：与 VS 中一样，它来自项目里的源文件
			string directory = CreateSampleProject();
			try
			{
				// 注意：逐字字符串中 "" 表示一个引号，空字符串字面量要写成 """"
				string text = @"
@{
var list2 = new List<Order> {
	new Order{Amount=1, OrderNo=""""},
	new Order{ Amount = 5, OrderNo = """"}
};
var r4 = list2.Where(a=>a.Amount>5 && a.OrderNo=="""");
var q = from c in list2
	where c.ProductCount > 3
	orderby c.Amount descending
	select new { c.OrderNo, c.Amount, Tot=c.Amount };
var r5 = q.Where(a=>a);}";
				var document = TemplateDocument.Parse(text);

				// 光标在第一个 lambda 中：参数 a 的类型是 Order
				int caret = text.IndexOf("a=>a.Amount", StringComparison.Ordinal) + "a=>".Length;

				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsTrue(HasItem(result, "a"), "补全列表中没有 a");
				StringAssert.Contains(GetDescription(result, "a"), "(局部变量) Order a");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					if (Directory.Exists(directory)) Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录删除失败不影响测试结果
				}
			}
		}

		/// <summary>
		/// <para>LINQ 查询的范围变量（from item in query 中的 item）类型是匿名类型时，</para>
		/// <para>补全项的说明中要给出匿名类型的定义</para>
		/// </summary>
		[TestMethod]
		public void 补全列表中的匿名类型范围变量附带匿名类型的定义()
		{
			string text = "@{ var list = new List<int>(); var query = list.Select(x=> new { Age = x, Name = 'x' }); var r = from item in query select item.Age; }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("select item.Age", StringComparison.Ordinal) + "select ".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "item"), "补全列表中没有 item");
			string description = GetDescription(result, "item");
			StringAssert.Contains(description, "'a 是 new { int Age, string Name }");
		}

		/// <summary>
		/// <para>变量的类型中包含匿名类型时（例如 IEnumerable&lt;'a&gt;），</para>
		/// <para>补全项的说明中要给出匿名类型的定义</para>
		/// </summary>
		[TestMethod]
		public void 补全列表中元素是匿名类型的变量附带匿名类型的定义()
		{
			string text = "@{ var list = new List<int>(); var query = list.Select(x=> new { Age = x, Name = 'x' }); var r = from item in query select item.Age; }";
			var document = TemplateDocument.Parse(text);
			int caret = text.IndexOf("select item.Age", StringComparison.Ordinal) + "select ".Length;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "query"), "补全列表中没有 query");
			string description = GetDescription(result, "query");
			StringAssert.Contains(description, "'a 是 new { int Age, string Name }");
		}

		/// <summary>
		/// <para>准备一个临时的项目：其中有一个 Order 类</para>
		/// <para>项目中的类型在 VS 中来自项目本身，这里用源文件模拟</para>
		/// </summary>
		/// <returns>临时项目的目录</returns>
		private static string CreateSampleProject()
		{
			string directory = Path.Combine(Path.GetTempPath(),
				"AScriptToolkitHoverTest_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(directory);

			File.WriteAllText(Path.Combine(directory, "Sample.csproj"),
				"<Project Sdk=\"Microsoft.NET.Sdk\">"
				+ "<PropertyGroup>"
				+ "<TargetFramework>net472</TargetFramework>"
				+ "</PropertyGroup>"
				+ "</Project>");

			File.WriteAllText(Path.Combine(directory, "Order.cs"),
				"namespace Sample" + Environment.NewLine
				+ "{" + Environment.NewLine
				+ "	public class Order" + Environment.NewLine
				+ "	{" + Environment.NewLine
				+ "		public string OrderNo { get; set; }" + Environment.NewLine
				+ "		public decimal Amount { get; set; }" + Environment.NewLine
				+ "	}" + Environment.NewLine
				+ "}" + Environment.NewLine);

			// 模板文件属于该项目
			TemplateProjectInfo.SetDocumentPath(Path.Combine(directory, "sample.a3"));
			return directory;
		}

	}
}
