namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>模板区域类型</para>
	/// <para>模板文件由静态文本和脚本区域混合组成，脚本区域包括：</para>
	/// <para>- @{...} / @(...)：脚本块，块内为AScript脚本</para>
	/// <para>- ${...}：表达式，结果会写入输出流</para>
	/// <para>- @...：脚本行，行内为AScript脚本（using、parameter、context 也是脚本行）</para>
	/// <para>- @*...*@：注释块，内容不输出</para>
	/// </summary>
	public enum TemplateRegionType
	{
		/// <summary>
		/// 静态文本
		/// </summary>
		Text = 0,
		/// <summary>
		/// 脚本块 @{...} 或 @(...)
		/// </summary>
		ScriptBlock = 1,
		/// <summary>
		/// 表达式 ${...}
		/// </summary>
		Expression = 2,
		/// <summary>
		/// 脚本行 @...
		/// </summary>
		ScriptLine = 3,
		/// <summary>
		/// 注释块 @*...*@
		/// </summary>
		Comment = 4,
	}
}
