using AScript.Nodes;
using System;

namespace AScript.Generation
{
	public readonly struct GenerateVariable
	{
		public readonly object Type;
		public readonly object Value;

		public GenerateVariable(object type)
		{
			this.Type = type;
			this.Value = null;
		}
		public GenerateVariable(object type, string value)
		{
			this.Type = type;
			this.Value = value;
		}
		public GenerateVariable(object type, ITreeNode value)
		{
			this.Type = type;
			this.Value = value;
		}
	}
}
