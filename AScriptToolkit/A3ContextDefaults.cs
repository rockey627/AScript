using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AScript;

namespace AScriptToolkit
{
	/// <summary>
	/// <para>单文件生成器是「执行」模板来产出结果的</para>
	/// <para>模板里的 @context 如果只写了类型没有默认值（例如 @context orders List&lt;Order&gt;;），
	/// 上下文里就没有这个变量，模板脚本执行时会报「变量 orders 不存在」</para>
	/// <para>这里按声明的类型创建一个默认实例放进上下文，让模板能正常执行</para>
	/// </summary>
	internal static class A3ContextDefaults
	{
		/// <summary>
		/// 只匹配「写了类型、没有默认值」的声明：
		/// 带默认值的写法（= 表达式，或 后面直接跟表达式）不在这里处理，交给引擎的上下文处理器
		/// </summary>
		private static readonly Regex ContextPattern = new Regex(
			@"^[ \t]*@context[ \t]+(?<name>\w+)[ \t]+(?<type>[^=;\r\n]+?)[ \t]*;",
			RegexOptions.Multiline | RegexOptions.Compiled);

		/// <summary>
		/// 按 @context 声明的类型补齐上下文变量的默认值
		/// </summary>
		/// <param name="context">模板上下文</param>
		/// <param name="contents">模板内容</param>
		/// <param name="filePath">模板文件路径，用于定位类型</param>
		/// <param name="usings">模板中 using 的命名空间</param>
		public static void Apply(ScriptContext context, string contents, string filePath, ICollection<string> usings)
		{
			if (context == null || string.IsNullOrEmpty(contents)) return;

			foreach (Match match in ContextPattern.Matches(contents))
			{
				string name = match.Groups["name"].Value;
				string typeName = match.Groups["type"].Value.Trim();
				if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(typeName)) continue;

				// 类型写的是「类型 + 默认值」时解析不出来，这里直接跳过，交给引擎处理
				Type type = A3TypeResolver.Resolve(typeName, filePath, usings);
				if (type == null) continue;

				context.SetVar(name, CreateDefaultValue(type), type);
			}
		}

		/// <summary>
		/// 创建类型的默认实例（抽象类、接口返回 null）
		/// </summary>
		private static object CreateDefaultValue(Type type)
		{
			try
			{
				if (type.IsAbstract || type.IsInterface) return null;
				return Activator.CreateInstance(type);
			}
			catch (Exception)
			{
				// 没有无参构造函数时按 null 处理
				return null;
			}
		}
	}
}
