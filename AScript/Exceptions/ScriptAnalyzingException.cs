using System;

namespace AScript.Exceptions
{
	/// <summary>
	/// 语法分析异常
	/// </summary>
	public class ScriptAnalyzingException : ScriptException
	{
		public ScriptAnalyzingException() : base(Token.Empty) { }
		public ScriptAnalyzingException(string message) : base(Token.Empty, message) { }
		public ScriptAnalyzingException(Token token) : base(token) { }
		public ScriptAnalyzingException(Token token, string message) : base(token, message) { }
	}
}
