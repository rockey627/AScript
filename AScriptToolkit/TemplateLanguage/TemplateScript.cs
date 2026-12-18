using System;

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

				// 行注释一直到行尾，光标停在行尾（删除最后一个字符后）时仍然属于注释
				int offset = token.Start - region.ContentStart;
				if (position == token.End && offset >= 0 && offset + 1 < script.Length
					&& script[offset] == '/' && script[offset + 1] == '/')
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// <para>判断位置是否在字符串（"..."）或字符（'...'）字面量中</para>
		/// <para>字符串内部不提供智能提示，字符串之后取成员（例如 "abc".Length）仍然提供</para>
		/// <param name="document">模板文档</param>
		/// <param name="region">位置所在的区域</param>
		/// <param name="position">位置（文档偏移）</param>
		/// <returns></returns>
		public static bool IsInString(TemplateDocument document, TemplateRegion region, int position)
		{
			if (document == null || region == null) return false;
			if (!region.IsScript) return false;
			string script = document.GetScriptText(region);
			if (string.IsNullOrEmpty(script)) return false;

			foreach (var token in ScriptLexer.Tokenize(script, region.ContentStart))
			{
				if (token.Kind != ScriptTokenKind.String) continue;

				// 光标在两个引号之间才算在字符串中
				if (position > token.Start && position < token.End) return true;

				// 还没有输入结束引号时，光标停在字符串末尾也算在字符串中
				int end = Math.Min(token.End, document.Text.Length);
				if (end <= token.Start) continue;
				char last = document.Text[end - 1];
				if (last == '"' || last == '\'') continue;
				if (position > token.Start && position <= token.End) return true;
			}
			return false;
		}
	}
}
