using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// 程序集加载相关测试
	/// </summary>
	/// <remarks>
	/// 宿主进程（VS）是 .NET Framework，只能加载面向 .NET Framework 的程序集；
	/// 加载 NuGet 的「引用程序集」（ref 目录）会顶替同名的框架程序集，
	/// 导致依赖它的程序集在枚举类型时抛异常
	/// </remarks>
	[TestClass]
	public class AssemblyMemoryLoaderTests
	{
		[TestMethod]
		public void 加载不存在的文件返回null()
		{
			Assert.IsNull(AssemblyMemoryLoader.Load(Path.Combine(Path.GetTempPath(), "不存在的程序集.dll")));
		}

		[TestMethod]
		public void 加载程序集后进程内能查到()
		{
			string path = Path.Combine(AppContext.BaseDirectory, "AScript.dll");
			if (!File.Exists(path))
			{
				Assert.Inconclusive("没有找到 AScript.dll：" + path);
				return;
			}
			Assembly assembly = AssemblyMemoryLoader.Load(path);
			Assert.IsNotNull(assembly);
			Assert.IsTrue(AssemblyMemoryLoader.IsLoaded("AScript"));
		}

		[TestMethod]
		public void 加载多目标框架的程序集能枚举出扩展方法的类型()
		{
			string path = Path.Combine(AppContext.BaseDirectory, "AScript.dll");
			if (!File.Exists(path))
			{
				Assert.Inconclusive("没有找到 AScript.dll：" + path);
				return;
			}
			Assembly assembly = AssemblyMemoryLoader.Load(path);
			Assert.IsNotNull(assembly);

			bool found = false;
			foreach (Type type in assembly.GetExportedTypes())
			{
				if (type != null && type.FullName == "AScript.Extensions.ScriptEnumerableExtensions") found = true;
			}
			Assert.IsTrue(found, "没有枚举出 AScript.Extensions.ScriptEnumerableExtensions");
		}

		[TestMethod]
		public void NuGet的引用程序集路径会被识别出来()
		{
			Assert.IsTrue(AssemblyMemoryLoader.IsReferenceAssemblyPath(@"C:\packages\microsoft.csharp\4.7.0\ref\netstandard2.0\Microsoft.CSharp.dll"));
			Assert.IsTrue(AssemblyMemoryLoader.IsReferenceAssemblyPath(@"C:\packages\x\refassemblies\net472\X.dll"));
			Assert.IsFalse(AssemblyMemoryLoader.IsReferenceAssemblyPath(@"C:\packages\x\lib\net45\X.dll"));
			Assert.IsFalse(AssemblyMemoryLoader.IsReferenceAssemblyPath(@"C:\packages\X.dll"));
		}

		[TestMethod]
		public void 框架契合度按net4x优先排序()
		{
			Assert.AreEqual(0, AssemblyMemoryLoader.GetFrameworkScore(@"D:\out\net45\X.dll"));
			Assert.AreEqual(2, AssemblyMemoryLoader.GetFrameworkScore(@"D:\out\netstandard2.0\X.dll"));
			Assert.AreEqual(3, AssemblyMemoryLoader.GetFrameworkScore(@"D:\out\net8.0\X.dll"));
			Assert.AreEqual(4, AssemblyMemoryLoader.GetFrameworkScore(@"D:\out\netcoreapp3.1\X.dll"));
		}

		[TestMethod]
		public void 候选路径跳过引用程序集并优先使用net4x的版本()
		{
			var paths = new List<string>
			{
				@"C:\packages\x\ref\netstandard2.0\X.dll",
				@"C:\packages\x\lib\netstandard2.0\X.dll",
				@"C:\packages\x\lib\net45\X.dll",
			};
			AssemblyMemoryLoader.RegisterCandidates(paths);

			List<string> candidates = AssemblyMemoryLoader.GetCandidatePaths("X");
			Assert.IsFalse(candidates.Contains(@"C:\packages\x\ref\netstandard2.0\X.dll"), "引用程序集不应该作为候选");
			if (candidates.Count > 0)
			{
				Assert.AreEqual(@"C:\packages\x\lib\net45\X.dll", candidates[0]);
			}
		}
	}
}
