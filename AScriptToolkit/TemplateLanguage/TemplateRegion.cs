namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 模板区域，模板文件被切分为若干区域
	/// </summary>
	public sealed class TemplateRegion
	{
		/// <summary>
		/// 区域类型
		/// </summary>
		public TemplateRegionType Type { get; private set; }
		/// <summary>
		/// 区域的起始位置
		/// </summary>
		public int Start { get; private set; }
		/// <summary>
		/// 区域的长度
		/// </summary>
		public int Length { get; private set; }
		/// <summary>
		/// <para>脚本内容的起始位置</para>
		/// <para>脚本块的脚本内容不包括 @{ 和 }，脚本行的脚本内容不包括 @</para>
		/// </summary>
		public int ContentStart { get; private set; }
		/// <summary>
		/// 脚本内容的长度
		/// </summary>
		public int ContentLength { get; private set; }
		/// <summary>
		/// <para>脚本块的结束符</para>
		/// <para>'}' 表示 @{...}，')' 表示 @(...)</para>
		/// </summary>
		public char BlockEnd { get; private set; }
		/// <summary>
		/// 模板指令类型
		/// </summary>
		public TemplateDirectiveType Directive { get; private set; }

		public TemplateRegion(TemplateRegionType type, int start, int length, int contentStart, int contentLength,
			char blockEnd = '\0', TemplateDirectiveType directive = TemplateDirectiveType.None)
		{
			this.Type = type;
			this.Start = start;
			this.Length = length;
			this.ContentStart = contentStart;
			this.ContentLength = contentLength;
			this.BlockEnd = blockEnd;
			this.Directive = directive;
		}

		/// <summary>
		/// 区域的结束位置（不包含）
		/// </summary>
		public int End
		{
			get { return this.Start + this.Length; }
		}

		/// <summary>
		/// 脚本内容的结束位置（不包含）
		/// </summary>
		public int ContentEnd
		{
			get { return this.ContentStart + this.ContentLength; }
		}

		/// <summary>
		/// 指定位置是否在区域内
		/// </summary>
		/// <param name="offset"></param>
		/// <returns></returns>
		public bool Contains(int offset)
		{
			return offset >= this.Start && offset < this.End;
		}

		/// <summary>
		/// 是否为脚本区域（脚本块、表达式、脚本行、指令）
		/// </summary>
		public bool IsScript
		{
			get
			{
				return this.Type == TemplateRegionType.ScriptBlock
					|| this.Type == TemplateRegionType.Expression
					|| this.Type == TemplateRegionType.ScriptLine
					|| this.Type == TemplateRegionType.Directive;
			}
		}

		/// <summary>
		/// <para>是否为以行为单位的脚本区域（脚本行、指令）</para>
		/// <para>这类区域没有结束符，光标位于行尾时仍属于该区域</para>
		/// </summary>
		public bool IsLine
		{
			get
			{
				return this.Type == TemplateRegionType.ScriptLine
					|| this.Type == TemplateRegionType.Directive;
			}
		}
	}
}
