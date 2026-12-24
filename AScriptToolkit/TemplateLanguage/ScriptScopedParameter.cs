using System;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>带作用域的参数</para>
	/// <para>自定义方法的参数、lambda 表达式的参数都只在它们的作用域内可见：</para>
	/// <para>作用域从参数列表开始，到方法体（或表达式体）结束为止</para>
	/// </summary>
	public sealed class ScriptScopedParameter
	{
		/// <summary>参数名</summary>
		public string Name { get; private set; }

		/// <summary>类型名，未知时为 null</summary>
		public string TypeName { get; private set; }

		/// <summary>参数名在脚本内容中的起始位置</summary>
		public int Start { get; private set; }

		/// <summary>参数名的长度</summary>
		public int Length { get; private set; }

		/// <summary>作用域的起始位置（参数列表的起始位置）</summary>
		public int ScopeStart { get; private set; }

		/// <summary>作用域的结束位置（方法体、表达式体的结束位置）</summary>
		public int ScopeEnd { get; private set; }

		/// <summary>是否是 lambda 表达式的参数</summary>
		public bool IsLambda { get; private set; }

		public ScriptScopedParameter(string name, string typeName, int start, int length,
			int scopeStart, int scopeEnd, bool isLambda)
		{
			this.Name = name;
			this.TypeName = typeName;
			this.Start = start;
			this.Length = length;
			this.ScopeStart = scopeStart;
			this.ScopeEnd = scopeEnd;
			this.IsLambda = isLambda;
		}

		/// <summary>
		/// 参数在指定位置是否可见
		/// </summary>
		/// <param name="position">位置（脚本内容内的偏移）</param>
		public bool Contains(int position)
		{
			return position >= this.ScopeStart && position <= this.ScopeEnd;
		}

		/// <summary>
		/// 悬停提示、说明文字中的显示文本（与局部变量一致）
		/// </summary>
		public string DisplayText
		{
			get { return GetDisplayText(this.TypeName); }
		}

		/// <summary>
		/// <para>指定类型时的显示文本</para>
		/// <para>lambda 参数的类型要按委托的类型推导，类型名在构造参数时是不知道的</para>
		/// </summary>
		/// <param name="typeName">类型名，未知时为 null</param>
		public string GetDisplayText(string typeName)
		{
			string label = ScriptVariable.GetCategoryLabel(ScriptVariableCategory.Local);
			return string.IsNullOrEmpty(typeName)
				? label + " " + this.Name
				: label + " " + typeName + " " + this.Name;
		}
	}
}
