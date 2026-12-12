using System;
using System.Collections.Generic;

namespace AScript.Generation
{
	public class GenerateOptions
	{
		public string Namespace { get; set; }
		public string ClassName { get; set; }
		public string Method { get; set; }
		public Type MethodReturnType { get; set; }
		public List<string> MethodParameterNames { get; set; }
		public List<object> MethodParameterTypes { get; set; }
	}
}
