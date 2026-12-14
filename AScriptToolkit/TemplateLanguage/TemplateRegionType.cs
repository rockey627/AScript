namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>模板区域类型</para>
	/// <para>模板文件由静态文本和脚本区域混合组成，脚本区域包括：</para>
	/// <para>- @{...} / @(...)：脚本块，块内为AScript脚本</para>
	/// <para>- ${...}：表达式，结果会写入输出流</para>
	/// <para>- @...：脚本行，行内为AScript脚本</para>
	/// <para>- @using/@parameter/@context：模板指令</para>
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
		/// 模板指令 @using/@parameter/@context
		/// </summary>
		Directive = 4,
		/// <summary>
		/// 注释块 @*...*@
		/// </summary>
		Comment = 5,
	}

	/// <summary>
	/// 模板指令类型
	/// </summary>
	public enum TemplateDirectiveType
	{
		/// <summary>
		/// 不是模板指令
		/// </summary>
		None = 0,
		/// <summary>
		/// @using 命名空间;
		/// </summary>
		Using = 1,
		/// <summary>
		/// @parameter 变量名 类型;
		/// </summary>
		Parameter = 2,
		/// <summary>
		/// @context 变量名 类型;
		/// </summary>
		Context = 3,
	}
}
