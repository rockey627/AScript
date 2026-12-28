using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>项目源文件变化之后，智能提示与补全列表要立即反映文件的变化</para>
	/// <para>源文件保存之后让扫描结果失效，下一次查询立即重新扫描，不必等缓存过期</para>
	/// </summary>
	[TestClass]
	public class TemplateProjectInfoTests
	{
		[TestMethod]
		public void 源文件保存后自动刷新扫描结果()
		{
			string directory = CreateSampleProject("Order");
			try
			{
				Assert.IsTrue(HasType("Sample", "Order"), "扫描之后没有找到 Order 类型");

				// 源文件保存：监视目录中的源文件，保存之后自动失效
				string source = Path.Combine(directory, "Order.cs");
				File.WriteAllText(source, CreateTypeSource("Invoice"));

				Assert.IsTrue(WaitForType("Sample", "Invoice", 5000), "源文件保存之后没有自动刷新扫描结果");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				DeleteDirectory(directory);
			}
		}

		[TestMethod]
		public void 源文件保存后类型列表立即更新()
		{
			string directory = CreateSampleProject("Order");
			try
			{
				Assert.IsTrue(HasType("Sample", "Order"), "扫描之后没有找到 Order 类型");

				// 源文件保存：Order 改成 Invoice
				string source = Path.Combine(directory, "Order.cs");
				File.WriteAllText(source, CreateTypeSource("Invoice"));

				TemplateProjectInfo.InvalidateSourceFile(source);

				Assert.IsTrue(HasType("Sample", "Invoice"), "源文件保存之后没有找到 Invoice 类型");
				Assert.IsFalse(HasType("Sample", "Order"), "源文件保存之后仍然能找到已经改掉的 Order 类型");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				DeleteDirectory(directory);
			}
		}

		[TestMethod]
		public void 源文件保存后成员列表立即更新()
		{
			string directory = CreateSampleProject("Order");
			try
			{
				Assert.IsTrue(HasMember("Sample.Order", "OrderNo"), "扫描之后没有找到 OrderNo 成员");

				// 源文件保存：给 Order 加上 Amount 成员
				string source = Path.Combine(directory, "Order.cs");
				File.WriteAllText(source, CreateTypeSource("Order", "public decimal Amount { get; set; }"));

				TemplateProjectInfo.InvalidateSourceFile(source);

				Assert.IsTrue(HasMember("Sample.Order", "Amount"), "源文件保存之后没有找到 Amount 成员");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				DeleteDirectory(directory);
			}
		}

		[TestMethod]
		public void 非源文件的变化不刷新扫描结果()
		{
			string directory = CreateSampleProject("Order");
			try
			{
				// 先查询一次，扫描结果进入缓存
				Assert.IsTrue(HasType("Sample", "Order"), "扫描之后没有找到 Order 类型");

				string source = Path.Combine(directory, "Order.cs");
				File.WriteAllText(source, CreateTypeSource("Invoice"));

				// 不是源文件：扫描结果保持不变（要等缓存过期才会更新）
				TemplateProjectInfo.InvalidateSourceFile(Path.Combine(directory, "readme.txt"));

				Assert.IsFalse(HasType("Sample", "Invoice"), "不是源文件，却刷新了扫描结果");
			}
			finally
			{
				TemplateProjectInfo.ClearCurrentScope();
				DeleteDirectory(directory);
			}
		}

		/// <summary>
		/// 等待指定时间内出现这个类型
		/// </summary>
		/// <param name="ns">命名空间</param>
		/// <param name="typeName">类名</param>
		/// <param name="timeoutMilliseconds">等待的毫秒数</param>
		private static bool WaitForType(string ns, string typeName, int timeoutMilliseconds)
		{
			DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMilliseconds);
			while (DateTime.Now < deadline)
			{
				if (HasType(ns, typeName)) return true;
				System.Threading.Thread.Sleep(50);
			}
			return false;
		}

		/// <summary>
		/// 判断命名空间中是否有这个类型
		/// </summary>
		private static bool HasType(string ns, string typeName)
		{
			IReadOnlyList<string> types = TemplateProjectInfo.GetSourceTypeNames(ns);
			foreach (string type in types)
			{
				if (string.Equals(type, typeName, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 判断类型中是否有这个成员
		/// </summary>
		private static bool HasMember(string typeName, string memberName)
		{
			IReadOnlyList<SourceMemberInfo> members = TemplateProjectInfo.GetSourceMembers(typeName);
			foreach (SourceMemberInfo member in members)
			{
				if (string.Equals(member.Name, memberName, StringComparison.Ordinal)) return true;
			}
			return false;
		}

		/// <summary>
		/// 准备一个临时的项目：其中有一个指定名称的类
		/// </summary>
		/// <param name="typeName">类名</param>
		/// <returns>临时项目的目录</returns>
		private static string CreateSampleProject(string typeName)
		{
			string directory = Path.Combine(Path.GetTempPath(),
				"AScriptToolkitProjectInfoTest_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(directory);

			File.WriteAllText(Path.Combine(directory, "Sample.csproj"),
				"<Project Sdk=\"Microsoft.NET.Sdk\">"
				+ "<PropertyGroup>"
				+ "<TargetFramework>net472</TargetFramework>"
				+ "</PropertyGroup>"
				+ "</Project>");

			File.WriteAllText(Path.Combine(directory, "Order.cs"), CreateTypeSource(typeName));

			// 模板文件属于该项目
			TemplateProjectInfo.SetDocumentPath(Path.Combine(directory, "sample.a3"));
			return directory;
		}

		/// <summary>
		/// 生成一个类的源文件
		/// </summary>
		/// <param name="typeName">类名</param>
		/// <param name="members">类中的成员</param>
		private static string CreateTypeSource(string typeName, params string[] members)
		{
			string text = "namespace Sample" + Environment.NewLine
				+ "{" + Environment.NewLine
				+ "	public class " + typeName + Environment.NewLine
				+ "	{" + Environment.NewLine;
			foreach (string member in members)
			{
				text += "		public " + member + Environment.NewLine;
			}
			text += "		public string OrderNo { get; set; }" + Environment.NewLine
				+ "	}" + Environment.NewLine
				+ "}" + Environment.NewLine;
			return text;
		}

		/// <summary>
		/// 删除临时目录
		/// </summary>
		/// <param name="directory">目录</param>
		private static void DeleteDirectory(string directory)
		{
			try
			{
				if (Directory.Exists(directory)) Directory.Delete(directory, true);
			}
			catch (Exception)
			{
				// 临时目录清理失败不影响测试结果
			}
		}
	}
}
