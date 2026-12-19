using System;

namespace AScript.Exceptions
{
	public class ScriptCustomException : ScriptRuntimeException
	{
		public object Data { get; private set; }

		public ScriptCustomException(object data) : base(Token.Empty, data?.ToString())
		{
			this.Data = data;
		}
	}
}
