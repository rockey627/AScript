using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>输入字符之后补全列表的行为</para>
	/// <para>编辑器只负责执行，这里验证引擎给出的行为</para>
	/// </summary>
	[TestClass]
	public class TemplateCompletionCharActionTests
	{
		[TestMethod]
		public void 输入分号时上屏选中的项并隐藏补全列表()
		{
			// 补全列表正在显示时，输入分号：选中的补全项上屏，补全列表随之隐藏
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction(';', true));
		}

		[TestMethod]
		public void 补全列表没有显示时输入分号不做处理()
		{
			Assert.AreEqual(CompletionCharAction.None,
				TemplateCompletionEngine.GetCharAction(';', false));
		}

		[TestMethod]
		public void 输入标识符字符时重新计算补全列表()
		{
			// 编辑器只会过滤已经显示的列表，不会重新查询补全源，
			// 输入标识符字符时必须按新的前缀重新查询，否则顺序会停留在删除之前的状态
			Assert.AreEqual(CompletionCharAction.Recompute,
				TemplateCompletionEngine.GetCharAction('t', true));
			Assert.AreEqual(CompletionCharAction.Recompute,
				TemplateCompletionEngine.GetCharAction('_', true));
			Assert.AreEqual(CompletionCharAction.Recompute,
				TemplateCompletionEngine.GetCharAction('1', true));

			// 补全列表没有显示时不需要重新计算
			Assert.AreEqual(CompletionCharAction.None,
				TemplateCompletionEngine.GetCharAction('t', false));
		}

		[TestMethod]
		public void 输入点号等结束补全的字符时上屏选中的项()
		{
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction('.', true));
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction('.', false));
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction(' ', true));
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction('=', true));
		}

		[TestMethod]
		public void 输入引号等字符时不结束补全()
		{
			// 引号、反斜杠是字符串的一部分，不结束补全
			Assert.AreEqual(CompletionCharAction.None,
				TemplateCompletionEngine.GetCharAction('"', true));
			Assert.AreEqual(CompletionCharAction.None,
				TemplateCompletionEngine.GetCharAction('\'', true));
			Assert.AreEqual(CompletionCharAction.None,
				TemplateCompletionEngine.GetCharAction('\\', true));
			// 主动触发补全（Ctrl+Space）时不做任何处理
			Assert.AreEqual(CompletionCharAction.None,
				TemplateCompletionEngine.GetCharAction('\0', true));
		}

		[TestMethod]
		public void 分号会交给提交管理者处理并上屏选中的项()
		{
			// 分号是「结束补全的字符」：编辑器会把它交给提交管理者处理，
			// 由提交管理者把选中的补全项上屏并关闭补全列表
			Assert.IsTrue(TemplateCompletionEngine.IsCommitCharacter(';'),
				"分号应该作为结束补全的字符，交给提交管理者处理");
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction(';', true));
		}

		[TestMethod]
		public void 分号之前正在输入的内容取的是分号前面的标识符()
		{
			// 分号已经插入到文字中：正在输入的内容是分号之前的标识符
			string text = "@{ var x = valu;";
			string prefix = TemplateCompletionEngine.GetPrefixBeforeTypedChar(text, text.Length, ';',
				out int position);
			Assert.AreEqual("valu", prefix, "取到的应该是分号之前正在输入的标识符");
			Assert.AreEqual(text.Length - 1, position, "补全项查询的位置应该是标识符之后的位置");

			// 分号还没有插入：位置就是光标的位置
			string before = "@{ var x = valu";
			prefix = TemplateCompletionEngine.GetPrefixBeforeTypedChar(before, before.Length, ';',
				out position);
			Assert.AreEqual("valu", prefix);
			Assert.AreEqual(before.Length, position);
		}

		[TestMethod]
		public void 分号之前没有标识符时取到空内容()
		{
			string text = "@{ var x = ;";
			string prefix = TemplateCompletionEngine.GetPrefixBeforeTypedChar(text, text.Length, ';',
				out int position);
			Assert.AreEqual(string.Empty, prefix);
		}

		[TestMethod]
		public void 补全项上屏之后触发的补全要忽略()
		{
			// 上屏时插入的文字会触发一次新的补全，这一次补全要忽略，
			// 否则列表会再次弹出来（而且只剩下上屏的那一项）
			TemplateCompletionEngine.ResetCommitState();
			Assert.IsFalse(TemplateCompletionEngine.IsRecentCommit(),
				"还没有补全项上屏时不应该忽略补全");

			TemplateCompletionEngine.MarkCommit();
			Assert.IsTrue(TemplateCompletionEngine.IsRecentCommit(),
				"补全项上屏之后触发的补全应该被忽略");
		}

		[TestMethod]
		public void 补全项上屏的次数会累加()
		{
			// 安排「重新计算补全内容」时记下上屏的次数，
			// 执行时次数变了就说明中间有补全项上屏，这次重新计算的内容已经过期，
			// 再显示补全列表的话列表中只剩下刚刚上屏的那一项
			TemplateCompletionEngine.ResetCommitState();
			int before = TemplateCompletionEngine.CommitCount;
			TemplateCompletionEngine.MarkCommit();
			Assert.AreEqual(before + 1, TemplateCompletionEngine.CommitCount,
				"补全项上屏之后上屏次数应该加一");
		}

		[TestMethod]
		public void 正在输入的内容是刚刚上屏的内容时不再显示补全列表()
		{
			// 上屏之后光标处的文字就是补全项的文字，编辑器按这个文字过滤补全项，
			// 列表中只剩下刚刚上屏的那一项，因此这时不要再显示补全列表
			TemplateCompletionEngine.ResetCommitState();
			TemplateCompletionEngine.MarkCommit();
			TemplateCompletionEngine.MarkCommittedText("List");

			Assert.IsTrue(TemplateCompletionEngine.IsCommittedText("List"),
				"正在输入的内容就是刚刚上屏的补全项");
			Assert.IsFalse(TemplateCompletionEngine.IsCommittedText("list2"),
				"与上屏的补全项不同的内容不受影响");
			Assert.IsFalse(TemplateCompletionEngine.IsCommittedText(string.Empty),
				"空内容不受影响");
		}

		[TestMethod]
		public void 正在输入的内容是刚刚上屏内容的一部分时不再显示补全列表()
		{
			// 上屏之后光标处的文字就是补全项的文字，编辑器按这个文字过滤补全项，
			// 列表中只剩下刚刚上屏的那一项，因此这时不要再显示补全列表
			TemplateCompletionEngine.ResetCommitState();
			TemplateCompletionEngine.MarkCommit();
			TemplateCompletionEngine.MarkCommittedText("Template");

			Assert.IsTrue(TemplateCompletionEngine.IsCommittedTextPrefix("Temp"),
				"正在输入的内容是刚刚上屏的补全项的一部分");
			Assert.IsTrue(TemplateCompletionEngine.IsCommittedTextPrefix("Template"),
				"正在输入的内容就是刚刚上屏的补全项");
			Assert.IsFalse(TemplateCompletionEngine.IsCommittedTextPrefix("Temp2"),
				"与上屏的补全项不同的内容不受影响");
			Assert.IsFalse(TemplateCompletionEngine.IsCommittedTextPrefix(string.Empty),
				"空内容不受影响");
		}

		[TestMethod]
		public void 安排重新计算之后内容已经过期时不再显示补全列表()
		{
			Assert.IsFalse(TemplateCompletionEngine.IsStaleRecompute(1, 1, 1, 1),
				"没有变化时这次重新计算不是过期的");
			Assert.IsTrue(TemplateCompletionEngine.IsStaleRecompute(1, 1, 2, 1),
				"上屏的次数变了说明中间有补全项上屏");
			Assert.IsTrue(TemplateCompletionEngine.IsStaleRecompute(1, 1, 1, 2),
				"文本的版本号变了说明文本发生了变化");
		}

		[TestMethod]
		public void 补全项与正在输入的内容匹配()
		{
			Assert.IsTrue(TemplateCompletionEngine.IsMatch("Template", "Temp"), "前缀匹配");
			Assert.IsTrue(TemplateCompletionEngine.IsMatch("Template", "te"), "匹配时忽略大小写");
			Assert.IsTrue(TemplateCompletionEngine.IsMatch("Template", string.Empty),
				"没有正在输入的内容时与所有补全项都匹配");
			Assert.IsFalse(TemplateCompletionEngine.IsMatch("Template", "xyz"), "不匹配的内容不能匹配上");
			Assert.IsFalse(TemplateCompletionEngine.IsMatch(string.Empty, "t"), "没有内容的补全项不能匹配上");
		}

		[TestMethod]
		public void 光标之前的标识符是正在输入的内容()
		{
			Assert.AreEqual("te", TemplateCompletionEngine.GetIdentifierBefore("@{ var te", 9),
				"取到的是光标之前的标识符");
			Assert.AreEqual(string.Empty, TemplateCompletionEngine.GetIdentifierBefore("@{ var ", 7),
				"光标之前没有标识符时取到空内容");
			Assert.AreEqual("te", TemplateCompletionEngine.GetIdentifierBefore("@{ var te", 100),
				"位置超出文本长度时按文本的末尾计算");
		}
	}
}
