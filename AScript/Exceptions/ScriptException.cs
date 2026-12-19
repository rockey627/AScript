using System;

namespace AScript.Exceptions
{
	/// <summary>
	/// 脚本异常
	/// </summary>
	public class ScriptException : Exception
	{
		public Token Token { get; private set; }

		public ScriptException(Token token) : base()
		{
			this.Token = token;
		}
		public ScriptException(Token token, string message) : base(message)
		{
			this.Token = token;
		}
		public ScriptException(Token token, string message, Exception innerException) : base(message, innerException)
		{
			this.Token = token;
		}
	}
}
