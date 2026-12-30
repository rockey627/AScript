using System.Collections.Generic;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 模板注释与取消注释的相关测试
	/// </summary>
	[TestClass]
	public class TemplateCommentTests
	{
		[TestMethod]
		public void 选中行以脚本块结束符结尾时用块注释包裹()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 10);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual("/*", edits[0].Text);
			Assert.AreEqual(14, edits[1].Start);
			Assert.AreEqual("*/", edits[1].Text);
			Assert.AreEqual("@{ /*var a = 1; */}", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本块中的多行选中文本每行都加双斜杠()
		{
			string text = "@{\nvar a = 1;\nvar b = 2;\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 21);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual(14, edits[1].Start);
			Assert.AreEqual("@{\n//var a = 1;\n//var b = 2;\n}", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本行中的选中文本在行首加双斜杠()
		{
			string text = "@ var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 2, 10);

			Assert.AreEqual(1, edits.Count);
			Assert.AreEqual(2, edits[0].Start);
			Assert.AreEqual("@ //var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 普通文本中的选中文本用注释标记包裹()
		{
			string text = "hello world";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 5);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(0, edits[0].Start);
			Assert.AreEqual("@*", edits[0].Text);
			Assert.AreEqual(5, edits[1].Start);
			Assert.AreEqual("*@", edits[1].Text);
			Assert.AreEqual("@*hello*@ world", Apply(text, edits));
		}

		[TestMethod]
		public void 选区首尾跨普通文本与脚本块时忽略()
		{
			string text = "abc@{ var a = 1; }def";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 1, 5);

			Assert.AreEqual(0, edits.Count);
		}

		[TestMethod]
		public void 已经加过双斜杠的脚本行要重复添加()
		{
			string text = "@{ //var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 12);

			Assert.AreEqual("@{ /*//var a = 1;*/ }", Apply(text, edits));
		}

		[TestMethod]
		public void 没有选中文本时按光标所在行注释()
		{
			string text = "@ var a = 1;\n@ var b = 2;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 5, 0);

			Assert.AreEqual(1, edits.Count);
			Assert.AreEqual(2, edits[0].Start);
			Assert.AreEqual("@ //var a = 1;\n@ var b = 2;", Apply(text, edits));
		}

		[TestMethod]
		public void 取消脚本块中的双斜杠注释()
		{
			string text = "@{ //var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 3, 12);

			Assert.AreEqual(1, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual(2, edits[0].Length);
			Assert.AreEqual("@{ var a = 1; }", Apply(text, edits));
		}

		[TestMethod]
		public void 取消普通文本的注释块标记()
		{
			string text = "@*hello*@";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 2, 5);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(0, edits[0].Start);
			Assert.AreEqual(7, edits[1].Start);
			Assert.AreEqual("hello", Apply(text, edits));
		}

		[TestMethod]
		public void 取消注释不会影响没有注释的脚本行()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 3, 10);

			Assert.AreEqual(0, edits.Count);
		}

		[TestMethod]
		public void 脚本文件中的多行选中文本每行都加双斜杠()
		{
			string text = "var a = 1;\nvar b = 2;";
			var document = TemplateDocument.ParseScript(text);

			var edits = TemplateComment.Comment(document, 0, text.Length);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(0, edits[0].Start);
			Assert.AreEqual(11, edits[1].Start);
			Assert.AreEqual("//var a = 1;\n//var b = 2;", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本文件中取消双斜杠注释()
		{
			string text = "//var a = 1;\n//var b = 2;";
			var document = TemplateDocument.ParseScript(text);

			var edits = TemplateComment.Uncomment(document, 0, text.Length);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(0, edits[0].Start);
			Assert.AreEqual(13, edits[1].Start);
			Assert.AreEqual("var a = 1;\nvar b = 2;", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本文件中没有选中文本时按光标所在行注释()
		{
			string text = "var a = 1;\nvar b = 2;";
			var document = TemplateDocument.ParseScript(text);

			var edits = TemplateComment.Comment(document, 14, 0);

			Assert.AreEqual(1, edits.Count);
			Assert.AreEqual(11, edits[0].Start);
			Assert.AreEqual("var a = 1;\n//var b = 2;", Apply(text, edits));
		}

		[TestMethod]
		public void 多行缩进不一致时注释符按最小缩进对齐()
		{
			string text = "@{\n    var a = 1;\n        var b = 2;\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 32);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(7, edits[0].Start);
			Assert.AreEqual(22, edits[1].Start);
			string commentText = Apply(text, edits);
			Assert.AreEqual("@{\n    //var a = 1;\n    //    var b = 2;\n}", commentText);

			var commentDocument = TemplateDocument.Parse(commentText);
			var uncommentEdits = TemplateComment.Uncomment(commentDocument, 3, 32);
			Assert.AreEqual(text, Apply(commentText, uncommentEdits));
		}

		[TestMethod]
		public void 带缩进的行在缩进之后加双斜杠()
		{
			string text = "@{\n    var a = 1;\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 7, 0);

			Assert.AreEqual(1, edits.Count);
			Assert.AreEqual(7, edits[0].Start);
			Assert.AreEqual("@{\n    //var a = 1;\n}", Apply(text, edits));
		}

		[TestMethod]
		public void 块注释包裹可以取消注释还原()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var commentEdits = TemplateComment.Comment(document, 3, 10);
			string commentText = Apply(text, commentEdits);
			Assert.AreEqual("@{ /*var a = 1; */}", commentText);

			var commentDocument = TemplateDocument.Parse(commentText);
			var uncommentEdits = TemplateComment.Uncomment(commentDocument, 3, 10);
			Assert.AreEqual(text, Apply(commentText, uncommentEdits));
		}

		[TestMethod]
		public void 取消块注释包裹()
		{
			string text = "@{ /*var a = 1; */}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 3, 12);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual(2, edits[0].Length);
			Assert.AreEqual(16, edits[1].Start);
			Assert.AreEqual(2, edits[1].Length);
			Assert.AreEqual("@{ var a = 1; }", Apply(text, edits));
		}

		[TestMethod]
		public void 表达式的结束符同行时用块注释包裹()
		{
			string text = "${a + b}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 2, 5);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(2, edits[0].Start);
			Assert.AreEqual("/*", edits[0].Text);
			Assert.AreEqual(7, edits[1].Start);
			Assert.AreEqual("*/", edits[1].Text);
			Assert.AreEqual("${/*a + b*/}", Apply(text, edits));
		}

		[TestMethod]
		public void 多行脚本块的结束符在最后一行时用块注释包裹()
		{
			string text = "@{\nvar a = 1;\nvar b = 2; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, text.Length);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual("/*", edits[0].Text);
			Assert.AreEqual(25, edits[1].Start);
			Assert.AreEqual("*/", edits[1].Text);
			Assert.AreEqual("@{\n/*var a = 1;\nvar b = 2; */}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line()
		{
			string text = "@var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 2, 0);

			Assert.AreEqual("@//var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line02()
		{
			string text = "\t@var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 8, 0);

			Assert.AreEqual("\t@//var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line03()
		{
			string text = "@{ var a = 1; \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 2);

			Assert.AreEqual("@{ /*va*/r a = 1; \n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line04()
		{
			string text = "@{ var a = 1; \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 9);

			Assert.AreEqual("@{ /*var a = 1*/; \n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line05()
		{
			string text = "@{ var a = 1; \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 8);

			Assert.AreEqual("@{ /*var a = */1; \n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line06()
		{
			string text = "@{ var a = 1; \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 7);

			Assert.AreEqual("@{ /*var a =*/ 1; \n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line07()
		{
			string text = "@{ var a = 1; \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 10);
			string commentText = Apply(text, edits);
			Assert.AreEqual("@{ //var a = 1; \n}", commentText);
			var commentDocument = TemplateDocument.Parse(commentText);
			var uncommentEdits = TemplateComment.Uncomment(commentDocument, 6, 0);
			Assert.AreEqual(text, Apply(commentText, uncommentEdits));
		}

		[TestMethod]
		public void Test01_line08()
		{
			string text = "@{ //var a = 1; \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 2);

			Assert.AreEqual("@{ /*//*/var a = 1; \n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line09()
		{
			string text = "@{ var a = 1; \t  \t\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 13);

			Assert.AreEqual("@{ //var a = 1; \t  \t\n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test01_line10()
		{
			string text = "@{ var a = 1; \t  \ta\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 13);

			Assert.AreEqual("@{ /*var a = 1; \t */ \ta\n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test02_multilines()
		{
			string text = "@{ var a = 1; \t  \n\ta\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 6, 13);

			Assert.AreEqual("@{ //var a = 1; \t  \n\t//a\n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test02_multilines2()
		{
			string text = "@{ var a = 1; \t  \n\t a\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 6, 14);

			Assert.AreEqual("@{ //var a = 1; \t  \n\t //a\n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test02_multilines3()
		{
			string text = "@{ var a = 1; \t  \n\t a\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 14, 6);

			Assert.AreEqual("@{ var a = 1; \t  \n\t a\n}", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text()
		{
			string text = "@a=5";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 0);

			Assert.AreEqual("@*@a=5*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text2()
		{
			string text = "h@a=5";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 0);

			Assert.AreEqual("@*h@a=5*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text3()
		{
			string text = "h@a=5";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 1, 0);

			Assert.AreEqual("@*h@a=5*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text3_2()
		{
			string text = "h@a=5";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 4, 0);

			Assert.AreEqual("@*h@a=5*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text3_3()
		{
			string text = "h@{a=5}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 4, 0);

			Assert.AreEqual("@*h@{a=5}*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text3_4()
		{
			string text = "h@{a=5\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 4, 0);
			string commentText = Apply(text, edits);
			Assert.AreEqual("h@{//a=5\n}", commentText);
			var commentDocument = TemplateDocument.Parse(commentText);
			var uncommentEdits = TemplateComment.Uncomment(commentDocument, 7, 0);
			Assert.AreEqual(text, Apply(commentText, uncommentEdits));
		}

		[TestMethod]
		public void Test03_text3_5()
		{
			string text = "h@{a=5\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 8);

			Assert.AreEqual("@*h@{a=5\n}*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text3_6()
		{
			string text = "@{a=5\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 7);

			Assert.AreEqual("@*@{a=5\n}*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text4()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 7);

			Assert.AreEqual("@*@a=5\n@}*@", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text5()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 6);

			Assert.AreEqual("@*@a=5\n@*@}", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text6()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 5);

			Assert.AreEqual("@*@a=5\n*@@}", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text7()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 4);

			Assert.AreEqual("@*@a=5*@\n@}", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text8()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 1);

			Assert.AreEqual("@*@*@a=5\n@}", Apply(text, edits));
		}

		[TestMethod]
		public void Test03_text9()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 1, 1);

			Assert.AreEqual("@/*a*/=5\n@}", Apply(text, edits));
		}

		[TestMethod]
		public void 光标在脚本块起始标记上时整行按普通文本注释()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 0, 0);

			Assert.AreEqual("@*@{ var a = 1; }*@", Apply(text, edits));
		}

		[TestMethod]
		public void 整行按普通文本注释后可以取消注释还原()
		{
			string text = "@a=5";
			var document = TemplateDocument.Parse(text);

			var commentEdits = TemplateComment.Comment(document, 0, 0);
			string commentText = Apply(text, commentEdits);
			Assert.AreEqual("@*@a=5*@", commentText);

			var commentDocument = TemplateDocument.Parse(commentText);
			var uncommentEdits = TemplateComment.Uncomment(commentDocument, 0, 0);
			Assert.AreEqual(text, Apply(commentText, uncommentEdits));
		}

		[TestMethod]
		public void 光标在空白行上时不插入注释符()
		{
			string text = "@{ var a = 1; \n   \n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 16, 0);

			Assert.AreEqual(0, edits.Count);
			Assert.AreEqual(text, Apply(text, edits));
		}

		[TestMethod]
		public void 制表符缩进的多行注释符对齐到制表位()
		{
			string text = "@{\n\tvar a = 1;\n\tvar b = 2;\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 22);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(4, edits[0].Start);
			Assert.AreEqual(16, edits[1].Start);
			Assert.AreEqual("@{\n\t//var a = 1;\n\t//var b = 2;\n}", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本行中选中部分文本时用块注释包裹()
		{
			string text = "@ var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 2, 5);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(2, edits[0].Start);
			Assert.AreEqual("/*", edits[0].Text);
			Assert.AreEqual(7, edits[1].Start);
			Assert.AreEqual("*/", edits[1].Text);
			Assert.AreEqual("@ /*var a*/ = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 取消单行选区的块注释包裹()
		{
			string text = "@{v/*ar*/ a = 1;\n}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 3, 5);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual(2, edits[0].Length);
			Assert.AreEqual(7, edits[1].Start);
			Assert.AreEqual(2, edits[1].Length);
			Assert.AreEqual("@{var a = 1;\n}", Apply(text, edits));
		}

		[TestMethod]
		public void 选区末尾包含结束符时结束符留在注释之外()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 3, 12);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(3, edits[0].Start);
			Assert.AreEqual("/*", edits[0].Text);
			Assert.AreEqual(14, edits[1].Start);
			Assert.AreEqual("*/", edits[1].Text);
			Assert.AreEqual("@{ /*var a = 1; */}", Apply(text, edits));
		}

		[TestMethod]
		public void 选区包含脚本行的标记时整段按普通文本注释()
		{
			string text = "abc\n@var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 4, 4);

			Assert.AreEqual(2, edits.Count);
			Assert.AreEqual(4, edits[0].Start);
			Assert.AreEqual("@*", edits[0].Text);
			Assert.AreEqual(8, edits[1].Start);
			Assert.AreEqual("*@", edits[1].Text);
			Assert.AreEqual("abc\n@*@var*@ a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 包含脚本行标记的注释可以取消注释还原()
		{
			string text = "@a=5\n@}";
			var document = TemplateDocument.Parse(text);

			var commentEdits = TemplateComment.Comment(document, 0, text.Length);
			string commentText = Apply(text, commentEdits);
			Assert.AreEqual("@*@a=5\n@}*@", commentText);

			var commentDocument = TemplateDocument.Parse(commentText);
			var uncommentEdits = TemplateComment.Uncomment(commentDocument, 0, commentText.Length);
			Assert.AreEqual(text, Apply(commentText, uncommentEdits));
		}

		[TestMethod]
		public void 脚本标记前只有空白时仍按脚本注释()
		{
			string text = "  @var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 4, 0);

			Assert.AreEqual("  @//var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本文件中的行首空白不影响脚本注释()
		{
			string text = "  var a = 1;";
			var document = TemplateDocument.ParseScript(text);

			var edits = TemplateComment.Comment(document, 4, 0);

			Assert.AreEqual("  //var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 光标在脚本块结束符后时整行按普通文本注释()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 15, 0);

			Assert.AreEqual("@*@{ var a = 1; }*@", Apply(text, edits));
		}

		[TestMethod]
		public void 光标在脚本块结束符前时整行按脚本注释()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 14, 0);

			Assert.AreEqual("@{ /*var a = 1; */}", Apply(text, edits));
		}

		[TestMethod]
		public void 光标在脚本块结束符前时整行按脚本注释2()
		{
			string text = "@{ var a = 1; }";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 13, 0);

			Assert.AreEqual("@{ /*var a = 1; */}", Apply(text, edits));
		}

		[TestMethod]
		public void 光标在表达式结束符上时按脚本注释()
		{
			string text = "${a + b}";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Comment(document, 7, 0);

			Assert.AreEqual("${/*a + b*/}", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本行中光标取消双斜杠注释()
		{
			string text = "@//var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 3, 0);

			Assert.AreEqual(1, edits.Count);
			Assert.AreEqual(1, edits[0].Start);
			Assert.AreEqual(2, edits[0].Length);
			Assert.AreEqual("@var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本行中光标取消双斜杠注释2()
		{
			string text = "//x@//var a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 8, 0);

			Assert.AreEqual("//x@var a = 1;", Apply(text, edits));
		}

		[TestMethod]
		public void 脚本行中光标取消双斜杠注释3()
		{
			string text = "//x@//var //a = 1;";
			var document = TemplateDocument.Parse(text);

			var edits = TemplateComment.Uncomment(document, 14, 0);

			Assert.AreEqual("//x@var //a = 1;", Apply(text, edits));
		}

		/// <summary>
		/// 应用编辑操作，返回编辑后的文本
		/// <para>编辑位置都是相对原始文本的偏移量，因此从后往前应用才不会错位</para>
		/// </summary>
		private static string Apply(string text, IList<TemplateTextEdit> edits)
		{
			var builder = new StringBuilder(text);
			var list = new List<TemplateTextEdit>(edits);
			list.Sort((x, y) => y.Start.CompareTo(x.Start));
			foreach (var edit in list)
			{
				builder.Remove(edit.Start, edit.Length);
				builder.Insert(edit.Start, edit.Text);
			}
			return builder.ToString();
		}
	}
}
