using System;

namespace AScript.Exceptions
{
	/// <summary>
	/// 脚本运行时异常
	/// </summary>
	public class ScriptRuntimeException : ScriptException
	{
		public ScriptRuntimeException() : base(Token.Empty) { }
		public ScriptRuntimeException(string message) : base(Token.Empty, message) { }
		public ScriptRuntimeException(string message, Exception innerException) : base(Token.Empty, message, innerException) { }
		public ScriptRuntimeException(Token token) : base(token) { }
		public ScriptRuntimeException(Token token, string message) : base(token, message) { }
		public ScriptRuntimeException(Token token, string message, Exception innerException) : base(token, message, innerException) { }
	}
}
