using System;

namespace AScript
{
	public class TemplateOptions
	{
		/// <summary>
		/// 编译模式
		/// </summary>
		public ECompileMode? CompileMode { get; set; }
		/// <summary>
		/// 如果变量不存在则抛异常，否则返回变量默认值
		/// </summary>
		public bool? ThrowIfVariableNotExists { get; set; }
		/// <summary>
		/// 输出流变量名
		/// </summary>
		public string OutputVar { get; set; }
		/// <summary>
		/// 模型对象变量名
		/// </summary>
		public string ModelVar { get; set; }
		/// <summary>
		/// 加载模板文件的方法名（独立渲染模板）
		/// </summary>
		public string LoadMethod { get; set; }
		/// <summary>
		/// 包含模板文件的方法名（在宿主模板中渲染）
		/// </summary>
		public string IncludeMethod { get; set; }
		/// <summary>
		/// 动态计算模板版本号，参数为<c>(template, cacheKey)</c>
		/// </summary>
		public Func<object, string, string> CacheVersion { get; set; }
		/// <summary>
		/// 目录
		/// </summary>
		public string BaseDirectory { get; set; }
		/// <summary>
		/// <para>文本长度上限，模板中的文本长度超过该值时分成多个记号输出</para>
		/// <para>0表示不限制</para>
		/// </summary>
		public int? MaxTextLengthForToken { get; set; }

		public TemplateOptions() { }
	}
}
