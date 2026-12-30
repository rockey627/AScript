using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;
using static AScriptToolkit.Test.UnitTests.TemplateTestHelper;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 模板着色相关测试
	/// </summary>
	[TestClass]
	public class TemplateClassifierTests
	{
		[TestMethod]
		public void 查询表达式中的子句关键字按关键字着色()
		{
			string text = "@{ var r = from x in list where x > 1 select x; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindOf(document, "where", 1));
			Assert.AreEqual("Keyword", KindOf(document, "select", 1));
			Assert.AreEqual("Keyword", KindOf(document, "from", 1));
		}

		[TestMethod]
		public void 成员访问中的同名标识符不按关键字着色()
		{
			string text = "@{ var r = a.select; var g = a.Group; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreNotEqual("Keyword", KindOf(document, "select", 1));
			Assert.AreNotEqual("Keyword", KindOf(document, "Group", 1));
		}

		[TestMethod]
		public void 查询表达式之外不按关键字着色()
		{
			string text = "@{ var left = 1; var where = 2; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreNotEqual("Keyword", KindOf(document, "left", 1));
			Assert.AreNotEqual("Keyword", KindOf(document, "where", 1));
		}

		[TestMethod]
		public void 查询表达式跨越多个脚本行时后续行的子句关键字同样着色()
		{
			string text = "@var r = from x in list\n@where x > 1 select x;";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindOf(document, "where", 1));
			Assert.AreEqual("Keyword", KindOf(document, "select", 1));
		}

		[TestMethod]
		public void join_group_orderby等子句关键字按关键字着色()
		{
			string text = "@{ var r = from a in list join b in other on a.Id equals b.Id group a by a.Id orderby a.Id descending select a; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindOf(document, "join", 1));
			Assert.AreEqual("Keyword", KindOf(document, "on", 1));
			Assert.AreEqual("Keyword", KindOf(document, "equals", 1));
			Assert.AreEqual("Keyword", KindOf(document, "group", 1));
			Assert.AreEqual("Keyword", KindOf(document, "by", 1));
			Assert.AreEqual("Keyword", KindOf(document, "orderby", 1));
			Assert.AreEqual("Keyword", KindOf(document, "descending", 1));
		}

		[TestMethod]
		public void 查询表达式中范围变量之后的in按关键字着色()
		{
			string text = "@{ var r = from x in list where x > 1 select x; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindAt(document, text.IndexOf("x in list") + 2, 2));
		}

		[TestMethod]
		public void join子句中范围变量之后的in按关键字着色()
		{
			string text = "@{ var r = from a in list join b in other on a.Id equals b.Id select a; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Keyword", KindAt(document, text.IndexOf("b in other") + 2, 2));
		}

		[TestMethod]
		public void foreach中的in仍按控制流关键字着色()
		{
			string text = "@{ foreach (var x in list) { } }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("ControlKeyword", KindAt(document, text.IndexOf("x in list") + 2, 2));
		}

		[TestMethod]
		public void 控制流关键字按控制流关键字着色()
		{
			string text = "@{ if (a) { b = 1; } }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("ControlKeyword", KindOf(document, "if", 1));
		}

		[TestMethod]
		public void 方法参数按局部变量着色()
		{
			string text = "@{ int sum(int a1, int a2) { return a1 + a2; } }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "a1", 1));
			Assert.AreEqual("LocalVariable", KindOf(document, "a2", 1));
		}

		[TestMethod]
		public void 表达式体的方法参数按局部变量着色()
		{
			string text = "@{ int sum(int a1, int a2) => a1 + a2; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "a1", 1));
			Assert.AreEqual("LocalVariable", KindOf(document, "a2", 1));
		}

		[TestMethod]
		public void lambda参数按局部变量着色()
		{
			string text = "@{ var list = new List<int>(); list.ForEach(x => x); }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "x", 1));
			Assert.AreEqual("LocalVariable", KindOf(document, "x", 2));
		}

		[TestMethod]
		public void 框架中的类型名按类型着色()
		{
			string text = "@{ var t = DateTime.Now; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Type", KindOf(document, "DateTime", 1));
		}

		[TestMethod]
		public void 命名空间限定的类型名按类型着色()
		{
			string text = "@{ var t = System.Text.StringBuilder.Empty; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Type", KindOf(document, "StringBuilder", 1));
		}

		[TestMethod]
		public void 命名空间着色()
		{
			string text = "@{ using System.Text; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("<none>", KindOf(document, "System", 1));
			Assert.AreEqual("<none>", KindOf(document, "Text", 1));
		}

		[TestMethod]
		public void 命名空间着色2()
		{
			string text = "@{ var encod = System.Text.Encoding.UTF8; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("<none>", KindOf(document, "System", 1));
			Assert.AreEqual("<none>", KindOf(document, "Text", 1));
			Assert.AreEqual("Type", KindOf(document, "Encoding", 1));
			Assert.AreEqual("Field", KindOf(document, "UTF8", 1));
		}

		[TestMethod]
		public void 命名空间着色3()
		{
			string text = @"@{
var encod = System.Text.Encoding.UTF8;
Sys }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("<none>", KindOf(document, "System", 1));
			Assert.AreEqual("<none>", KindOf(document, "Text", 1));
			Assert.AreEqual("Type", KindOf(document, "Encoding", 1));
			Assert.AreEqual("Field", KindOf(document, "UTF8", 1));

			int caret = text.Length - 2;
			var result = TemplateCompletionEngine.GetCompletions(document, caret);
			Assert.IsTrue(HasItem(result, "System"), "补全列表中没有 System");

			Assert.AreEqual("<none>", KindOf(document, "System", 1));
			Assert.AreEqual("<none>", KindOf(document, "Text", 1));
			Assert.AreEqual("Type", KindOf(document, "Encoding", 1));
			Assert.AreEqual("Field", KindOf(document, "UTF8", 1));

			var document2 = TemplateDocument.Parse(text);
			Assert.AreEqual("<none>", KindOf(document2, "System", 1));
			Assert.AreEqual("<none>", KindOf(document2, "Text", 1));
			Assert.AreEqual("Type", KindOf(document2, "Encoding", 1));
			Assert.AreEqual("Field", KindOf(document2, "UTF8", 1));
		}

		[TestMethod]
		public void 脚本行中using引入的命名空间不按类型着色()
		{
			string text = "@using System.Text;";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("<none>", KindOf(document, "Text", 1));
		}

		[TestMethod]
		public void 嵌套类型的短名称不按类型着色()
		{
			// System.Net.Mime.MediaTypeNames.Text 是嵌套类型，Text 本身不是类型
			string text = "@{ var t = Text; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreNotEqual("Type", KindOf(document, "Text", 1));
		}

		[TestMethod]
		public void 类型的静态成员按字段着色()
		{
			string text = "@{ var t = DateTime.Now; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("Type", KindOf(document, "DateTime", 1));
			Assert.AreEqual("Field", KindOf(document, "Now", 1));
		}

		[TestMethod]
		public void 项目范围中的嵌套类型短名称不按类型着色()
		{
			// 有项目范围时，框架中的类型会合并进「短名称 → 类型」表，
			// 嵌套类型的短名称（System.Net.Mime.MediaTypeNames+Text）不能当作类型
			string directory = Path.Combine(Path.GetTempPath(),
				"AScriptToolkitClassifierTest_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(directory);
			File.WriteAllText(Path.Combine(directory, "Sample.csproj"),
				"<Project Sdk=\"Microsoft.NET.Sdk\">"
				+ "<PropertyGroup>"
				+ "<TargetFramework>net472</TargetFramework>"
				+ "</PropertyGroup>"
				+ "</Project>");
			try
			{
				TemplateProjectInfo.SetDocumentPath(Path.Combine(directory, "sample.a3"));

				string text = "@{ var t = Text; }";
				var document = TemplateDocument.Parse(text);
				Assert.AreNotEqual("Type", KindOf(document, "Text", 1));
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				try
				{
					Directory.Delete(directory, true);
				}
				catch (Exception)
				{
					// 临时目录清理失败不影响测试结果
				}
			}
		}

		[TestMethod]
		public void 与类型同名的局部变量按局部变量着色()
		{
			string text = "@{ var DateTime = 1; var t = DateTime; }";
			var document = TemplateDocument.Parse(text);
			Assert.AreEqual("LocalVariable", KindOf(document, "DateTime", 2));
		}

		/// <summary>
		/// <para>指定位置的着色分类</para>
		/// <para>按位置查找，避免按单词查找时把 join 单词里的 in 也算进去</para>
		/// </summary>
		private static string KindAt(TemplateDocument document, int position, int length)
		{
			var spans = TemplateClassifier.GetClassifications(document);
			foreach (var span in spans)
			{
				if (span.Start == position && span.Length == length) return span.Kind.ToString();
			}
			return "<none>";
		}
	}
}
