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
		public void 输入分号时选中项上屏并隐藏补全列表()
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
		public void 分号会隐藏补全列表但仍然交给提交管理者处理()
		{
			// 分号是「结束补全的字符」：编辑器会把它交给提交管理者处理，
			// 由提交管理者决定上屏选中的项并隐藏列表
			Assert.IsTrue(TemplateCompletionEngine.IsCommitCharacter(';'),
				"分号应该作为结束补全的字符，交给提交管理者处理");
			Assert.AreEqual(CompletionCharAction.Commit,
				TemplateCompletionEngine.GetCharAction(';', true));
		}
	}
}
