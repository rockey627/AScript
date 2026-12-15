namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 脚本内容的相关判断
	/// </summary>
	public static class TemplateScript
	{
		/// <summary>
		/// <para>判断位置是否在脚本注释（// 或 /* */）中</para>
		/// <para>注释中不提供智能提示与悬停信息</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="region">位置所在的区域</param>
		/// <param name="position">位置（文档偏移）</param>
		/// <returns></returns>
		public static bool IsInComment(TemplateDocument document, TemplateRegion region, int position)
		{
			if (document == null || region == null) return false;
			if (!region.IsScript) return false;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return false;

			foreach (var token in ScriptLexer.Tokenize(script, region.ContentStart))
			{
				if (token.Kind != ScriptTokenKind.Comment) continue;
				if (position >= token.Start && position < token.End) return true;
			}
			return false;
		}
	}
}
