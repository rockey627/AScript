using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit.Test.UnitTests
{
	/// <summary>
	/// <para>扩展方法的补全</para>
	/// <para>扩展方法定义在项目引用的程序集里（这里是 AScript.Extensions），</para>
	/// <para>程序集扫描在后台线程中进行，扫描完成之前的结果不能一直缓存</para>
	/// </summary>
	[TestClass]
	public class TemplateExtensionMethodTests
	{
		/// <summary>测试用的临时项目目录</summary>
		private string _directory;

		[TestCleanup]
		public void Cleanup()
		{
			// 恢复全局状态，避免影响其它测试
			TemplateProjectInfo.ClearCurrentScope();
			try
			{
				if (!string.IsNullOrEmpty(_directory) && Directory.Exists(_directory))
				{
					Directory.Delete(_directory, true);
				}
			}
			catch (Exception)
			{
				// 临时目录删除失败不影响测试结果
			}
		}

		[TestMethod]
		public void 项目程序集中的扩展方法出现在变量的点号补全列表中()
		{
			CreateSampleProject();

			string text = "@using AScript.Extensions;\n@{ var list = new List<int>(); list. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("list.", StringComparison.Ordinal) + "list.".Length;

			// 程序集扫描在后台线程中进行：扫描完成之前补全列表中没有扩展方法，
			// 扫描完成之后必须能出现，缓存中的空结果不能一直生效
			// 两组扩展方法都要等到：项目程序集中的与框架中的
			bool found = false;
			bool found2 = false;
			for (int i = 0; i < 150 && (!found || !found2); i++)
			{
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				found = HasItem(result, "WhereScript") && HasItem(result, "SelectScript");
				found2 = HasItem(result, "Where") && HasItem(result, "Select") && HasItem(result, "OrderBy");
				if (!found || !found2) Thread.Sleep(100);
			}

			Assert.IsTrue(found, "补全列表中没有出现扩展方法 WhereScript、SelectScript");
			Assert.IsTrue(found2, "补全列表中没有出现扩展方法 Where、Select、OrderBy");
		}

		[TestMethod]
		public void 程序集扫描完成之后能拿到扩展方法()
		{
			CreateSampleProject();

			// 第一次查询：程序集还在扫描中（扫描在后台线程中进行），结果为空
			ScriptTypeResolver.GetExtensionMethods("AScript.Extensions");

			// 等待程序集扫描完成
			bool scanned = false;
			for (int i = 0; i < 150 && !scanned; i++)
			{
				scanned = TemplateProjectInfo.GetClrTypesInNamespace("AScript.Extensions").Count > 0;
				if (!scanned) Thread.Sleep(100);
			}
			Assert.IsTrue(scanned, "程序集扫描没有完成");

			// 扫描完成之后必须能拿到扩展方法：
			// 扫描完成之前缓存到的空结果不能一直生效
			var methods = ScriptTypeResolver.GetExtensionMethods("AScript.Extensions");
			Assert.IsTrue(methods.Count > 0,
				"程序集扫描完成之后仍然没有扩展方法（缓存中的空结果一直生效）");
		}

		[TestMethod]
		public void 未using的命名空间中的扩展方法不出现在补全列表中()
		{
			CreateSampleProject();

			// 没有 @using 声明 AScript.Extensions：扩展方法不应该出现
			string text = "@{ var list = new List<int>(); list. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("list.", StringComparison.Ordinal) + "list.".Length;

			for (int i = 0; i < 30; i++)
			{
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				Assert.IsFalse(HasItem(result, "WhereScript"),
					"没有 using 的命名空间中的扩展方法不该出现在补全列表中");
				Thread.Sleep(100);
			}
		}

		[TestMethod]
		public void 项目范围中也能拿到框架命名空间中的扩展方法()
		{
			CreateSampleProject();

			// 有项目范围时，框架中的类型（System.Linq）同样要能查到：
			// 查不到就等于框架的扩展方法全部消失
			var types = TemplateProjectInfo.GetClrTypesInNamespace("System.Linq");
			Assert.IsTrue(types.Count > 0, "项目范围中拿不到 System.Linq 中的类型");

			var methods = ScriptTypeResolver.GetExtensionMethods("System.Linq");
			Assert.IsTrue(methods.Count > 0, "项目范围中拿不到 System.Linq 中的扩展方法");
		}

		[TestMethod]
		public void 项目自身的类型没有CLR类型时按类型名给出扩展方法()
		{
			CreateSampleProject();

			// Order 是项目自身的类型，在 VS 中可能没有对应的 CLR 类型，
			// 这时按类型名匹配扩展方法，集合上的扩展方法仍然要出现
			string text = "@using AScript.Extensions;\n@{ var list = new List<Order>(); list. }";
			var document = TemplateDocument.Parse(text);
			int caret = text.LastIndexOf("list.", StringComparison.Ordinal) + "list.".Length;

			bool found = false;
			for (int i = 0; i < 150 && !found; i++)
			{
				var result = TemplateCompletionEngine.GetCompletions(document, caret);
				found = HasItem(result, "WhereScript") && HasItem(result, "SelectScript");
				if (!found) Thread.Sleep(100);
			}

			Assert.IsTrue(found, "补全列表中没有出现扩展方法 WhereScript、SelectScript");
		}

		[TestMethod]
		public void 集合类型能得到框架中的扩展方法()
		{
			// 扩展方法的第一个参数是 IEnumerable<T> 这样的泛型集合类型，
			// 判断是否适用时按类型名判断：
			// 同一个框架程序集在进程里可能有多份，按引用判断会认为「不适用」，扩展方法就消失了
			var methods = ScriptTypeResolver.GetExtensionMethods(typeof(List<int>), new[] { "System.Linq" });
			var names = new List<string>();
			foreach (MemberInfoEntry member in methods) names.Add(member.Name);

			CollectionAssert.Contains(names, "Where", "List<int> 上应该能得到 Where 扩展方法");
			CollectionAssert.Contains(names, "Select", "List<int> 上应该能得到 Select 扩展方法");
		}

		[TestMethod]
		public void 不是集合的类型不会得到框架中的集合扩展方法()
		{
			// int 不是集合，不应该匹配 IEnumerable<T> 上的扩展方法
			var methods = ScriptTypeResolver.GetExtensionMethods(typeof(int), new[] { "System.Linq" });
			var names = new List<string>();
			foreach (MemberInfoEntry member in methods) names.Add(member.Name);

			CollectionAssert.DoesNotContain(names, "Where", "int 上不应该得到 Where 扩展方法");
		}

		[TestMethod]
		public void 扩展方法的签名是第一个参数的类型加上方法名()
		{
			// 扩展方法的「方法类型」是第一个参数的类型，
			// 签名写成「类型.方法名(其余参数)」，第一个参数不再重复写出来
			var methods = ScriptTypeResolver.GetExtensionMethods(typeof(List<int>), new[] { "System.Linq" });
			string description = FindDescription(methods, "Where");

			Assert.IsNotNull(description, "没有找到 Where 扩展方法");
			Assert.AreEqual("IEnumerable<int> IEnumerable<int>.Where(Func<int, bool> predicate)", description);
		}

		[TestMethod]
		public void 不是集合的类型不会给出集合上的扩展方法()
		{
			// 按类型名匹配时，普通类型不能匹配 IEnumerable<T> 上的扩展方法
			var methods = ScriptTypeResolver.GetExtensionMethodsByTypeName("Order", "Order",
				new[] { "System.Linq" });
			Assert.AreEqual(0, CountOf(methods, "OrderBy"), "普通类型不应该匹配集合上的扩展方法");
		}

		/// <summary>
		/// 取指定名字的扩展方法的签名（找不到时返回 null）
		/// </summary>
		private static string FindDescription(IEnumerable<MemberInfoEntry> members, string name)
		{
			foreach (MemberInfoEntry member in members)
			{
				if (string.Equals(member.Name, name, StringComparison.Ordinal)) return member.Description;
			}
			return null;
		}

		/// <summary>
		/// 扩展方法中指定名字的数量
		/// </summary>
		private static int CountOf(IEnumerable<MemberInfoEntry> members, string name)
		{
			int count = 0;
			foreach (MemberInfoEntry member in members)
			{
				if (string.Equals(member.Name, name, StringComparison.Ordinal)) count++;
			}
			return count;
		}

		/// <summary>
		/// <para>有项目范围时框架命名空间中的类型不会丢失</para>
		/// <para>项目程序集里的类型与框架中的类型要合并在一起：</para>
		/// <para>覆盖之后框架中的类型就只剩下项目程序集里的那几个，扩展方法大量减少</para>
		/// </summary>
		[TestMethod]
		public void 项目范围不会丢掉框架命名空间中的类型()
		{
			// 没有项目范围时框架中的类型数量
			TemplateProjectInfo.ClearCurrentScope();
			int coreCount = TemplateProjectInfo.GetClrTypesInNamespace("System.Linq").Count;
			Assert.IsTrue(coreCount > 1, "框架中的 System.Linq 类型太少：" + coreCount);

			// 有项目范围时，框架中的类型不能被项目程序集中的类型覆盖
			CreateSampleProject();
			int scopeCount = TemplateProjectInfo.GetClrTypesInNamespace("System.Linq").Count;
			Assert.IsTrue(scopeCount >= coreCount,
				"项目范围中框架的 System.Linq 类型被覆盖了：" + scopeCount + "（框架中本来有 " + coreCount + " 个）");
		}

		/// <summary>
		/// <para>合并命名空间中的类型时不会覆盖已经合并的类型</para>
		/// <para>框架中的类型与项目程序集中的类型要合并在一起：</para>
		/// <para>覆盖之后框架中的类型（例如 System.Linq 中的类型）就消失了，</para>
		/// <para>扩展方法也就没有了</para>
		/// </summary>
		[TestMethod]
		public void 合并类型时不会覆盖已经合并的类型()
		{
			var target = new Dictionary<string, List<Type>>(StringComparer.Ordinal);

			// 先合并框架中的类型
			TemplateProjectInfo.MergeClrTypes(target, new Dictionary<string, Type>(StringComparer.Ordinal)
			{
				{ "System.Linq.Enumerable", typeof(Enumerable) },
			});
			// 再合并项目程序集中的类型（同一个命名空间）
			TemplateProjectInfo.MergeClrTypes(target, new Dictionary<string, Type>(StringComparer.Ordinal)
			{
				{ "System.Linq.IGrouping`2", typeof(IGrouping<,>) },
			});

			List<Type> list;
			Assert.IsTrue(target.TryGetValue("System.Linq", out list), "没有合并到 System.Linq 命名空间");
			Assert.AreEqual(2, list.Count, "后合并的类型不能覆盖先合并的类型");
		}

		/// <summary>
		/// 合并类型时同一个类型不会重复添加
		/// </summary>
		[TestMethod]
		public void 合并类型时不会重复添加同一个类型()
		{
			var target = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
			var source = new Dictionary<string, Type>(StringComparer.Ordinal)
			{
				{ "System.Linq.Enumerable", typeof(Enumerable) },
			};

			TemplateProjectInfo.MergeClrTypes(target, source);
			TemplateProjectInfo.MergeClrTypes(target, source);

			List<Type> list;
			Assert.IsTrue(target.TryGetValue("System.Linq", out list));
			Assert.AreEqual(1, list.Count, "同一个类型不应该被重复添加");
		}

		/// <summary>
		/// <para>准备一个临时的项目：编译产物目录中放着 AScript 程序集</para>
		/// <para>其中的 AScript.Extensions 命名空间里有扩展方法</para>
		/// </summary>
		private void CreateSampleProject()
		{
			_directory = Path.Combine(Path.GetTempPath(), "AScriptToolkitExtTest_" + Guid.NewGuid().ToString("N"));
			string outputDirectory = Path.Combine(_directory, "bin", "Debug");
			Directory.CreateDirectory(outputDirectory);

			// 程序集名与 AScript 相同：模拟「项目引用了 AScript 程序集」
			File.WriteAllText(Path.Combine(_directory, "Sample.csproj"),
				"<Project Sdk=\"Microsoft.NET.Sdk\">"
				+ "<PropertyGroup>"
				+ "<AssemblyName>AScript</AssemblyName>"
				+ "<TargetFramework>net472</TargetFramework>"
				+ "</PropertyGroup>"
				+ "</Project>");

			string source = Path.Combine(
				Path.GetDirectoryName(typeof(TemplateExtensionMethodTests).Assembly.Location), "AScript.dll");
			Assert.IsTrue(File.Exists(source), "找不到 AScript 程序集：" + source);
			File.Copy(source, Path.Combine(outputDirectory, "AScript.dll"), true);

			// 模板文件属于该项目
			string templatePath = Path.Combine(_directory, "sample.a3");
			File.WriteAllText(templatePath, string.Empty);
			TemplateProjectInfo.SetDocumentPath(templatePath);
		}

		/// <summary>
		/// 补全列表中是否有指定名字的项
		/// </summary>
		private static bool HasItem(TemplateCompletionResult result, string name)
		{
			foreach (var item in result.Items)
			{
				if (string.Equals(item.DisplayText, name, StringComparison.Ordinal)) return true;
			}
			return false;
		}
	}
}
