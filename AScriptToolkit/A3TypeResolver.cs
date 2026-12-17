using System;
using System.Collections.Generic;
using AScriptToolkit.TemplateLanguage;

namespace AScriptToolkit
{
	/// <summary>
	/// <para>在「模板文件所在项目及其引用的程序集」中查找类型</para>
	/// <para>单文件生成器需要把模板中书写的类型名（例如 Order、List&lt;Order&gt;）解析为真正的 Type，</para>
	/// <para>这样生成出来的代码才能正确地访问类型的成员</para>
	/// <para>检索逻辑与编辑器的智能提示完全一致（都走 TemplateProjectInfo.ResolveTypeByName），</para>
	/// <para>保证两边解析出的类型一致：当前项目中的类型优先</para>
	/// </summary>
	internal static class A3TypeResolver
	{
		/// <summary>
		/// <para>查找类型</para>
		/// <para>查找顺序：当前项目及其引用的项目、程序集 -> 进程内已加载的程序集 -> 目标框架的引用程序集</para>
		/// </summary>
		/// <param name="typeName">类型名，支持简单名、命名空间全名以及泛型（例如 List&lt;Order&gt;）</param>
		/// <param name="filePath">模板文件路径，用于定位所在项目</param>
		/// <param name="usings">模板中 using 的命名空间，查找简单名时优先匹配这些命名空间中的类型</param>
		public static Type Resolve(string typeName, string filePath, IEnumerable<string> usings)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			string name = typeName.Trim();
			if (name.Length == 0) return null;

			// 泛型：List<Order>、Dictionary<string,int>
			int lt = name.IndexOf('<');
			if (lt > 0 && name.EndsWith(">", StringComparison.Ordinal))
			{
				string bare = name.Substring(0, lt).Trim();
				string[] arguments = SplitGenericArguments(name.Substring(lt + 1, name.Length - lt - 2));
				if (arguments.Length == 0) return null;

				Type definition = Resolve(bare, filePath, usings);
				if (definition == null || !definition.IsGenericTypeDefinition) return null;

				var resolved = new Type[arguments.Length];
				for (int i = 0; i < arguments.Length; i++)
				{
					resolved[i] = Resolve(arguments[i], filePath, usings) ?? typeof(object);
				}
				try
				{
					return definition.MakeGenericType(resolved);
				}
				catch (Exception)
				{
					return null;
				}
			}
			if (name.IndexOf('<') >= 0) return null;

			// 程序集限定名：Namespace.Type, Assembly
			if (name.IndexOf(',') > 0)
			{
				try
				{
					Type type = Type.GetType(name, false);
					if (type != null) return type;
				}
				catch (Exception)
				{
					// 忽略无法解析的程序集限定名
				}
			}

			// 与智能提示共用同一套检索逻辑
			return TemplateProjectInfo.ResolveTypeByName(name, filePath, ToCollection(usings));
		}

		/// <summary>
		/// 拆分泛型参数：string,int -> [string, int]
		/// </summary>
		private static string[] SplitGenericArguments(string text)
		{
			var result = new List<string>();
			int depth = 0;
			int start = 0;
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '<') depth++;
				else if (c == '>') depth--;
				else if (c == ',' && depth == 0)
				{
					result.Add(text.Substring(start, i - start).Trim());
					start = i + 1;
				}
			}
			string last = text.Substring(start).Trim();
			if (last.Length > 0) result.Add(last);
			return result.ToArray();
		}

		/// <summary>
		/// 命名空间集合（没有时返回 null）
		/// </summary>
		private static ICollection<string> ToCollection(IEnumerable<string> usings)
		{
			if (usings == null) return null;
			var list = new List<string>();
			foreach (string ns in usings)
			{
				if (!string.IsNullOrEmpty(ns)) list.Add(ns);
			}
			return list.Count == 0 ? null : list;
		}
	}
}
