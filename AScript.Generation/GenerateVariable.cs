using System;

namespace AScript.Generation
{
	public readonly struct GenerateVariable
	{
		public readonly object Type;
		public readonly string DefaultValue;

		public GenerateVariable(object type)
		{
			this.Type = type;
			this.DefaultValue = null;
		}
		public GenerateVariable(object type, string defaultValue)
		{
			this.Type = type;
			this.DefaultValue = defaultValue;
		}
	}
}
