using System.Collections.Generic;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>智能提示（悬停、补全列表）中的着色</para>
	/// <para>说明文字中的类型名、关键字要单独成段，才能按类型、关键字着色</para>
	/// </summary>
	[TestClass]
	public class TemplateDescriptionTests
	{
		[TestMethod]
		public void 匿名类型的名字按类型着色()
		{
			var parts = TemplateDescription.Split("(局部变量) 'a p");

			Assert.IsTrue(HasPart(parts, "'a", TemplateDescriptionPartKind.Type), "'a 没有按类型着色");
		}

		[TestMethod]
		public void 匿名类型的属性的类型名按类型着色()
		{
			var parts = TemplateDescription.Split("(属性) int 'a.Age");

			Assert.IsTrue(HasPart(parts, "'a", TemplateDescriptionPartKind.Type), "'a 没有按类型着色");
			Assert.IsTrue(HasPart(parts, "int", TemplateDescriptionPartKind.Keyword), "int 没有按关键字着色");
			// 成员名不是类型
			Assert.IsFalse(HasPart(parts, "Age", TemplateDescriptionPartKind.Type), "Age 被当成了类型");
		}

		[TestMethod]
		public void 泛型中的匿名类型按类型着色()
		{
			var parts = TemplateDescription.Split("(局部变量) IEnumerable<'a> query");

			Assert.IsTrue(HasPart(parts, "'a", TemplateDescriptionPartKind.Type), "'a 没有按类型着色");
		}

		[TestMethod]
		public void 匿名类型的说明中的关键字与类型着色()
		{
			string description = "(属性) int 'a.Age\n'a 是 new { int Age, string Name }";
			var parts = TemplateDescription.Split(description);

			Assert.IsTrue(HasPart(parts, "new", TemplateDescriptionPartKind.Keyword), "new 没有按关键字着色");
			Assert.IsTrue(HasPart(parts, "int", TemplateDescriptionPartKind.Keyword), "int 没有按关键字着色");
			Assert.IsTrue(HasPart(parts, "string", TemplateDescriptionPartKind.Keyword), "string 没有按关键字着色");
			// 属性名不是类型
			Assert.IsFalse(HasPart(parts, "Name", TemplateDescriptionPartKind.Type), "Name 被当成了类型");
		}

		[TestMethod]
		public void 匿名类型的说明中的其它匿名类型按类型着色()
		{
			// 不只是 'a，'b 等匿名类型的名字同样着色
			string description = "(扩展方法) IEnumerable<'b> IEnumerable<'a>.Select(Func<'a, 'b> selector)"
				+ "\n'a 是 new { int Age }"
				+ "\n'b 是 new { int Height, string name }";
			var parts = TemplateDescription.Split(description);

			Assert.IsTrue(HasPart(parts, "'a", TemplateDescriptionPartKind.Type), "'a 没有按类型着色");
			Assert.IsTrue(HasPart(parts, "new", TemplateDescriptionPartKind.Keyword), "new 没有按关键字着色");
			Assert.IsTrue(HasPart(parts, "int", TemplateDescriptionPartKind.Keyword), "int 没有按关键字着色");

			Assert.IsTrue(HasPart(parts, "'b", TemplateDescriptionPartKind.Type), "'b 没有按类型着色");
			Assert.IsTrue(HasPart(parts, "new", TemplateDescriptionPartKind.Keyword), "new 没有按关键字着色");
			Assert.IsTrue(HasPart(parts, "int", TemplateDescriptionPartKind.Keyword), "int 没有按关键字着色");
			Assert.IsTrue(HasPart(parts, "string", TemplateDescriptionPartKind.Keyword), "string 没有按关键字着色");
			// 属性名不是类型
			Assert.IsFalse(HasPart(parts, "Height", TemplateDescriptionPartKind.Type), "Height 被当成了类型");
		}

		[TestMethod]
		public void 拆分后的文字与原文一致()
		{
			string[] descriptions = new string[]
			{
				"(局部变量) 'a p",
				"(属性) int 'a.Age",
				"(局部变量) IEnumerable<'a> query\n'a 是 new { int Age, string Name }",
				"(局部变量) 'a p\n'a 是 new { }",
				"属性 int Age",
			};
			foreach (string description in descriptions)
			{
				var builder = new StringBuilder();
				foreach (TemplateDescriptionPart part in TemplateDescription.Split(description))
				{
					builder.Append(part.Text);
				}
				Assert.AreEqual(description, builder.ToString(), "拆分后的文字与原文不一致：" + description);
			}
		}

		[TestMethod]
		public void 文档注释中的文字不当作类型()
		{
			// 文档注释中的类型名不着色，只有签名中的类型名才着色
			var parts = TemplateDescription.Split("(方法) void DoWork()\n这个方法会处理 Order 对象");

			Assert.IsTrue(HasPart(parts, "void", TemplateDescriptionPartKind.Keyword), "void 没有按关键字着色");
			Assert.IsFalse(HasPart(parts, "Order", TemplateDescriptionPartKind.Type), "注释中的 Order 被当成了类型");
		}

		private static bool HasPart(IList<TemplateDescriptionPart> parts, string text,
			TemplateDescriptionPartKind kind)
		{
			foreach (TemplateDescriptionPart part in parts)
			{
				if (part.Kind != kind) continue;
				if (string.Equals(part.Text, text, System.StringComparison.Ordinal)) return true;
			}
			return false;
		}
	}
}
